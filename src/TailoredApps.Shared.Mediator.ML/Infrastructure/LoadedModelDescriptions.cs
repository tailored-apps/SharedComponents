using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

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
