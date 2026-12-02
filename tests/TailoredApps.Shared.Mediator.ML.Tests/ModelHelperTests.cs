using System;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;
using Xunit;

namespace TailoredApps.Shared.Mediator.ML.Tests;

public class ModelHelperTests : IDisposable
{
    private readonly ModelHelper sut = new ModelHelper();
    private readonly string workFolder;

    public ModelHelperTests()
    {
        workFolder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workFolder);
    }

    public void Dispose()
    {
        if (Directory.Exists(workFolder))
        {
            Directory.Delete(workFolder, recursive: true);
        }
    }

    private string CreateEmptyZip()
    {
        var path = Path.Combine(workFolder, Guid.NewGuid().ToString("N") + ".zip");
        using var fileStream = new FileStream(path, FileMode.CreateNew);
        using var archive = new ZipArchive(fileStream, ZipArchiveMode.Create);
        return path;
    }

    [Fact]
    public void When_GetChecksum_Is_Called_Should_Return_Lower_Case_Md5_Of_File_Content()
    {
        // arrange
        var path = Path.Combine(workFolder, "checksum.bin");
        File.WriteAllText(path, "hello");

        // act
        var checksum = sut.GetChecksum(path);

        // assert
        Assert.Equal("5d41402abc4b2a76b9719d911017c592", checksum);
    }

    [Fact]
    public void When_File_Content_Changes_GetChecksum_Should_Return_The_New_Checksum()
    {
        // arrange
        var path = Path.Combine(workFolder, "changing.bin");
        File.WriteAllText(path, "hello");
        var first = sut.GetChecksum(path);

        // act
        File.WriteAllText(path, "hello world");
        var second = sut.GetChecksum(path);

        // assert
        Assert.Equal("5d41402abc4b2a76b9719d911017c592", first);
        Assert.Equal("5eb63bbbe01eeed093cb22bb8f5acdc3", second);
    }

    [Fact]
    public void When_File_Of_The_Same_Size_Is_Written_Later_GetChecksum_Should_Return_The_New_Checksum()
    {
        // arrange
        var path = Path.Combine(workFolder, "same-size.bin");
        File.WriteAllText(path, "hello");
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc));
        var first = sut.GetChecksum(path);

        // act
        File.WriteAllText(path, "jello");
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 10, 0, 1, DateTimeKind.Utc));
        var second = sut.GetChecksum(path);

        // assert
        Assert.Equal("5d41402abc4b2a76b9719d911017c592", first);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void When_File_Is_Unchanged_GetChecksum_Should_Return_The_Same_Checksum_From_Another_Instance()
    {
        // arrange
        var path = Path.Combine(workFolder, "unchanged.bin");
        File.WriteAllText(path, "hello");
        var first = sut.GetChecksum(path);

        // act
        var second = new ModelHelper().GetChecksum(path);

        // assert
        Assert.Equal(first, second);
    }

    [Fact]
    public void When_File_Does_Not_Exist_GetChecksum_Should_Throw_FileNotFoundException()
    {
        // arrange
        var path = Path.Combine(workFolder, "missing.bin");

        // act & assert
        Assert.Throws<FileNotFoundException>(() => sut.GetChecksum(path));
    }

    [Fact]
    public void When_Archive_Is_Read_Only_Should_Still_Read_Version_And_Labels()
    {
        // arrange
        var path = CreateEmptyZip();
        var version = sut.AddVersion(path);
        sut.AddLabels(path, new[] { "red", "green" });
        File.SetAttributes(path, FileAttributes.ReadOnly);

        try
        {
            // act
            var readVersion = sut.GetVersion(path);
            var readLabels = sut.GetLabels(path);

            // assert
            Assert.Equal(version, readVersion);
            Assert.Equal(new[] { "red", "green" }, readLabels);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    public void When_Archive_Is_Being_Read_By_Another_Reader_Should_Still_Read_Version_And_Labels()
    {
        // arrange
        var path = CreateEmptyZip();
        var version = sut.AddVersion(path);
        sut.AddLabels(path, new[] { "red", "green" });
        using var otherReader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        // act
        var readVersion = sut.GetVersion(path);
        var readLabels = sut.GetLabels(path);

        // assert
        Assert.Equal(version, readVersion);
        Assert.Equal(new[] { "red", "green" }, readLabels);
    }

    [Fact]
    public void When_AddVersion_Is_Called_Should_Return_Timestamp_Version_And_Store_It_In_Archive()
    {
        // arrange
        var path = CreateEmptyZip();

        // act
        var version = sut.AddVersion(path);

        // assert
        Assert.Matches(new Regex(@"^\d{8}\.\d{6}$"), version);
        Assert.Equal(version, sut.GetVersion(path));
    }

    [Fact]
    public void When_GetVersion_Is_Called_On_Archive_Without_Version_Entry_Should_Return_Unknown()
    {
        // arrange
        var path = CreateEmptyZip();

        // act
        var version = sut.GetVersion(path);

        // assert
        Assert.Equal("UNKNOWN", version);
    }

    [Fact]
    public void When_GetVersion_Is_Called_On_Missing_File_Should_Return_Unknown()
    {
        // arrange
        var path = Path.Combine(workFolder, "does-not-exist.zip");

        // act
        var version = sut.GetVersion(path);

        // assert
        Assert.Equal("UNKNOWN", version);
    }

    [Fact]
    public void When_GetVersion_Is_Called_On_File_That_Is_Not_A_Zip_Should_Return_Unknown()
    {
        // arrange
        var path = Path.Combine(workFolder, "not-a-zip.zip");
        File.WriteAllText(path, "plain text, not a zip archive");

        // act
        var version = sut.GetVersion(path);

        // assert
        Assert.Equal("UNKNOWN", version);
    }

    [Fact]
    public void When_GetLabels_Is_Called_On_Archive_Without_Labels_Entry_Should_Return_Empty_Array()
    {
        // arrange
        var path = CreateEmptyZip();

        // act
        var labels = sut.GetLabels(path);

        // assert
        Assert.Empty(labels);
    }

    [Fact]
    public void When_GetLabels_Is_Called_On_Missing_File_Should_Return_Empty_Array()
    {
        // arrange
        var path = Path.Combine(workFolder, "does-not-exist.zip");

        // act
        var labels = sut.GetLabels(path);

        // assert
        Assert.Empty(labels);
    }

    [Fact]
    public void When_AddLabels_Is_Called_Should_Store_Labels_Readable_By_GetLabels()
    {
        // arrange
        var path = CreateEmptyZip();

        // act
        sut.AddLabels(path, new[] { "red", "green", "blue" });

        // assert
        Assert.Equal(new[] { "red", "green", "blue" }, sut.GetLabels(path));
    }

    [Fact]
    public void When_AddLabels_Is_Called_Should_Not_Affect_Version_Entry()
    {
        // arrange
        var path = CreateEmptyZip();

        // act
        sut.AddLabels(path, new[] { "red", "green" });

        // assert
        Assert.Equal("UNKNOWN", sut.GetVersion(path));
    }

    [Fact]
    public void When_AddVersion_Is_Followed_By_AddLabels_Should_Keep_Version_And_Labels_Independent()
    {
        // arrange
        var path = CreateEmptyZip();

        // act
        var version = sut.AddVersion(path);
        sut.AddLabels(path, new[] { "red", "green" });

        // assert
        Assert.Equal(version, sut.GetVersion(path));
        Assert.Equal(new[] { "red", "green" }, sut.GetLabels(path));
    }
}
