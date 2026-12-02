# TailoredApps.Shared.Mediator.ML

[![NuGet](https://img.shields.io/nuget/v/TailoredApps.Shared.Mediator.ML)](https://www.nuget.org/packages/TailoredApps.Shared.Mediator.ML/)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](https://github.com/tailored-apps/SharedComponents/blob/master/LICENSE)

---

## Description

This library integrates **ML.NET** image classification with the mediator pipeline. It provides ready-made commands (`ClassifyImage`, `TrainImageClassificationModel`) and their handlers, making image classification a first-class citizen in CQRS architecture.

Under the hood, `ImageClassificationService` uses ML.NET with a `PredictionEnginePool` for efficient concurrent inference. The library also supports in-app model training — you can train a new model by providing a labeled image dataset.

---

## Installation

```bash
dotnet add package TailoredApps.Shared.Mediator.ML
```

---

## DI registration

```csharp
// Program.cs
using Microsoft.Extensions.ML;
using TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Domain.Models;

// Mediator: the handlers of both commands live in the library assembly, so scan it as well
builder.Services.AddMediator(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(Program).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(AddPredictionEngineExtension).Assembly);
});

// Library services + the ML.NET PredictionEnginePool with the model
builder.Services.AddPredictionEngine(config =>
{
    config.RegisterMachineLearningModel<InMemoryImageData, ImagePredictionScore>(pool =>
    {
        pool.FromModelFile(builder.Configuration[ImageClassificationOptions.ModelFilePathConfig]!);
    });
});
```

`AddPredictionEngine` registers `IImageClassificationService`, `IModelInfoService` and `IModelHelper` (scoped) and binds `ImageClassificationOptions`. It does not register the mediator handlers - that is what scanning the library assembly is for. `RegisterMachineLearningModel` adds the ML.NET `PredictionEnginePool`; where the model is loaded from is decided by the pool builder (`FromModelFile` above). `FromModelFile(path, watchForChanges = true)` is the loader of this library: it describes the model (file name, checksum, version) from the same bytes it loads it from, which is what a prediction later reports in `ModelInfo`. Register the model without a name: predictions use the default model of the pool.

The types live in the namespace `TailoredApps.Shared.Mediator.ImageClassification`, not under the package name.

### `appsettings.json` configuration

```json
{
  "ImageClassification": {
    "ModelFilePath": "/var/app/models/current.zip",
    "TrainingRoot": "/var/app/training-sets",
    "ModelsRoot": "/var/app/models",
    "MaxImageBytes": 10485760
  }
}
```

| Key | Meaning | Default |
|-----|---------|---------|
| `ModelFilePath` | Model file described by `IImageClassificationService.GetModelInfo()` (name, checksum, version, labels); the registration above also loads the model from it | none |
| `TrainingRoot` | Directory that training sets must be inside; required for training | none |
| `ModelsRoot` | Directory that trained models are written inside; required for training | none |
| `MaxImageBytes` | Largest image accepted by `ClassifyImage`, in bytes; `0` turns the limit off | `10485760` (10 MB) |

The section is required: without it the options throw `InvalidOperationException` when they are first used.

---

## Usage example

### Image classification

```csharp
public class ImageAnalysisController : ControllerBase
{
    private readonly IMediator _mediator;

    public ImageAnalysisController(IMediator mediator) => _mediator = mediator;

    [HttpPost("classify")]
    public async Task<IActionResult> ClassifyImage(IFormFile imageFile)
    {
        using var ms = new MemoryStream();
        await imageFile.CopyToAsync(ms);

        var result = await _mediator.Send(new ClassifyImage
        {
            FileByteArray = ms.ToArray(),
            FileName = imageFile.FileName
        });

        var prediction = result.ImagePrediction!;   // the handler always sets it

        return Ok(new
        {
            prediction.FileName,
            prediction.PredictedLabel,
            prediction.PredictedScore,
            Confidence = $"{prediction.PredictedScore:P2}",
            prediction.Scores,                       // label -> score, for every label of the model
            Model = prediction.ModelInfo?.Name,
            ModelVersion = prediction.ModelInfo?.Version
        });
    }
}
```

Besides the winning label, the prediction carries the score of every label (`Scores`) and the description of the model that produced it (`ModelInfo`: name, checksum, version, labels) - enough to store with a file which model judged it and how.

- **Both belong to the model that made the prediction.** The labels are the ones the loaded model names its scores with. The description (file name, checksum, version) is recorded by `FromModelFile` when it loads the model, through the same open file, so it cannot be that of another file. Replacing the file later does not change what the predictions of an already loaded model report; with `watchForChanges` the pool loads the new file, and its predictions carry the new description. A prediction never combines the scores of one model with the description of the other, also while the file is being replaced under load. A file that cannot be read yet (still being written, or held by its writer) is tried again for about a minute after the last change; until it loads, the loaded model stays in use. Watching starts before the first load, so a file replaced while the application starts is picked up as well, and disposing the service provider leaves the file closed.
- **`Scores` is `null`** when the model does not name its scores or the names do not match them one to one.
- **`ModelInfo` is `null`** when the model was loaded in another way (the `FromFile` of ML.NET, a URI), when the pool replaced the model while the prediction ran, and with your own `IPredictionEnginePoolAdapter`. In each of these cases no file can be proven to be the model that predicted, and a description read from the configured path could belong to another file.
- **`GetModelInfo()`** describes the file as it is now. Its labels come from the `Labels.txt` entry that training writes; a file saved without it (one not trained with this library) gets the labels of the loaded model.
- **The checksum** of the model file is computed once and again only when the file's size or write time changes, so describing the model does not slow predictions down.

### Model training

```csharp
var trainingResult = await _mediator.Send(new TrainImageClassificationModel
{
    Source = "pets",                    // directory inside ImageClassification:TrainingRoot, one subfolder per class
    ModelDestFolderPath = "pets.zip"    // model file inside ImageClassification:ModelsRoot
});

Console.WriteLine($"Model {trainingResult.ModelPath}, version {trainingResult.ModelVersion}");
Console.WriteLine($"Labels: {string.Join(", ", trainingResult.Labels)}");
Console.WriteLine(trainingResult.ModelInfo);   // evaluation metrics as text
```

Training reads the files with the extension `.jpg` or `.png` from the source directory and its subfolders; the name of the folder a file is in becomes its label.

---

## API Reference

| Type | Kind | Description |
|-----|--------|------|
| `ClassifyImage` | Command | Image data to classify: `FileByteArray`, `FileName` |
| `ClassifyImageResponse` | Class | Result: `ImagePrediction` |
| `TrainImageClassificationModel` | Command | Training parameters: `Source`, `ModelDestFolderPath` |
| `TrainImageClassificationModelResponse` | Class | Training result: `ModelPath`, `ModelVersion`, `ModelInfo` (evaluation metrics as text), `Labels` |
| `IImageClassificationService` | Interface | `Predict(byte[], fileName)`, `Train(images, folder, dest)`, `GetModelInfo()` |
| `IPredictionEnginePoolAdapter<TData, TPred>` | Interface | Abstraction over the ML.NET `PredictionEnginePool` |
| `ModelInfo` | Class | Model metadata: name, checksum, version, labels |
| `ImagePrediction` | Class | Prediction result: `PredictedLabel`, `PredictedScore`, `FileName`, `Scores` (label -> score for every label; `null` when the model does not name its scores) and `ModelInfo` (the model that made the prediction; `null` when it cannot be described) |
| `InMemoryImageData` | Class | Model input data: the image as `byte[]` |
| `ImagePredictionScore` | Class | Raw model output: `Score` (per class), `PredictedLabel` |
| `ImageClassificationOptions` | Class | Options bound from the `ImageClassification` section: `ModelFilePath`, `TrainingRoot`, `ModelsRoot`, `MaxImageBytes` |
| `AddPredictionEngineExtension.FromModelFile<TData, TPrediction>` | Ext. method | Loads the default model of the pool from a file (optionally watching it) and records its description from the same bytes; required for `ImagePrediction.ModelInfo` |
| `AddPredictionEngineExtension.AddPredictionEngine` | Ext. method | Registers `IImageClassificationService`, `IModelInfoService`, `IModelHelper` and the options in DI (not the mediator handlers) |
| `PredictionEngineServiceConfiguration.RegisterMachineLearningModel<D, R>` | Method | Adds the ML.NET `PredictionEnginePool<D, R>` and its adapter; called inside `AddPredictionEngine` |

---

## 🔒 Security

- **Training paths are confined to configured directories.** `TrainImageClassificationModel.Source` must resolve inside `ImageClassification:TrainingRoot` and `ModelDestFolderPath` inside `ImageClassification:ModelsRoot` (relative paths are resolved against those roots). A path outside its root throws `ArgumentException`; missing root configuration throws `InvalidOperationException`. Without this a request could recursively read any folder on the host and overwrite any file.
- **Images are validated before the decoder runs.** `ClassifyImage` rejects (`ArgumentException`) empty content, files larger than `ImageClassification:MaxImageBytes` (default 10 MB) and content without a JPEG/PNG signature.

```json
{
  "ImageClassification": {
    "ModelFilePath": "/var/app/models/current.zip",
    "TrainingRoot": "/var/app/training-sets",
    "ModelsRoot": "/var/app/models",
    "MaxImageBytes": 10485760
  }
}
```

---

## 🤖 AI Agent Prompt

````markdown
## TailoredApps.Shared.Mediator.ML - instructions for an AI agent

You are using TailoredApps.Shared.Mediator.ML to classify images through ML.NET and the mediator.

### Registration
```csharp
// using Microsoft.Extensions.ML;
// using TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;
// using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Domain.Models;
builder.Services.AddMediator(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(Program).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(AddPredictionEngineExtension).Assembly); // handlers of the library
});
builder.Services.AddPredictionEngine(config =>
    config.RegisterMachineLearningModel<InMemoryImageData, ImagePredictionScore>(pool =>
        pool.FromModelFile(builder.Configuration[ImageClassificationOptions.ModelFilePathConfig]!)));
```

### What gets configured
- IImageClassificationService, IModelInfoService, IModelHelper (scoped) and ImageClassificationOptions
- The ML.NET PredictionEnginePool<InMemoryImageData, ImagePredictionScore> with the model (default, unnamed)
- The handlers of ClassifyImage and TrainImageClassificationModel - only through the mediator scan of the library assembly

### Configuration (section "ImageClassification")
- ModelFilePath - the model file (used for the model metadata and by the registration above)
- TrainingRoot, ModelsRoot - directories training sets are read from / models are written to; required for training
- MaxImageBytes - image size limit for ClassifyImage, default 10485760 (10 MB), 0 = no limit

### Image classification
```csharp
var result = await _mediator.Send(new ClassifyImage
{
    FileByteArray = imageBytes,
    FileName = "photo.jpg"
});
// result.ImagePrediction.PredictedLabel  — the predicted class
// result.ImagePrediction.PredictedScore  — confidence (0-1)
// result.ImagePrediction.Scores          — label -> score for every label; null when the model does not name its scores
// result.ImagePrediction.ModelInfo       — Name, Checksum, Version, Labels of the model that predicted; null when it cannot be described
```

### Model training
```csharp
var result = await _mediator.Send(new TrainImageClassificationModel
{
    Source = "pets",                   // inside TrainingRoot; subfolders = class names
    ModelDestFolderPath = "pets.zip"   // model file inside ModelsRoot
});
// result.ModelPath, result.ModelVersion, result.Labels, result.ModelInfo (metrics as text)
```

### Rules
- The namespace is TailoredApps.Shared.Mediator.ImageClassification, not the package name
- AddMediator must scan the library assembly - AddPredictionEngine does not register the handlers
- The model must be a ZIP file (ML.NET format)
- The `ImageClassification` configuration section is required — a missing section throws `InvalidOperationException` when the options are first used
- The model version and labels are stored in the archive as separate `Version.txt` and `Labels.txt` entries
- Scores and ModelInfo of a prediction describe the model that made it, not the current content of the model file
- Load the model with pool.FromModelFile(path): with the FromFile of ML.NET a prediction has no ModelInfo
- GetModelInfo() describes the file; without `Labels.txt` (a model not trained with this library) its labels come from the loaded model
- Check ImagePrediction.Scores and ImagePrediction.ModelInfo for null before using them
- Training folder: each subfolder = one class, folder name = label
- PredictionEnginePool is thread-safe — safe for concurrent use
- PredictedScore ∈ [0,1] — the closer to 1, the higher the model's confidence
- Configure ImageClassification:TrainingRoot and ImageClassification:ModelsRoot - training rejects paths outside those directories
- ClassifyImage accepts only JPEG/PNG up to MaxImageBytes (default 10 MB); larger or foreign files throw ArgumentException
- Expose the training command to administrators only - it starts a long TensorFlow job on the given data
````
