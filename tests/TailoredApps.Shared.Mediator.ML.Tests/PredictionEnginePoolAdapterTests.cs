using System;
using System.IO;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.ML;
using Microsoft.ML;
using Microsoft.ML.Data;
using TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Infrastructure;
using Xunit;

namespace TailoredApps.Shared.Mediator.ML.Tests;

/// <summary>
/// The adapter against real ML.NET models: small ones trained here on a handful of numbers, saved to a file
/// and loaded through the prediction engine pool the way an application loads its model.
/// </summary>
public class PredictionEnginePoolAdapterTests : IDisposable
{
    private readonly string workFolder;

    public PredictionEnginePoolAdapterTests()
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

    [Fact]
    public void When_Model_Is_A_Classifier_GetLabels_Should_Return_Its_Labels_In_Score_Order()
    {
        // arrange
        using var provider = BuildProvider<ColorPrediction>(SaveClassifier());
        var sut = provider.GetRequiredService<IPredictionEnginePoolAdapter<ColorSample, ColorPrediction>>();

        // act
        var labels = sut.GetLabels();
        var prediction = sut.Predict(new ColorSample { Red = 0.05f, Green = 0.1f, Blue = 0.95f });

        // assert
        Assert.Equal(new[] { "blue", "green", "red" }, labels);
        Assert.Equal("blue", prediction.PredictedLabel);
        Assert.Equal(labels.Length, prediction.Score.Length);
        Assert.Equal("blue", labels[Array.IndexOf(prediction.Score, prediction.Score.Max())]);
    }

    [Fact]
    public void When_GetLabels_Is_Called_Many_Times_Should_Keep_Returning_The_Same_Labels()
    {
        // arrange
        using var provider = BuildProvider<ColorPrediction>(SaveClassifier());
        var sut = provider.GetRequiredService<IPredictionEnginePoolAdapter<ColorSample, ColorPrediction>>();

        // act
        var all = Enumerable.Range(0, 50).Select(_ => sut.GetLabels()).ToList();

        // assert
        Assert.All(all, labels => Assert.Equal(new[] { "blue", "green", "red" }, labels));
    }

    [Fact]
    public void When_Model_Scores_Are_Not_Named_GetLabels_Should_Return_Empty_Array()
    {
        // arrange
        using var provider = BuildProvider<BrightnessPrediction>(SaveRegression());
        var sut = provider.GetRequiredService<IPredictionEnginePoolAdapter<ColorSample, BrightnessPrediction>>();

        // act
        var labels = sut.GetLabels();

        // assert
        Assert.Empty(labels);
    }

    [Fact]
    public void When_Predicting_With_The_Model_Should_Return_The_Labels_And_The_Model_Of_The_Engine()
    {
        // arrange
        using var provider = BuildProvider<ColorPrediction>(SaveClassifier());
        var sut = (IModelBoundPredictionEngine<ColorSample, ColorPrediction>)
            provider.GetRequiredService<IPredictionEnginePoolAdapter<ColorSample, ColorPrediction>>();

        // act
        var first = sut.PredictWithModel(new ColorSample { Red = 0.95f, Green = 0.1f, Blue = 0.05f });
        var second = sut.PredictWithModel(new ColorSample { Red = 0.05f, Green = 0.9f, Blue = 0.1f });

        // assert
        Assert.Equal("red", first.Prediction.PredictedLabel);
        Assert.Equal("green", second.Prediction.PredictedLabel);
        Assert.Equal(new[] { "blue", "green", "red" }, first.Labels);
        Assert.NotNull(first.Model);
        Assert.Same(first.Model, second.Model);
    }

    private ServiceProvider BuildProvider<TPrediction>(string modelPath) where TPrediction : class, new()
    {
        var services = new ServiceCollection();
        services.AddPredictionEnginePool<ColorSample, TPrediction>()
            .FromFile(modelPath, watchForChanges: false)
            .AddAdapter();
        return services.BuildServiceProvider();
    }

    private string SaveClassifier()
    {
        var mlContext = new MLContext(seed: 1);
        var data = mlContext.Data.LoadFromEnumerable(Samples());
        var pipeline = mlContext.Transforms.Conversion
            .MapValueToKey("LabelAsKey", nameof(ColorSample.Label), keyOrdinality: Microsoft.ML.Transforms.ValueToKeyMappingEstimator.KeyOrdinality.ByValue)
            .Append(mlContext.Transforms.Concatenate("Features", nameof(ColorSample.Red), nameof(ColorSample.Green), nameof(ColorSample.Blue)))
            .Append(mlContext.MulticlassClassification.Trainers.SdcaMaximumEntropy("LabelAsKey", "Features"))
            .Append(mlContext.Transforms.Conversion.MapKeyToValue("PredictedLabel", "PredictedLabel"));

        return Save(mlContext, pipeline.Fit(data), data.Schema, "classifier.zip");
    }

    private string SaveRegression()
    {
        var mlContext = new MLContext(seed: 1);
        var data = mlContext.Data.LoadFromEnumerable(Samples());
        var pipeline = mlContext.Transforms
            .Concatenate("Features", nameof(ColorSample.Red), nameof(ColorSample.Green), nameof(ColorSample.Blue))
            .Append(mlContext.Regression.Trainers.Sdca(nameof(ColorSample.Brightness), "Features"));

        return Save(mlContext, pipeline.Fit(data), data.Schema, "regression.zip");
    }

    private string Save(MLContext mlContext, ITransformer model, DataViewSchema schema, string fileName)
    {
        var path = Path.Combine(workFolder, fileName);
        mlContext.Model.Save(model, schema, path);
        return path;
    }

    private static ColorSample[] Samples()
    {
        var random = new Random(1);
        float High() => 0.8f + (float)random.NextDouble() * 0.2f;
        float Low() => (float)random.NextDouble() * 0.2f;

        return Enumerable.Range(0, 40).SelectMany(_ => new[]
        {
            new ColorSample { Red = High(), Green = Low(), Blue = Low(), Label = "red", Brightness = 0.3f },
            new ColorSample { Red = Low(), Green = High(), Blue = Low(), Label = "green", Brightness = 0.6f },
            new ColorSample { Red = Low(), Green = Low(), Blue = High(), Label = "blue", Brightness = 0.1f },
        }).ToArray();
    }

    public class ColorSample
    {
        public float Red { get; set; }

        public float Green { get; set; }

        public float Blue { get; set; }

        public string Label { get; set; }

        public float Brightness { get; set; }
    }

    public class ColorPrediction
    {
        public string PredictedLabel { get; set; }

        public float[] Score { get; set; }
    }

    public class BrightnessPrediction
    {
        public float Score { get; set; }
    }
}
