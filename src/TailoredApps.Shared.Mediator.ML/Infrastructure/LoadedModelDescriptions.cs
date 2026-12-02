using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;

namespace TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;

/// <summary>
/// What identifies a model file: read from the same bytes the model was loaded from.
/// </summary>
internal sealed class LoadedModelDescription
{
    public LoadedModelDescription(string name, string checksum, string version)
    {
        Name = name;
        Checksum = checksum;
        Version = version;
    }

    /// <summary>The name of the file the model was loaded from.</summary>
    public string Name { get; }

    /// <summary>The checksum of the bytes the model was loaded from.</summary>
    public string Checksum { get; }

    /// <summary>The version stored in those bytes, or <c>UNKNOWN</c>.</summary>
    public string Version { get; }
}

/// <summary>
/// The descriptions of the models loaded by <see cref="DescribedFileModelLoader"/>, by model. A description
/// lives exactly as long as its model, so a prediction can only be given the description of the model that
/// made it.
/// </summary>
internal static class LoadedModelDescriptions
{
    private static readonly ConditionalWeakTable<object, LoadedModelDescription> descriptions = new();

    public static void Set(object model, LoadedModelDescription description)
    {
        descriptions.AddOrUpdate(model, description);
    }

    public static bool TryGet(object model, [NotNullWhen(true)] out LoadedModelDescription? description)
    {
        return descriptions.TryGetValue(model, out description);
    }
}

/// <summary>
/// Keeps a prediction and the replacement of a model apart. A pool replaces its model in two steps (the loader
/// starts handing out the new model, then the pool builds new engines), and an engine borrowed before the
/// replacement would be put back among the new ones. Predictions run on the shared side of this gate, a
/// replacement on the exclusive side: a prediction sees the model and the engines of one generation, and no
/// engine of the previous model survives the replacement.
/// </summary>
internal static class LoadedModelGate
{
    // Recursion is allowed because the pool's reload callbacks run inside the replacement, on its thread.
    private static readonly ReaderWriterLockSlim gate = new(LockRecursionPolicy.SupportsRecursion);

    /// <summary>Runs a prediction, or anything else that borrows an engine.</summary>
    public static T Predict<T>(Func<T> prediction)
    {
        gate.EnterReadLock();
        try
        {
            return prediction();
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>Replaces a model: waits for the predictions under way and holds back new ones meanwhile.</summary>
    public static void Replace(Action replacement)
    {
        gate.EnterWriteLock();
        try
        {
            replacement();
        }
        finally
        {
            gate.ExitWriteLock();
        }
    }
}
