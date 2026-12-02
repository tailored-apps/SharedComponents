using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.ML;
using Microsoft.ML.Data;
using TailoredApps.Shared.Mediator.ImageClassification.Domain.DataModel.Models;
using TailoredApps.Shared.Mediator.ImageClassification.Domain.Handlers.Commands;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Domain.Models;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Infrastructure;

namespace TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;

/// <summary>
/// Provides image classification and model training functionality using ML.NET.
/// </summary>
public class ImageClassificationService : IImageClassificationService

{
    private readonly IPredictionEnginePoolAdapter<InMemoryImageData, ImagePredictionScore> predictionEnginePool;
    private readonly IModelInfoService modelInfoService;

    // The description of the model file, kept for as long as the loaded model it was read for lives. When the
    // file is replaced and the pool does not reload it, predictions keep the description of the model that
    // still makes them instead of taking on that of the new file.
    private static readonly ConditionalWeakTable<object, ModelFileDescription> descriptions = new();

    /// <summary>
    /// Initializes a new instance of <see cref="ImageClassificationService"/>.
    /// </summary>
    /// <param name="predictionEnginePool">The prediction engine pool adapter used to run predictions.</param>
    /// <param name="modelInfoService">The service that provides metadata about the loaded model.</param>
    public ImageClassificationService(IPredictionEnginePoolAdapter<InMemoryImageData, ImagePredictionScore> predictionEnginePool, IModelInfoService modelInfoService)
    {
        this.predictionEnginePool = predictionEnginePool;
        this.modelInfoService = modelInfoService;
    }

    /// <summary>
    /// Retrieves metadata about the currently loaded ML model.
    /// </summary>
    /// <returns>A <see cref="ModelInfo"/> object containing the model's name, checksum, version, and labels.</returns>
    /// <remarks>
    /// The labels come from the <c>Labels.txt</c> entry of the model file and, for a model saved without that
    /// entry, from the loaded model itself.
    /// </remarks>
    public ModelInfo GetModelInfo()
    {
        return new ModelInfo(
            modelInfoService.ModelFileName,
            modelInfoService.ModelChecksum,
            modelInfoService.ModelVersion,
            GetLabels()
        );
    }

    /// <summary>
    /// Runs an image classification prediction on the provided image bytes.
    /// </summary>
    /// <param name="image">The raw byte content of the image to classify.</param>
    /// <param name="fileName">The original file name of the image, used for identification in the result.</param>
    /// <returns>
    /// An <see cref="ImagePrediction"/> with the predicted label and its score, the score of every label
    /// (<see cref="ImagePrediction.Scores"/>) and the description of the model (<see cref="ImagePrediction.ModelInfo"/>).
    /// </returns>
    /// <remarks>
    /// Both belong to the model that made the prediction, not to whatever the model file holds at that moment.
    /// The labels are the ones the loaded model names its scores with, and the file is described once for every
    /// loaded model, when that model is first used.
    /// <see cref="ImagePrediction.Scores"/> is <see langword="null"/> when the model does not name its scores or
    /// the names do not match the scores one to one. <see cref="ImagePrediction.ModelInfo"/> is
    /// <see langword="null"/> when <c>ImageClassification:ModelFilePath</c> is not configured, the file cannot be
    /// read, the pool replaced the model while the prediction ran, or the adapter is not the one this library
    /// registers, because the model behind another adapter cannot be told apart from the file.
    /// </remarks>
    public ImagePrediction Predict(byte[] image, string? fileName)
    {
        var imageData = new InMemoryImageData(image, null, fileName);

        ImagePredictionScore prediction;
        string[] labels;
        object? model = null;
        if (predictionEnginePool is IModelBoundPredictionEngine<InMemoryImageData, ImagePredictionScore> modelBound)
        {
            var result = modelBound.PredictWithModel(imageData);
            prediction = result.Prediction;
            labels = result.Labels;
            model = result.Model;
        }
        else
        {
            prediction = predictionEnginePool.Predict(imageData);
            labels = predictionEnginePool.GetLabels() ?? Array.Empty<string>();
        }

        var scores = prediction.Score ?? throw new InvalidOperationException("The model returned no scores.");

        ImagePrediction imagePrediction = new ImagePrediction()
        {
            PredictedScore = scores.Max(),
            FileName = fileName,
            PredictedLabel = prediction.PredictedLabel,
            ModelInfo = model == null ? null : DescribeModel(model, labels),
            Scores = MapScores(labels, scores)
        }
        ;
        return imagePrediction;

    }

    // The labels of the model file: its Labels.txt entry or, for a file saved without it, the labels of the
    // model the pool has loaded.
    private string[] GetLabels()
    {
        var labels = modelInfoService.Labels;
        if (labels != null && labels.Length > 0)
        {
            return labels;
        }

        return predictionEnginePool.GetLabels() ?? Array.Empty<string>();
    }

    private ModelInfo? DescribeModel(object model, string[] labels)
    {
        var path = modelInfoService.ModelFilePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (!descriptions.TryGetValue(model, out var description) || !string.Equals(description.Path, path, StringComparison.Ordinal))
        {
            try
            {
                description = new ModelFileDescription(path, modelInfoService.ModelFileName, modelInfoService.ModelChecksum, modelInfoService.ModelVersion);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return null;
            }

            descriptions.AddOrUpdate(model, description);
        }

        return new ModelInfo(description.Name, description.Checksum, description.Version, labels);
    }

    private static Dictionary<string, float>? MapScores(string[] labels, float[] scores)
    {
        if (labels.Length != scores.Length)
        {
            return null;
        }

        var result = new Dictionary<string, float>(labels.Length);
        for (var i = 0; i < labels.Length; i++)
        {
            if (!result.TryAdd(labels[i], scores[i]))
            {
                return null;
            }
        }

        return result;
    }

    private sealed class ModelFileDescription
    {
        public ModelFileDescription(string path, string? name, string checksum, string version)
        {
            Path = path;
            Name = name;
            Checksum = checksum;
            Version = version;
        }

        public string Path { get; }

        public string? Name { get; }

        public string Checksum { get; }

        public string Version { get; }
    }

    /// <summary>
    /// Trains an image classification model using the provided image dataset and saves it to disk.
    /// </summary>
    /// <param name="images">The collection of labelled image data used for training.</param>
    /// <param name="trainingSetFolder">The folder path containing the raw training image files.</param>
    /// <param name="modelDestFolderPath">The destination file path where the trained model will be saved.</param>
    /// <returns>
    /// A tuple containing an evaluation info string and an array of class label names discovered during training.
    /// </returns>
    public (string info, string[] labels) Train(IEnumerable<ImageData> images, string trainingSetFolder, string modelDestFolderPath)
    {
        var mlContext = new MLContext(seed: 1);
        IDataView dataView = mlContext.Data.LoadFromEnumerable(images);
        IDataView shuffledImageFileDataset = mlContext.Data.ShuffleRows(dataView);

        IDataView shuffledFullImageDataSet = mlContext.Transforms.Conversion
            .MapValueToKey(outputColumnName: "LabelAsKey", inputColumnName: "Label", keyOrdinality: Microsoft.ML.Transforms.ValueToKeyMappingEstimator.KeyOrdinality.ByValue)
            .Append(mlContext.Transforms.LoadRawImageBytes(
                    outputColumnName: "Image",
                    imageFolder: trainingSetFolder,
                    inputColumnName: "ImagePath"))
                .Fit(shuffledImageFileDataset)
                .Transform(shuffledImageFileDataset);

        var trainedTestData = mlContext.Data.TrainTestSplit(shuffledFullImageDataSet, testFraction: 0.2);
        IDataView trainDataView = trainedTestData.TrainSet;
        IDataView testDataView = trainedTestData.TestSet;

        var pipeline = mlContext.MulticlassClassification.Trainers
            .ImageClassification(featureColumnName: "Image", labelColumnName: "LabelAsKey", validationSet: testDataView)
            .Append(mlContext.Transforms.Conversion.MapKeyToValue(outputColumnName: "PredictedLabel", inputColumnName: "PredictedLabel"));

        var watch = Stopwatch.StartNew();

        ITransformer trainedModel = pipeline.Fit(trainDataView);
        watch.Stop();
        var elapsed = watch.ElapsedMilliseconds / 1000;
        var res = EvaluateModel(mlContext, testDataView, trainedModel);
        mlContext.Model.Save(trainedModel, trainDataView.Schema, modelDestFolderPath);
        return (res.info, res.labels);
    }

    /// <summary>
    /// Evaluates the trained model against the test data view and returns evaluation metrics and labels.
    /// </summary>
    /// <param name="mlContext">The ML.NET context used for evaluation.</param>
    /// <param name="testDataView">The data view containing the test dataset.</param>
    /// <param name="trainDataView">The trained transformer to evaluate.</param>
    /// <returns>A tuple of discovered class labels and a formatted metrics info string.</returns>
    internal (string[] labels, string info) EvaluateModel(MLContext mlContext, IDataView testDataView, ITransformer trainDataView)
    {
        var watch = Stopwatch.StartNew();
        var predictionDataView = trainDataView.Transform(testDataView);
        var labels = GetLabels(predictionDataView.Schema);
        var metrics = mlContext.MulticlassClassification.Evaluate(predictionDataView, labelColumnName: "LabelAsKey", predictedLabelColumnName: "PredictedLabel");

        watch.Stop();
        var elapsed = watch.ElapsedMilliseconds / 1000;
        return (labels, PrintMultiClassClassificationMetrics("TF DNN:", metrics));
    }

    /// <summary>
    /// Formats multiclass classification metrics into a human-readable string.
    /// </summary>
    /// <param name="name">A label or name prefix for the metrics output.</param>
    /// <param name="metrics">The <see cref="MulticlassClassificationMetrics"/> to format.</param>
    /// <returns>A string containing macro/micro accuracy, log loss, and per-class log loss values.</returns>
    private string PrintMultiClassClassificationMetrics(string name, MulticlassClassificationMetrics metrics)
    {

        var builder = new StringBuilder();

        builder.AppendLine($"accuracy macro {metrics.MacroAccuracy:0.####}, the closer to 1 better");
        builder.AppendLine($"accuracy micro {metrics.MicroAccuracy:0.####}, the closer to 1 better");
        builder.AppendLine($"LogLoss  {metrics.LogLoss:0.####}, the closer to 0 better");
        int i = 0;
        foreach (var classLogLoss in metrics.PerClassLogLoss)
        {
            i++;
            builder.AppendLine($"LogLoss for class {i} = {classLogLoss:0.####}, the closer to 0 better");

        }
        return builder.ToString();
    }

    /// <summary>
    /// Extracts class label names from the Score column's slot name annotations in the data view schema.
    /// </summary>
    /// <param name="schema">The <see cref="DataViewSchema"/> to read label annotations from.</param>
    /// <returns>An array of label name strings.</returns>
    public string[] GetLabels(DataViewSchema schema)
    {
        var labelBuffer = new VBuffer<ReadOnlyMemory<char>>();
        schema["Score"].Annotations.GetValue("SlotNames", ref labelBuffer);
        return labelBuffer.DenseValues().Select(l => l.ToString()).ToArray();
    }

}
