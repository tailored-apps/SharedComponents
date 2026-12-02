using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.ML;
using Microsoft.Extensions.Options;
using Microsoft.ML;
using TailoredApps.Shared.Mediator.ImageClassification.Domain.DataModel.Models;
using TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Domain.Models;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Infrastructure;
using Xunit;

namespace TailoredApps.Shared.Mediator.ML.Tests;

/// <summary>
/// The whole path from a model file to a prediction, against a real prediction engine pool: which model a
/// prediction says it came from when the file is loaded, replaced, reloaded or loaded in another way.
/// The models are small classifiers trained here; they tell the label from the file name.
/// </summary>
public class ModelFileLoadingTests : IDisposable
{
    private static readonly string[] Colours = { "blue", "green", "red" };
    private static readonly string[] Shapes = { "circle", "square", "triangle" };

    private readonly ModelHelper modelHelper = new ModelHelper();
    private readonly string workFolder;
    private readonly string modelPath;

    public ModelFileLoadingTests()
    {
        workFolder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workFolder);
        modelPath = Path.Combine(workFolder, "model.zip");
    }

    public void Dispose()
    {
        if (Directory.Exists(workFolder))
        {
            Directory.Delete(workFolder, recursive: true);
        }
    }

    [Fact]
    public void When_Model_Is_Loaded_With_FromModelFile_Prediction_Should_Describe_The_Loaded_File()
    {
        // arrange
        var version = SaveModel(modelPath, Colours);
        var checksum = modelHelper.GetChecksum(modelPath);
        using var provider = BuildProvider(pool => pool.FromModelFile(modelPath, watchForChanges: false));
        var sut = CreateService(provider);

        // act
        var prediction = sut.Predict(new byte[] { 1 }, "red-7.png");

        // assert
        Assert.Equal("red", prediction.PredictedLabel);
        Assert.Equal(Colours, prediction.Scores.Keys.ToArray());
        Assert.Equal(prediction.PredictedScore, prediction.Scores["red"]);
        Assert.NotNull(prediction.ModelInfo);
        Assert.Equal("model.zip", prediction.ModelInfo.Name);
        Assert.Equal(checksum, prediction.ModelInfo.Checksum);
        Assert.Equal(version, prediction.ModelInfo.Version);
        Assert.Equal(Colours, prediction.ModelInfo.Labels);
    }

    [Fact]
    public void When_Model_File_Is_Replaced_After_Loading_But_Before_The_First_Prediction_Should_Describe_The_Loaded_Model()
    {
        // arrange: the pool loads the colours; nothing has been classified yet
        var version = SaveModel(modelPath, Colours);
        var checksum = modelHelper.GetChecksum(modelPath);
        using var provider = BuildProvider(pool => pool.FromModelFile(modelPath, watchForChanges: false));
        var sut = CreateService(provider);

        // act: the shapes take the file's place, with their own version and labels, and only then comes
        // the first classification
        ReplaceModel(Shapes);
        var prediction = sut.Predict(new byte[] { 1 }, "red-7.png");

        // assert: the colours predicted, and it is the colours that are described
        Assert.NotEqual(checksum, modelHelper.GetChecksum(modelPath));
        Assert.Equal("red", prediction.PredictedLabel);
        Assert.Equal(Colours, prediction.Scores.Keys.ToArray());
        Assert.Equal(checksum, prediction.ModelInfo.Checksum);
        Assert.Equal(version, prediction.ModelInfo.Version);
        Assert.Equal(Colours, prediction.ModelInfo.Labels);
    }

    [Fact]
    public void When_Model_File_Is_Replaced_Without_A_Reload_Predictions_Should_Keep_Describing_The_Loaded_Model()
    {
        // arrange
        SaveModel(modelPath, Colours);
        var checksum = modelHelper.GetChecksum(modelPath);
        using var provider = BuildProvider(pool => pool.FromModelFile(modelPath, watchForChanges: false));
        var sut = CreateService(provider);
        var before = sut.Predict(new byte[] { 1 }, "red-7.png");

        // act
        ReplaceModel(Shapes);
        var after = sut.Predict(new byte[] { 1 }, "red-8.png");

        // assert
        Assert.Equal(checksum, before.ModelInfo.Checksum);
        Assert.Equal(checksum, after.ModelInfo.Checksum);
        Assert.Equal("red", after.PredictedLabel);
        Assert.Equal(Colours, after.Scores.Keys.ToArray());
    }

    [Fact]
    public void When_Watched_Model_File_Is_Replaced_Predictions_Should_Move_To_The_New_Model_With_Its_Own_Description()
    {
        // arrange
        SaveModel(modelPath, Colours);
        var firstChecksum = modelHelper.GetChecksum(modelPath);
        using var provider = BuildProvider(pool => pool.FromModelFile(modelPath, watchForChanges: true));
        var sut = CreateService(provider);
        Assert.Equal(firstChecksum, sut.Predict(new byte[] { 1 }, "red-7.png").ModelInfo.Checksum);

        // act
        var secondVersion = ReplaceModel(Shapes);
        var secondChecksum = modelHelper.GetChecksum(modelPath);
        ImagePrediction prediction = null;
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            prediction = sut.Predict(new byte[] { 1 }, "square-3.png");
            if (prediction.ModelInfo != null && prediction.ModelInfo.Checksum == secondChecksum)
            {
                break;
            }

            Thread.Sleep(100);
        }

        // assert: never a mix of one model's scores with the other's description
        Assert.NotNull(prediction.ModelInfo);
        Assert.Equal(secondChecksum, prediction.ModelInfo.Checksum);
        Assert.Equal(secondVersion, prediction.ModelInfo.Version);
        Assert.Equal(Shapes, prediction.ModelInfo.Labels);
        Assert.Equal(Shapes, prediction.Scores.Keys.ToArray());
        Assert.Equal("square", prediction.PredictedLabel);
    }

    [Fact]
    public void When_Watched_Model_File_Becomes_Unreadable_Predictions_Should_Stay_With_The_Loaded_Model()
    {
        // arrange
        SaveModel(modelPath, Colours);
        var checksum = modelHelper.GetChecksum(modelPath);
        using var provider = BuildProvider(pool => pool.FromModelFile(modelPath, watchForChanges: true));
        var sut = CreateService(provider);
        sut.Predict(new byte[] { 1 }, "red-7.png");

        // act: something that is not a model lands in the file
        File.WriteAllText(modelPath, "not a model");
        Thread.Sleep(1500);
        var prediction = sut.Predict(new byte[] { 1 }, "red-8.png");

        // assert
        Assert.Equal("red", prediction.PredictedLabel);
        Assert.Equal(checksum, prediction.ModelInfo.Checksum);
    }

    [Fact]
    public async Task When_Watched_Model_File_Is_Replaced_Under_Load_No_Prediction_Should_Mix_Two_Models()
    {
        // arrange: the colours are loaded and four threads classify without a pause
        SaveModel(modelPath, Colours);
        var coloursChecksum = modelHelper.GetChecksum(modelPath);
        var (next, _) = PrepareNextModel(Shapes);
        var shapesChecksum = modelHelper.GetChecksum(next);
        using var provider = BuildProvider(pool => pool.FromModelFile(modelPath, watchForChanges: true));
        var sut = CreateService(provider);
        sut.Predict(new byte[] { 1 }, "red-7.png");

        var mixed = new ConcurrentQueue<string>();
        var shapesSeen = 0;
        using var stop = new CancellationTokenSource();
        var workers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                var prediction = sut.Predict(new byte[] { 1 }, "red-7.png");
                var ofColours = prediction.Scores.Keys.SequenceEqual(Colours);
                var expected = ofColours ? coloursChecksum : shapesChecksum;
                if (prediction.ModelInfo == null || prediction.ModelInfo.Checksum != expected)
                {
                    mixed.Enqueue($"scores of {(ofColours ? "colours" : "shapes")} with {prediction.ModelInfo?.Checksum ?? "no description"}");
                }

                if (!ofColours)
                {
                    Interlocked.Increment(ref shapesSeen);
                }
            }
        })).ToArray();

        // act: the shapes take the file's place while the threads run
        Thread.Sleep(300);
        File.Move(next, modelPath, overwrite: true);
        var watch = Stopwatch.StartNew();
        while (Volatile.Read(ref shapesSeen) == 0 && watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            Thread.Sleep(50);
        }

        Thread.Sleep(500);
        stop.Cancel();
        await Task.WhenAll(workers);

        // assert: every prediction named the model that made it, and none of the old engines is left
        Assert.True(shapesSeen > 0, "The replaced model file was not loaded.");
        Assert.Empty(mixed);
        for (var i = 0; i < 200; i++)
        {
            var prediction = sut.Predict(new byte[] { 1 }, "red-7.png");
            Assert.Equal(Shapes, prediction.Scores.Keys.ToArray());
            Assert.Equal(shapesChecksum, prediction.ModelInfo.Checksum);
        }
    }

    [Fact]
    public void When_Writer_Still_Holds_The_Watched_File_The_New_Model_Should_Be_Loaded_Once_It_Lets_Go()
    {
        // arrange
        SaveModel(modelPath, Colours);
        var coloursChecksum = modelHelper.GetChecksum(modelPath);
        var (next, shapesVersion) = PrepareNextModel(Shapes);
        var shapesChecksum = modelHelper.GetChecksum(next);
        var shapesBytes = File.ReadAllBytes(next);
        using var provider = BuildProvider(pool => pool.FromModelFile(modelPath, watchForChanges: true));
        var sut = CreateService(provider);
        sut.Predict(new byte[] { 1 }, "red-7.png");

        // act: the file is written in place through a handle that shares nothing and stays open after its last
        // write, so every change the system reports finds the file locked
        ImagePrediction whileLocked;
        using (var writer = new FileStream(modelPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            writer.Write(shapesBytes);
            writer.Flush(flushToDisk: true);
            Thread.Sleep(2500);
            whileLocked = sut.Predict(new byte[] { 1 }, "red-7.png");
        }

        ImagePrediction afterwards = null;
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(40))
        {
            afterwards = sut.Predict(new byte[] { 1 }, "square-3.png");
            if (afterwards.ModelInfo != null && afterwards.ModelInfo.Checksum == shapesChecksum)
            {
                break;
            }

            Thread.Sleep(100);
        }

        // assert
        Assert.Equal(coloursChecksum, whileLocked.ModelInfo.Checksum);
        Assert.Equal(Colours, whileLocked.Scores.Keys.ToArray());
        Assert.Equal(shapesChecksum, afterwards.ModelInfo.Checksum);
        Assert.Equal(shapesVersion, afterwards.ModelInfo.Version);
        Assert.Equal(Shapes, afterwards.Scores.Keys.ToArray());
    }

    [Fact]
    public void When_Model_Is_Loaded_With_FromFile_Prediction_Should_Have_Scores_But_No_Model_Description()
    {
        // arrange: loaded by ML.NET, which does not describe what it loads, with the same file configured
        SaveModel(modelPath, Colours);
        using var provider = BuildProvider(pool => pool.FromFile(modelPath, watchForChanges: false));
        var sut = CreateService(provider);

        // act
        var prediction = sut.Predict(new byte[] { 1 }, "red-7.png");

        // assert
        Assert.Equal("red", prediction.PredictedLabel);
        Assert.Equal(Colours, prediction.Scores.Keys.ToArray());
        Assert.Null(prediction.ModelInfo);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void When_Model_File_Does_Not_Exist_The_Pool_Should_Report_The_Missing_File(bool watchForChanges)
    {
        // arrange
        using var provider = BuildProvider(pool => pool.FromModelFile(modelPath, watchForChanges));

        // act & assert: the file is opened when the pool is first asked for
        Assert.Throws<FileNotFoundException>(() => CreateService(provider));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void When_Model_Directory_Does_Not_Exist_The_Pool_Should_Report_The_Missing_Directory(bool watchForChanges)
    {
        // arrange
        var missing = Path.Combine(workFolder, "missing", "model.zip");
        using var provider = BuildProvider(pool => pool.FromModelFile(missing, watchForChanges));

        // act & assert
        Assert.Throws<DirectoryNotFoundException>(() => CreateService(provider));
    }

    [Fact]
    public void When_FromModelFile_Is_Given_No_Path_Should_Throw_ArgumentException()
    {
        // arrange
        var builder = new ServiceCollection().AddPredictionEnginePool<InMemoryImageData, ImagePredictionScore>();

        // act & assert
        Assert.Throws<ArgumentNullException>(() => builder.FromModelFile(null));
        Assert.Throws<ArgumentException>(() => builder.FromModelFile(" "));
    }

    private static ServiceProvider BuildProvider(Action<PredictionEnginePoolBuilder<InMemoryImageData, ImagePredictionScore>> load)
    {
        var services = new ServiceCollection();
        load(services.AddPredictionEnginePool<InMemoryImageData, ImagePredictionScore>().AddAdapter());
        return services.BuildServiceProvider();
    }

    private ImageClassificationService CreateService(ServiceProvider provider)
    {
        var adapter = provider.GetRequiredService<IPredictionEnginePoolAdapter<InMemoryImageData, ImagePredictionScore>>();
        var options = Options.Create(new ImageClassificationOptions { ModelFilePath = modelPath });
        return new ImageClassificationService(adapter, new ModelInfoService(options, modelHelper));
    }

    // Writes the next model beside the model file and moves it into place, the way a deployment replaces a
    // file: readers see either the old file or the new one, never a half-written one.
    private string ReplaceModel(string[] labels)
    {
        var (next, version) = PrepareNextModel(labels);
        File.Move(next, modelPath, overwrite: true);
        return version;
    }

    // The next model, complete, beside the model file.
    private (string Path, string Version) PrepareNextModel(string[] labels)
    {
        var next = Path.Combine(workFolder, "next.zip");
        var version = SaveModel(next, labels, versionOffset: TimeSpan.FromDays(1));
        modelHelper.AddLabels(next, labels);
        return (next, version);
    }

    private string SaveModel(string path, string[] labels, TimeSpan versionOffset = default)
    {
        var mlContext = new MLContext(seed: 1);
        var samples = labels
            .SelectMany(label => Enumerable.Range(0, 30).Select(i => new InMemoryImageData(new byte[] { 1 }, label, $"{label}-{i}.png")))
            .ToArray();
        var data = mlContext.Data.LoadFromEnumerable(samples);
        var pipeline = mlContext.Transforms.Conversion
            .MapValueToKey("LabelAsKey", nameof(InMemoryImageData.Label), keyOrdinality: Microsoft.ML.Transforms.ValueToKeyMappingEstimator.KeyOrdinality.ByValue)
            .Append(mlContext.Transforms.Text.FeaturizeText("Features", nameof(InMemoryImageData.FileName)))
            .Append(mlContext.MulticlassClassification.Trainers.SdcaMaximumEntropy("LabelAsKey", "Features"))
            .Append(mlContext.Transforms.Conversion.MapKeyToValue("PredictedLabel", "PredictedLabel"));
        mlContext.Model.Save(pipeline.Fit(data), data.Schema, path);

        // AddVersion stamps the current second; two models saved within one second still get different versions.
        var version = (DateTime.Now + versionOffset).ToString("yyyyMMdd.HHmmss");
        using (var archive = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Update))
        using (var writer = new StreamWriter(archive.CreateEntry("Version.txt").Open()))
        {
            writer.WriteLine(version);
        }

        return version;
    }
}
