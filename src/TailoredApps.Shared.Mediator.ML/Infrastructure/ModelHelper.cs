using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Infrastructure;

namespace TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;

/// <summary>
/// Provides helper operations for ML model files, including versioning, label management, and checksum computation.
/// </summary>
public class ModelHelper : IModelHelper
{
    /// <summary>The date/time format used when generating model version strings.</summary>
    const string versionFormat = "yyyyMMdd.HHmmss";

    /// <summary>The name of the version entry stored inside the model zip archive.</summary>
    const string versionFileName = "Version.txt";

    /// <summary>The name of the labels entry stored inside the model zip archive.</summary>
    const string labelsFileName = "Labels.txt";

    // Checksums by full path. A model is described with every prediction, and hashing a model of about
    // 100 MB each time would take longer than the prediction itself; the file is hashed again only when its
    // size or write time changes.
    private static readonly ConcurrentDictionary<string, (long Length, DateTime LastWriteTimeUtc, string Checksum)> checksums = new(StringComparer.Ordinal);

    /// <summary>
    /// Adds a timestamp-based version entry to the model zip archive.
    /// </summary>
    /// <param name="modelFilePath">The file path of the model zip archive to update.</param>
    /// <returns>The generated version string in <c>yyyyMMdd.HHmmss</c> format.</returns>
    public string AddVersion(string modelFilePath)
    {
        string version = DateTime.Now.ToString(versionFormat);
        using (FileStream fs = new FileStream(modelFilePath, FileMode.Open))
        {
            using (ZipArchive ARCHIVE = new ZipArchive(fs, ZipArchiveMode.Update))
            {
                Stream? readmeStream = null;
                try
                {
                    readmeStream = ARCHIVE.CreateEntry(versionFileName).Open();
                    using (StreamWriter sw = new StreamWriter(readmeStream))
                    {
                        readmeStream = null;
                        sw.WriteLine(version);
                    }
                }
                finally
                {
                    if (readmeStream != null)
                        readmeStream.Dispose();
                }

            }
        }
        return version;
    }

    /// <summary>
    /// Adds a pipe-separated list of class labels to the model zip archive.
    /// </summary>
    /// <param name="modelFilePath">The file path of the model zip archive to update.</param>
    /// <param name="labels">An array of label strings to embed in the archive.</param>
    public void AddLabels(string modelFilePath, string[] labels)
    {
        using (FileStream fs = new FileStream(modelFilePath, FileMode.Open))
        {
            using (ZipArchive ARCHIVE = new ZipArchive(fs, ZipArchiveMode.Update))
            {
                Stream? readmeStream = null;
                try
                {
                    readmeStream = ARCHIVE.CreateEntry(labelsFileName).Open();
                    using (StreamWriter sw = new StreamWriter(readmeStream))
                    {
                        readmeStream = null;
                        sw.WriteLine(string.Join("|", labels));
                    }
                }
                finally
                {
                    if (readmeStream != null)
                        readmeStream.Dispose();
                }

            }
        }
    }

    /// <summary>
    /// Computes the MD5 checksum of the model file.
    /// </summary>
    /// <param name="modelFilePath">The file path of the model to compute the checksum for.</param>
    /// <returns>A lowercase hexadecimal string representing the MD5 hash of the file.</returns>
    public string GetChecksum(string modelFilePath)
    {
        var file = new FileInfo(modelFilePath);
        if (file.Exists
            && checksums.TryGetValue(file.FullName, out var known)
            && known.Length == file.Length
            && known.LastWriteTimeUtc == file.LastWriteTimeUtc)
        {
            return known.Checksum;
        }

        using var stream = File.OpenRead(modelFilePath);
        var checksum = ComputeChecksum(stream);
        checksums[file.FullName] = (file.Length, file.LastWriteTimeUtc, checksum);
        return checksum;
    }

    // The lowercase MD5 of everything from the current position of the stream to its end.
    internal static string ComputeChecksum(Stream stream)
    {
        using var md5 = MD5.Create();
        return BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", string.Empty).ToLower();
    }

    // The version entry of a model archive, or UNKNOWN when it has none. The stream stays open.
    internal static string ReadVersion(Stream stream)
    {
        using ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        ZipArchiveEntry? zipArchiveEntry = archive.GetEntry(versionFileName);
        if (zipArchiveEntry != null)
        {
            using StreamReader streamReader = new StreamReader(zipArchiveEntry.Open());
            return streamReader.ReadLine() ?? "UNKNOWN";
        }

        return "UNKNOWN";
    }

    /// <summary>
    /// Reads the version string from the model zip archive.
    /// </summary>
    /// <param name="modelFilePath">The file path of the model zip archive.</param>
    /// <returns>
    /// The version string stored in the archive, or <c>"UNKNOWN"</c> if not found or an error occurs.
    /// </returns>
    public string GetVersion(string modelFilePath)
    {
        try
        {
            using FileStream fileStream = OpenForReading(modelFilePath);
            return ReadVersion(fileStream);
        }
        catch (Exception)
        {

        }
        return "UNKNOWN";
    }

    /// <summary>
    /// Reads the class labels from the model zip archive.
    /// </summary>
    /// <param name="modelFilePath">The file path of the model zip archive.</param>
    /// <returns>
    /// An array of label strings parsed from the archive, or an empty array if not found or an error occurs.
    /// </returns>
    public string[] GetLabels(string modelFilePath)
    {
        try
        {
            using FileStream fileStream = OpenForReading(modelFilePath);
            using ZipArchive archive = new ZipArchive(fileStream, ZipArchiveMode.Read);
            ZipArchiveEntry? zipArchiveEntry = archive.GetEntry(labelsFileName);
            if (zipArchiveEntry != null)
            {
                using StreamReader streamReader = new StreamReader(zipArchiveEntry.Open());
                return (streamReader.ReadLine() ?? string.Empty).Split('|').Select(z => z.Trim()).Where(z => z.Length > 0).ToArray();
            }
        }
        catch (Exception)
        {

        }
        return new string[0];
    }

    // Read access only, shared with other readers: the default of FileMode.Open asks for write access too, so
    // a read-only file could not be read and two requests reading at the same time locked each other out.
    private static FileStream OpenForReading(string modelFilePath)
    {
        return new FileStream(modelFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
    }
}
