using System;
using System.IO;
using Moq;
using TailoredApps.Shared.MediatR.ImageClassification.Infrastructure;
using TailoredApps.Shared.MediatR.ImageClassification.Interfaces.Domain.Models;
using TailoredApps.Shared.MediatR.ImageClassification.Interfaces.Infrastructure;
using Xunit;

namespace TailoredApps.Shared.MediatR.ML.Tests;

public class ImageClassificationServiceTests
{
    private readonly Mock<IPredictionEnginePoolAdapter<InMemoryImageData, ImagePredictionScore>> predictionEnginePoolMock;
    private readonly Mock<IModelInfoService> modelInfoServiceMock;
    private readonly ImageClassificationService sut;

    public ImageClassificationServiceTests()
    {
        predictionEnginePoolMock = new Mock<IPredictionEnginePoolAdapter<InMemoryImageData, ImagePredictionScore>>();
        modelInfoServiceMock = new Mock<IModelInfoService>();
        sut = new ImageClassificationService(predictionEnginePoolMock.Object, modelInfoServiceMock.Object);
    }

    [Fact]
    public void When_Model_Has_No_Known_Labels_And_No_Configured_File_Predict_Should_Leave_Scores_And_ModelInfo_Null()
    {
        // arrange
        var imageBytes = new byte[] { 1, 2, 3 };
        predictionEnginePoolMock
            .Setup(p => p.Predict(It.IsAny<InMemoryImageData>()))
            .Returns(new ImagePredictionScore
            {
                PredictedLabel = "red",
                Score = new[] { 0.1f, 0.7f, 0.2f }
            });

        // act
        var prediction = sut.Predict(imageBytes, "testred.png");

        // assert
        Assert.Equal("testred.png", prediction.FileName);
        Assert.Equal("red", prediction.PredictedLabel);
        Assert.Equal(0.7f, prediction.PredictedScore);
        Assert.Null(prediction.Scores);
        Assert.Null(prediction.ModelInfo);
    }

    [Fact]
    public void When_Model_File_Has_Labels_Predict_Should_Return_Every_Score_And_The_Model_Description()
    {
        // arrange
        var labels = new[] { "blue", "green", "red" };
        SetupModelFile(labels);
        SetupPrediction("green", 0.1f, 0.7f, 0.2f);

        // act
        var prediction = sut.Predict(new byte[] { 1, 2, 3 }, "testgreen.png");

        // assert
        Assert.Equal("green", prediction.PredictedLabel);
        Assert.Equal(0.7f, prediction.PredictedScore);
        Assert.NotNull(prediction.Scores);
        Assert.Equal(3, prediction.Scores.Count);
        Assert.Equal(0.1f, prediction.Scores["blue"]);
        Assert.Equal(0.7f, prediction.Scores["green"]);
        Assert.Equal(0.2f, prediction.Scores["red"]);
        Assert.NotNull(prediction.ModelInfo);
        Assert.Equal("image.zip", prediction.ModelInfo.Name);
        Assert.Equal("abc123", prediction.ModelInfo.Checksum);
        Assert.Equal("20260820.101010", prediction.ModelInfo.Version);
        Assert.Same(labels, prediction.ModelInfo.Labels);
        predictionEnginePoolMock.Verify(p => p.GetLabels(), Times.Never);
    }

    [Fact]
    public void When_Model_File_Has_No_Labels_Predict_Should_Take_Them_From_The_Loaded_Model()
    {
        // arrange
        var labels = new[] { "blue", "green", "red" };
        SetupModelFile(Array.Empty<string>());
        predictionEnginePoolMock.Setup(p => p.GetLabels()).Returns(labels);
        SetupPrediction("red", 0.05f, 0.15f, 0.8f);

        // act
        var prediction = sut.Predict(new byte[] { 1, 2, 3 }, "testred.png");

        // assert
        Assert.NotNull(prediction.Scores);
        Assert.Equal(0.05f, prediction.Scores["blue"]);
        Assert.Equal(0.15f, prediction.Scores["green"]);
        Assert.Equal(0.8f, prediction.Scores["red"]);
        Assert.NotNull(prediction.ModelInfo);
        Assert.Same(labels, prediction.ModelInfo.Labels);
    }

    [Fact]
    public void When_Model_File_Is_Not_Configured_Predict_Should_Return_Scores_Without_Reading_The_File()
    {
        // arrange
        predictionEnginePoolMock.Setup(p => p.GetLabels()).Returns(new[] { "blue", "green", "red" });
        SetupPrediction("blue", 0.6f, 0.3f, 0.1f);

        // act
        var prediction = sut.Predict(new byte[] { 1, 2, 3 }, "testblue.png");

        // assert
        Assert.NotNull(prediction.Scores);
        Assert.Equal(0.6f, prediction.Scores["blue"]);
        Assert.Null(prediction.ModelInfo);
        modelInfoServiceMock.VerifyGet(m => m.ModelChecksum, Times.Never);
        modelInfoServiceMock.VerifyGet(m => m.ModelVersion, Times.Never);
    }

    [Fact]
    public void When_Model_File_Cannot_Be_Read_Predict_Should_Still_Return_The_Prediction()
    {
        // arrange
        SetupModelFile(new[] { "blue", "green", "red" });
        modelInfoServiceMock.SetupGet(m => m.ModelChecksum).Throws(new FileNotFoundException("no model"));
        SetupPrediction("green", 0.1f, 0.7f, 0.2f);

        // act
        var prediction = sut.Predict(new byte[] { 1, 2, 3 }, "testgreen.png");

        // assert
        Assert.Equal("green", prediction.PredictedLabel);
        Assert.Equal(0.7f, prediction.PredictedScore);
        Assert.NotNull(prediction.Scores);
        Assert.Null(prediction.ModelInfo);
    }

    [Fact]
    public void When_Labels_Do_Not_Match_The_Scores_Predict_Should_Leave_Scores_Null()
    {
        // arrange
        SetupModelFile(new[] { "blue", "green" });
        SetupPrediction("red", 0.1f, 0.2f, 0.7f);

        // act
        var prediction = sut.Predict(new byte[] { 1, 2, 3 }, "testred.png");

        // assert
        Assert.Equal("red", prediction.PredictedLabel);
        Assert.Equal(0.7f, prediction.PredictedScore);
        Assert.Null(prediction.Scores);
        Assert.NotNull(prediction.ModelInfo);
    }

    [Fact]
    public void When_A_Label_Repeats_Predict_Should_Leave_Scores_Null()
    {
        // arrange
        SetupModelFile(new[] { "blue", "blue", "red" });
        SetupPrediction("red", 0.1f, 0.2f, 0.7f);

        // act
        var prediction = sut.Predict(new byte[] { 1, 2, 3 }, "testred.png");

        // assert
        Assert.Equal(0.7f, prediction.PredictedScore);
        Assert.Null(prediction.Scores);
    }

    [Fact]
    public void When_Predict_Is_Called_Should_Forward_Image_Bytes_And_FileName_To_Engine()
    {
        // arrange
        var imageBytes = new byte[] { 9, 8, 7 };
        InMemoryImageData capturedInput = null;
        predictionEnginePoolMock
            .Setup(p => p.Predict(It.IsAny<InMemoryImageData>()))
            .Callback<InMemoryImageData>(input => capturedInput = input)
            .Returns(new ImagePredictionScore { PredictedLabel = "green", Score = new[] { 1f } });

        // act
        sut.Predict(imageBytes, "photo.png");

        // assert
        Assert.NotNull(capturedInput);
        Assert.Same(imageBytes, capturedInput.Image);
        Assert.Equal("photo.png", capturedInput.FileName);
        Assert.Null(capturedInput.Label);
        predictionEnginePoolMock.Verify(p => p.Predict(It.IsAny<InMemoryImageData>()), Times.Once);
    }

    [Fact]
    public void When_Prediction_Score_Is_Empty_Predict_Should_Throw_InvalidOperationException()
    {
        // arrange
        // Pins current behavior: PredictedScore is computed with Score.Max(), which
        // throws for an empty sequence.
        predictionEnginePoolMock
            .Setup(p => p.Predict(It.IsAny<InMemoryImageData>()))
            .Returns(new ImagePredictionScore { PredictedLabel = "red", Score = Array.Empty<float>() });

        // act & assert
        Assert.Throws<InvalidOperationException>(() => sut.Predict(new byte[] { 1 }, "a.png"));
    }

    [Fact]
    public void When_GetModelInfo_Is_Called_Should_Map_Values_From_Model_Info_Service()
    {
        // arrange
        var labels = new[] { "blue", "green", "red" };
        modelInfoServiceMock.SetupGet(m => m.ModelFileName).Returns("image.zip");
        modelInfoServiceMock.SetupGet(m => m.ModelChecksum).Returns("abc123");
        modelInfoServiceMock.SetupGet(m => m.ModelVersion).Returns("20260820.101010");
        modelInfoServiceMock.SetupGet(m => m.Labels).Returns(labels);

        // act
        var modelInfo = sut.GetModelInfo();

        // assert
        Assert.Equal("image.zip", modelInfo.Name);
        Assert.Equal("abc123", modelInfo.Checksum);
        Assert.Equal("20260820.101010", modelInfo.Version);
        Assert.Same(labels, modelInfo.Labels);
        predictionEnginePoolMock.Verify(p => p.GetLabels(), Times.Never);
    }

    [Fact]
    public void When_Model_File_Has_No_Labels_GetModelInfo_Should_Take_Them_From_The_Loaded_Model()
    {
        // arrange
        var labels = new[] { "blue", "green", "red" };
        SetupModelFile(Array.Empty<string>());
        predictionEnginePoolMock.Setup(p => p.GetLabels()).Returns(labels);

        // act
        var modelInfo = sut.GetModelInfo();

        // assert
        Assert.Equal("image.zip", modelInfo.Name);
        Assert.Same(labels, modelInfo.Labels);
    }

    private void SetupModelFile(string[] labels)
    {
        modelInfoServiceMock.SetupGet(m => m.ModelFilePath).Returns("models/image.zip");
        modelInfoServiceMock.SetupGet(m => m.ModelFileName).Returns("image.zip");
        modelInfoServiceMock.SetupGet(m => m.ModelChecksum).Returns("abc123");
        modelInfoServiceMock.SetupGet(m => m.ModelVersion).Returns("20260820.101010");
        modelInfoServiceMock.SetupGet(m => m.Labels).Returns(labels);
    }

    private void SetupPrediction(string predictedLabel, params float[] scores)
    {
        predictionEnginePoolMock
            .Setup(p => p.Predict(It.IsAny<InMemoryImageData>()))
            .Returns(new ImagePredictionScore { PredictedLabel = predictedLabel, Score = scores });
    }
}
