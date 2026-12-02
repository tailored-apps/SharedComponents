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
    private readonly MLContext context;
    private readonly ILogger<DescribedFileModelLoader> logger;
    private readonly object reloadLock = new();
    private string? filePath;
    private FileSystemWatcher? watcher;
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
        (model, checksum) = Load(filePath);

        if (watchForChanges)
        {
            watcher = new FileSystemWatcher(Path.GetDirectoryName(filePath)!, Path.GetFileName(filePath));
            watcher.Changed += (_, _) => Reload();
            watcher.Created += (_, _) => Reload();
            watcher.Renamed += (_, _) => Reload();
            watcher.EnableRaisingEvents = true;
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
        watcher?.Dispose();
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

    private void Reload()
    {
        lock (reloadLock)
        {
            try
            {
                // The watcher reports one write several times; the same bytes are not loaded again.
                if (string.Equals(ReadChecksum(filePath!), checksum, StringComparison.Ordinal))
                {
                    return;
                }

                (model, checksum) = Load(filePath!);
            }
            catch (Exception exception)
            {
                // Most often the file is still being written: the watcher reports again when the writer is
                // done, and until then the pool keeps the model it has.
                logger.LogWarning(exception, "The model file {ModelFile} could not be reloaded; the loaded model stays in use.", Path.GetFileName(filePath));
                return;
            }
        }

        var previous = Interlocked.Exchange(ref reloadSource, new CancellationTokenSource());
        previous.Cancel();
        previous.Dispose();
    }

    private static string ReadChecksum(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return ModelHelper.ComputeChecksum(stream);
    }
}
