using System;
using System.IO;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.ML;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.ML;

namespace TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;

/// <summary>
/// Loads the model of a prediction engine pool from a file and describes it from the same bytes: the
/// checksum, the version and the model itself are read through one open file, so the description cannot be
/// that of another file than the one the model came from.
/// </summary>
internal sealed class DescribedFileModelLoader : ModelLoader, IDisposable
{
    // After the last change reported for the file: about a minute of attempts in all.
    private static readonly TimeSpan[] RetryDelays =
    {
        TimeSpan.FromMilliseconds(500),
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
        TimeSpan.FromSeconds(15),
        TimeSpan.FromSeconds(30),
    };

    private readonly MLContext context;
    private readonly ILogger<DescribedFileModelLoader> logger;
    private readonly object reloadLock = new();
    private string? filePath;
    private FileSystemWatcher? watcher;
    private Timer? retryTimer;
    private int failedAttempts;
    private volatile bool disposed;
    private CancellationTokenSource reloadSource = new();
    private ITransformer? model;
    private string? checksum;

    public DescribedFileModelLoader(IOptions<MLOptions> contextOptions, ILogger<DescribedFileModelLoader> logger)
    {
        context = contextOptions.Value.MLContext;
        this.logger = logger;
    }

    /// <summary>Loads the model and, when asked to, starts watching its file.</summary>
    public void Start(string modelFilePath, bool watchForChanges)
    {
        filePath = Path.GetFullPath(modelFilePath);
        var directory = Path.GetDirectoryName(filePath);

        // Watching starts before the first load, and the first load holds the lock every reload takes. A file
        // replaced while the first load runs is therefore reported, waits for the load to finish and is then
        // compared with what was loaded; started the other way round, that change would never be seen.
        lock (reloadLock)
        {
            // Without the directory there is nothing to watch; the load below reports what is missing.
            if (watchForChanges && Directory.Exists(directory))
            {
                retryTimer = new Timer(_ => Reload(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                watcher = new FileSystemWatcher(directory, Path.GetFileName(filePath));
                watcher.Changed += (_, _) => OnFileChanged();
                watcher.Created += (_, _) => OnFileChanged();
                watcher.Renamed += (_, _) => OnFileChanged();
                watcher.EnableRaisingEvents = true;
            }

            try
            {
                (model, checksum) = Load(filePath);
            }
            catch
            {
                Dispose();
                throw;
            }
        }
    }

    /// <inheritdoc />
    public override ITransformer GetModel()
    {
        return model ?? throw new InvalidOperationException("The model loader has not been started.");
    }

    /// <inheritdoc />
    public override IChangeToken GetReloadToken()
    {
        return new CancellationChangeToken(reloadSource.Token);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        disposed = true;
        watcher?.Dispose();
        retryTimer?.Dispose();

        // A reload under way finishes first: when this returns, the loader no longer has the file open.
        lock (reloadLock)
        {
        }
    }

    private (ITransformer Model, string Checksum) Load(string path)
    {
        // One handle for all three reads. Other readers are let in, writers are not; where the system does
        // not enforce that, a file replaced by renaming still leaves this handle on the bytes it opened.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var loadedChecksum = ModelHelper.ComputeChecksum(stream);
        stream.Position = 0;
        var version = ModelHelper.ReadVersion(stream);
        stream.Position = 0;
        var loaded = context.Model.Load(stream, out _);

        LoadedModelDescriptions.Set(loaded, new LoadedModelDescription(Path.GetFileName(path), loadedChecksum, version));
        return (loaded, loadedChecksum);
    }

    // A change reported by the system is new information: the attempts start over.
    private void OnFileChanged()
    {
        Interlocked.Exchange(ref failedAttempts, 0);
        Reload();
    }

    private void Reload()
    {
        if (disposed)
        {
            return;
        }

        lock (reloadLock)
        {
            if (disposed)
            {
                return;
            }

            ITransformer loaded;
            string loadedChecksum;
            try
            {
                // One write is reported several times; the same bytes are not loaded again.
                if (string.Equals(ReadChecksum(filePath!), checksum, StringComparison.Ordinal))
                {
                    Interlocked.Exchange(ref failedAttempts, 0);
                    return;
                }

                (loaded, loadedChecksum) = Load(filePath!);
            }
            catch (Exception exception)
            {
                RetryLater(exception);
                return;
            }

            Interlocked.Exchange(ref failedAttempts, 0);
            Publish(loaded, loadedChecksum);
        }
    }

    // The loader starts handing out the new model and the pool, called back through the reload token, builds
    // its new engines: both inside the gate, so no prediction sees one without the other.
    private void Publish(ITransformer loaded, string loadedChecksum)
    {
        CancellationTokenSource? previous = null;
        try
        {
            LoadedModelGate.Replace(() =>
            {
                model = loaded;
                checksum = loadedChecksum;
                previous = Interlocked.Exchange(ref reloadSource, new CancellationTokenSource());
                previous.Cancel();
            });
        }
        catch (Exception exception)
        {
            // Thrown by a callback registered on the reload token, after the model was replaced.
            logger.LogError(exception, "A reload callback of the model file {ModelFile} failed.", Path.GetFileName(filePath));
        }
        finally
        {
            previous?.Dispose();
        }
    }

    // Most often the file is still being written, or its writer still holds it. No further change may be
    // reported once the writer lets go, so the loader comes back on its own; until it succeeds the pool keeps
    // the model it has.
    private void RetryLater(Exception exception)
    {
        var attempt = Interlocked.Increment(ref failedAttempts);
        if (attempt > RetryDelays.Length || retryTimer == null || disposed)
        {
            logger.LogWarning(exception, "The model file {ModelFile} could not be reloaded; the loaded model stays in use until the file changes again.", Path.GetFileName(filePath));
            return;
        }

        var delay = RetryDelays[attempt - 1];
        logger.LogDebug(exception, "The model file {ModelFile} could not be reloaded; next attempt in {Delay}.", Path.GetFileName(filePath), delay);
        try
        {
            retryTimer.Change(delay, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // Disposed between the check and the call: nothing left to retry for.
        }
    }

    private static string ReadChecksum(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return ModelHelper.ComputeChecksum(stream);
    }
}
