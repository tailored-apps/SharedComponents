using System;
using System.IO;
using Moq;
using TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Domain.Models;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Infrastructure;
using Xunit;

namespace TailoredApps.Shared.Mediator.ML.Tests;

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
    public void When_Model_Does_Not_Name_Its_Scores_Predict_Should_Leave_Scores_And_ModelInfo_Null()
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
    public void When_Adapter_Is_Not_The_One_The_Library_Registers_Predict_Should_Return_Scores_Without_Describing_The_File()
    {
        // arrange: the model behind a foreign adapter cannot be told apart from the file, so it is not described
        SetupModelFile(new[] { "circle", "square", "triangle" });
        predictionEnginePoolMock.Setup(p => p.GetLabels()).Returns(new[] { "blue", "green", "red" });
        SetupPrediction("blue", 0.6f, 0.3f, 0.1f);

        // act
        var prediction = sut.Predict(new byte[] { 1, 2, 3 }, "testblue.png");

        // assert
        Assert.NotNull(prediction.Scores);
        Assert.Equal(0.6f, prediction.Scores["blue"]);
        Assert.Equal(0.3f, prediction.Scores["green"]);
        Assert.Equal(0.1f, prediction.Scores["red"]);
        Assert.Null(prediction.ModelInfo);
        modelInfoServiceMock.VerifyGet(m => m.ModelChecksum, Times.Never);
        modelInfoServiceMock.VerifyGet(m => m.Labels, Times.Never);
    }

    [Fact]
    public void When_Predict_Is_Called_Should_Return_Every_Score_And_The_Description_Of_The_Model_That_Made_It()
    {
        // arrange: the file's own Labels.txt says something else than the loaded model
        var loaded = new ModelBoundAdapter { Labels = new[] { "blue", "green", "red" } };
        loaded.Returns("green", 0.1f, 0.7f, 0.2f);
        SetupModelFile(new[] { "circle", "square", "triangle" });
        var service = new ImageClassificationService(loaded, modelInfoServiceMock.Object);

        // act
        var prediction = service.Predict(new byte[] { 1, 2, 3 }, "testgreen.png");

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
        Assert.Equal(new[] { "blue", "green", "red" }, prediction.ModelInfo.Labels);
    }

    [Fact]
    public void When_Model_File_Is_Replaced_But_The_Loaded_Model_Stays_Predict_Should_Keep_Describing_The_Loaded_Model()
    {
        // arrange
        var loaded = new ModelBoundAdapter { Labels = new[] { "blue", "green", "red" } };
        loaded.Returns("green", 0.1f, 0.7f, 0.2f);
        SetupModelFile(new[] { "blue", "green", "red" });
        var service = new ImageClassificationService(loaded, modelInfoServiceMock.Object);
        service.Predict(new byte[] { 1, 2, 3 }, "first.png");

        // act: another file takes the place of the model file; the pool still holds the model it loaded
        modelInfoServiceMock.SetupGet(m => m.ModelChecksum).Returns("replaced");
        modelInfoServiceMock.SetupGet(m => m.ModelVersion).Returns("20270101.000000");
        modelInfoServiceMock.SetupGet(m => m.Labels).Returns(new[] { "red", "green", "blue" });
        var prediction = service.Predict(new byte[] { 1, 2, 3 }, "second.png");

        // assert
        Assert.NotNull(prediction.ModelInfo);
        Assert.Equal("abc123", prediction.ModelInfo.Checksum);
        Assert.Equal("20260820.101010", prediction.ModelInfo.Version);
        Assert.Equal(0.1f, prediction.Scores["blue"]);
        Assert.Equal(0.2f, prediction.Scores["red"]);
    }

    [Fact]
    public void When_Pool_Loads_Another_Model_Predict_Should_Describe_The_File_Again()
    {
        // arrange
        var loaded = new ModelBoundAdapter { Labels = new[] { "blue", "green", "red" } };
        loaded.Returns("green", 0.1f, 0.7f, 0.2f);
        SetupModelFile(new[] { "blue", "green", "red" });
        var service = new ImageClassificationService(loaded, modelInfoServiceMock.Object);
        service.Predict(new byte[] { 1, 2, 3 }, "first.png");

        // act: the file changed and the pool reloaded it
        modelInfoServiceMock.SetupGet(m => m.ModelChecksum).Returns("replaced");
        modelInfoServiceMock.SetupGet(m => m.ModelVersion).Returns("20270101.000000");
        loaded.Model = new object();
        loaded.Labels = new[] { "circle", "square", "triangle" };
        loaded.Returns("square", 0.2f, 0.5f, 0.3f);
        var prediction = service.Predict(new byte[] { 1, 2, 3 }, "second.png");

        // assert
        Assert.NotNull(prediction.ModelInfo);
        Assert.Equal("replaced", prediction.ModelInfo.Checksum);
        Assert.Equal("20270101.000000", prediction.ModelInfo.Version);
        Assert.Equal(new[] { "circle", "square", "triangle" }, prediction.ModelInfo.Labels);
        Assert.Equal(0.5f, prediction.Scores["square"]);
    }

    [Fact]
    public void When_Pool_Replaces_The_Model_During_A_Prediction_Predict_Should_Not_Describe_Any_Model()
    {
        // arrange
        var loaded = new ModelBoundAdapter { Labels = new[] { "blue", "green", "red" }, Model = null };
        loaded.Returns("green", 0.1f, 0.7f, 0.2f);
        SetupModelFile(new[] { "blue", "green", "red" });
        var service = new ImageClassificationService(loaded, modelInfoServiceMock.Object);

        // act
        var prediction = service.Predict(new byte[] { 1, 2, 3 }, "testgreen.png");

        // assert: the scores carry the labels of the engine that made them; the file is not attributed
        Assert.NotNull(prediction.Scores);
        Assert.Equal(0.7f, prediction.Scores["green"]);
        Assert.Null(prediction.ModelInfo);
        modelInfoServiceMock.VerifyGet(m => m.ModelChecksum, Times.Never);
    }

    [Fact]
    public void When_Model_File_Is_Not_Configured_Predict_Should_Return_Scores_Without_Reading_The_File()
    {
        // arrange
        var loaded = new ModelBoundAdapter { Labels = new[] { "blue", "green", "red" } };
        loaded.Returns("blue", 0.6f, 0.3f, 0.1f);
        var service = new ImageClassificationService(loaded, modelInfoServiceMock.Object);

        // act
        var prediction = service.Predict(new byte[] { 1, 2, 3 }, "testblue.png");

        // assert
        Assert.NotNull(prediction.Scores);
        Assert.Equal(0.6f, prediction.Scores["blue"]);
        Assert.Null(prediction.ModelInfo);
        modelInfoServiceMock.VerifyGet(m => m.ModelChecksum, Times.Never);
        modelInfoServiceMock.VerifyGet(m => m.ModelVersion, Times.Never);
    }

    [Fact]
    public void When_Model_File_Cannot_Be_Read_Predict_Should_Still_Return_The_Prediction_And_Describe_The_Model_Once_It_Can()
    {
        // arrange
        var loaded = new ModelBoundAdapter { Labels = new[] { "blue", "green", "red" } };
        loaded.Returns("green", 0.1f, 0.7f, 0.2f);
        SetupModelFile(new[] { "blue", "green", "red" });
        modelInfoServiceMock.SetupGet(m => m.ModelChecksum).Throws(new FileNotFoundException("no model"));
        var service = new ImageClassificationService(loaded, modelInfoServiceMock.Object);

        // act
        var withoutFile = service.Predict(new byte[] { 1, 2, 3 }, "first.png");
        modelInfoServiceMock.SetupGet(m => m.ModelChecksum).Returns("abc123");
        var withFile = service.Predict(new byte[] { 1, 2, 3 }, "second.png");

        // assert
        Assert.Equal("green", withoutFile.PredictedLabel);
        Assert.Equal(0.7f, withoutFile.PredictedScore);
        Assert.NotNull(withoutFile.Scores);
        Assert.Null(withoutFile.ModelInfo);
        Assert.NotNull(withFile.ModelInfo);
        Assert.Equal("abc123", withFile.ModelInfo.Checksum);
    }

    [Fact]
    public void When_Labels_Do_Not_Match_The_Scores_Predict_Should_Leave_Scores_Null()
    {
        // arrange
        var loaded = new ModelBoundAdapter { Labels = new[] { "blue", "green" } };
        loaded.Returns("red", 0.1f, 0.2f, 0.7f);
        SetupModelFile(new[] { "blue", "green" });
        var service = new ImageClassificationService(loaded, modelInfoServiceMock.Object);

        // act
        var prediction = service.Predict(new byte[] { 1, 2, 3 }, "testred.png");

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
        var loaded = new ModelBoundAdapter { Labels = new[] { "blue", "blue", "red" } };
        loaded.Returns("red", 0.1f, 0.2f, 0.7f);
        var service = new ImageClassificationService(loaded, modelInfoServiceMock.Object);

        // act
        var prediction = service.Predict(new byte[] { 1, 2, 3 }, "testred.png");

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

    /// <summary>
    /// Stands in for the adapter the library registers: it reports which model made a prediction.
    /// </summary>
    private sealed class ModelBoundAdapter :
        IPredictionEnginePoolAdapter<InMemoryImageData, ImagePredictionScore>,
        IModelBoundPredictionEngine<InMemoryImageData, ImagePredictionScore>
    {
        private ImagePredictionScore prediction;

        /// <summary>The model the pool holds; null plays a pool that replaced it during the prediction.</summary>
        public object Model { get; set; } = new object();

        public string[] Labels { get; set; } = Array.Empty<string>();

        public void Returns(string predictedLabel, params float[] scores)
        {
            prediction = new ImagePredictionScore { PredictedLabel = predictedLabel, Score = scores };
        }

        public string[] GetLabels() => Labels;

        public ImagePredictionScore Predict(InMemoryImageData example) => prediction;

        public ModelBoundPrediction<ImagePredictionScore> PredictWithModel(InMemoryImageData example)
        {
            return new ModelBoundPrediction<ImagePredictionScore>(prediction, Labels, Model);
        }
    }
}
