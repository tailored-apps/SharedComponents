# TailoredApps.Shared.Mediator.ML

[![NuGet](https://img.shields.io/nuget/v/TailoredApps.Shared.Mediator.ML)](https://www.nuget.org/packages/TailoredApps.Shared.Mediator.ML/)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](https://github.com/tailored-apps/SharedComponents/blob/master/LICENSE)

---

## Opis

Biblioteka integruje klasyfikację obrazów przez **ML.NET** z pipeline'em mediatora. Dostarcza gotowe komendy (`ClassifyImage`, `TrainImageClassificationModel`) i ich handlery, dzięki czemu klasyfikacja obrazów staje się pełnoprawnym elementem architektury CQRS.

Pod spodem działa `ImageClassificationService` oparty na ML.NET z poolem silników predykcji (`PredictionEnginePool`) dla wydajnej współbieżnej inferencji. Biblioteka obsługuje też trening modelu z poziomu aplikacji — możesz wytrenować nowy model podając zestaw oznaczonych obrazów.

---

## Instalacja

```bash
dotnet add package TailoredApps.Shared.Mediator.ML
```

---

## Rejestracja w DI

```csharp
// Program.cs
using Microsoft.Extensions.ML;
using TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;
using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Domain.Models;

// Mediator: handlery obu komend są w assembly biblioteki, więc trzeba je także przeskanować
builder.Services.AddMediator(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(Program).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(AddPredictionEngineExtension).Assembly);
});

// Serwisy biblioteki + PredictionEnginePool z ML.NET z modelem
builder.Services.AddPredictionEngine(config =>
{
    config.RegisterMachineLearningModel<InMemoryImageData, ImagePredictionScore>(pool =>
    {
        pool.FromModelFile(builder.Configuration[ImageClassificationOptions.ModelFilePathConfig]!);
    });
});
```

`AddPredictionEngine` rejestruje `IImageClassificationService`, `IModelInfoService` i `IModelHelper` (scoped) oraz wiąże `ImageClassificationOptions`. Nie rejestruje handlerów mediatora — do tego służy skanowanie assembly biblioteki. `RegisterMachineLearningModel` dodaje `PredictionEnginePool` z ML.NET; o tym, skąd ładowany jest model, decyduje builder poola (powyżej `FromModelFile`). `FromModelFile(path, watchForChanges = true)` to loader tej biblioteki: opisuje model (nazwa pliku, checksum, wersja) na podstawie tych samych bajtów, z których go ładuje, i to ten opis predykcja zwraca potem w `ModelInfo`. Model rejestruj bez nazwy: predykcje korzystają z domyślnego modelu poola.

Typy znajdują się w przestrzeni nazw `TailoredApps.Shared.Mediator.ImageClassification`, a nie pod nazwą pakietu.

### Konfiguracja `appsettings.json`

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

| Klucz | Znaczenie | Domyślnie |
|-------|-----------|-----------|
| `ModelFilePath` | Plik modelu opisywany przez `IImageClassificationService.GetModelInfo()` (nazwa, checksum, wersja, etykiety); powyższa rejestracja ładuje z niego także model | brak |
| `TrainingRoot` | Katalog, wewnątrz którego muszą leżeć zestawy treningowe; wymagany do treningu | brak |
| `ModelsRoot` | Katalog, wewnątrz którego zapisywane są wytrenowane modele; wymagany do treningu | brak |
| `MaxImageBytes` | Największy obraz przyjmowany przez `ClassifyImage`, w bajtach; `0` wyłącza limit | `10485760` (10 MB) |

Sekcja jest wymagana: bez niej opcje zgłaszają `InvalidOperationException` przy pierwszym użyciu.

---

## Przykład użycia

### Klasyfikacja obrazu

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

        var prediction = result.ImagePrediction!;   // handler zawsze ją ustawia

        return Ok(new
        {
            prediction.FileName,
            prediction.PredictedLabel,
            prediction.PredictedScore,
            Confidence = $"{prediction.PredictedScore:P2}",
            prediction.Scores,                       // etykieta -> wynik, dla każdej etykiety modelu
            Model = prediction.ModelInfo?.Name,
            ModelVersion = prediction.ModelInfo?.Version
        });
    }
}
```

Oprócz zwycięskiej etykiety predykcja zawiera wynik każdej etykiety (`Scores`) i opis modelu, który ją wydał (`ModelInfo`: nazwa, checksum, wersja, etykiety) - tyle, ile trzeba, żeby zapisać przy pliku, który model go ocenił i jak.

- **Jedno i drugie należy do modelu, który wykonał predykcję.** Etykiety to te, którymi załadowany model nazywa swoje wyniki. Opis (nazwa pliku, checksum, wersja) zapisuje `FromModelFile` w chwili ładowania modelu, przez ten sam otwarty plik, więc nie może dotyczyć innego pliku. Późniejsza podmiana pliku nie zmienia tego, co zwracają predykcje już załadowanego modelu; z `watchForChanges` pula ładuje nowy plik, a jego predykcje mają nowy opis. Predykcja nigdy nie łączy wyników jednego modelu z opisem drugiego, także gdy plik jest podmieniany pod obciążeniem. Plik, którego nie da się jeszcze odczytać (nadal zapisywany albo trzymany przez piszącego), jest próbowany ponownie przez około minutę od ostatniej zmiany; dopóki się nie załaduje, w użyciu zostaje załadowany model. Obserwowanie zaczyna się przed pierwszym ładowaniem, więc plik podmieniony w trakcie startu aplikacji też zostanie załadowany, a po zwolnieniu dostawcy usług plik jest zamknięty.
- **`Scores` ma wartość `null`**, gdy model nie nazywa swoich wyników albo nazwy nie odpowiadają im jeden do jednego.
- **`ModelInfo` ma wartość `null`**, gdy model załadowano w inny sposób (`FromFile` z ML.NET, URI), gdy pula podmieniła model w trakcie predykcji oraz przy własnej implementacji `IPredictionEnginePoolAdapter`. W każdym z tych przypadków nie da się wykazać, że dany plik jest modelem, który wykonał predykcję, a opis odczytany ze skonfigurowanej ścieżki mógłby dotyczyć innego pliku.
- **`GetModelInfo()`** opisuje plik w jego obecnym stanie. Etykiety bierze z wpisu `Labels.txt`, który zapisuje trening; plik zapisany bez niego (nietrenowany tą biblioteką) dostaje etykiety załadowanego modelu.
- **Checksum** pliku modelu jest liczony raz i ponownie dopiero wtedy, gdy zmieni się rozmiar albo czas zapisu pliku, więc opis modelu nie spowalnia predykcji.

### Trening modelu

```csharp
var trainingResult = await _mediator.Send(new TrainImageClassificationModel
{
    Source = "pets",                    // katalog wewnątrz ImageClassification:TrainingRoot, jeden podfolder per klasa
    ModelDestFolderPath = "pets.zip"    // plik modelu wewnątrz ImageClassification:ModelsRoot
});

Console.WriteLine($"Model {trainingResult.ModelPath}, wersja {trainingResult.ModelVersion}");
Console.WriteLine($"Etykiety: {string.Join(", ", trainingResult.Labels)}");
Console.WriteLine(trainingResult.ModelInfo);   // metryki ewaluacji jako tekst
```

Trening czyta pliki z rozszerzeniem `.jpg` lub `.png` z katalogu źródłowego i jego podfolderów; nazwa folderu, w którym leży plik, staje się jego etykietą.

---

## API Reference

| Typ | Rodzaj | Opis |
|-----|--------|------|
| `ClassifyImage` | Command | Dane obrazu do klasyfikacji: `FileByteArray`, `FileName` |
| `ClassifyImageResponse` | Klasa | Wynik: `ImagePrediction` |
| `TrainImageClassificationModel` | Command | Parametry treningu: `Source`, `ModelDestFolderPath` |
| `TrainImageClassificationModelResponse` | Klasa | Wynik treningu: `ModelPath`, `ModelVersion`, `ModelInfo` (metryki ewaluacji jako tekst), `Labels` |
| `IImageClassificationService` | Interfejs | `Predict(byte[], fileName)`, `Train(images, folder, dest)`, `GetModelInfo()` |
| `IPredictionEnginePoolAdapter<TData, TPred>` | Interfejs | Abstrakcja nad ML.NET `PredictionEnginePool` |
| `ModelInfo` | Klasa | Metadane modelu: nazwa, checksum, wersja, etykiety |
| `ImagePrediction` | Klasa | Wynik predykcji: `PredictedLabel`, `PredictedScore`, `FileName`, `Scores` (etykieta -> wynik dla każdej etykiety; `null`, gdy model nie nazywa swoich wyników) i `ModelInfo` (model, który wykonał predykcję; `null`, gdy nie da się go opisać) |
| `InMemoryImageData` | Klasa | Dane wejściowe do modelu: obraz jako `byte[]` |
| `ImagePredictionScore` | Klasa | Surowy wynik modelu: `Score` (per klasa), `PredictedLabel` |
| `ImageClassificationOptions` | Klasa | Opcje wiązane z sekcji `ImageClassification`: `ModelFilePath`, `TrainingRoot`, `ModelsRoot`, `MaxImageBytes` |
| `AddPredictionEngineExtension.FromModelFile<TData, TPrediction>` | Metoda rozsz. | Ładuje domyślny model puli z pliku (opcjonalnie go obserwując) i zapisuje jego opis z tych samych bajtów; wymagane dla `ImagePrediction.ModelInfo` |
| `AddPredictionEngineExtension.AddPredictionEngine` | Metoda ext. | Rejestruje w DI `IImageClassificationService`, `IModelInfoService`, `IModelHelper` i opcje (bez handlerów mediatora) |
| `PredictionEngineServiceConfiguration.RegisterMachineLearningModel<D, R>` | Metoda | Dodaje `PredictionEnginePool<D, R>` z ML.NET i jego adapter; wywoływana wewnątrz `AddPredictionEngine` |

---

## 🔒 Bezpieczeństwo

- **Ścieżki treningu są ograniczone do katalogów z konfiguracji.** `TrainImageClassificationModel.Source` musi wskazywać katalog wewnątrz `ImageClassification:TrainingRoot`, a `ModelDestFolderPath` — plik wewnątrz `ImageClassification:ModelsRoot` (ścieżki względne są rozwiązywane względem tych katalogów). Ścieżka poza korzeniem kończy się `ArgumentException`, a brak konfiguracji korzeni — `InvalidOperationException`. Bez tego żądanie mogło rekurencyjnie czytać dowolny folder hosta i nadpisać dowolny plik.
- **Walidacja obrazu przed dekoderem.** `ClassifyImage` odrzuca (`ArgumentException`) puste dane, pliki większe niż `ImageClassification:MaxImageBytes` (domyślnie 10 MB) i dane bez sygnatury JPEG/PNG.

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
## TailoredApps.Shared.Mediator.ML — Instrukcja dla agenta AI

Używasz TailoredApps.Shared.Mediator.ML do klasyfikacji obrazów przez ML.NET i mediator.

### Rejestracja
```csharp
// using Microsoft.Extensions.ML;
// using TailoredApps.Shared.Mediator.ImageClassification.Infrastructure;
// using TailoredApps.Shared.Mediator.ImageClassification.Interfaces.Domain.Models;
builder.Services.AddMediator(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(Program).Assembly);
    cfg.RegisterServicesFromAssembly(typeof(AddPredictionEngineExtension).Assembly); // handlery biblioteki
});
builder.Services.AddPredictionEngine(config =>
    config.RegisterMachineLearningModel<InMemoryImageData, ImagePredictionScore>(pool =>
        pool.FromModelFile(builder.Configuration[ImageClassificationOptions.ModelFilePathConfig]!)));
```

### Co jest konfigurowane
- IImageClassificationService, IModelInfoService, IModelHelper (scoped) oraz ImageClassificationOptions
- PredictionEnginePool<InMemoryImageData, ImagePredictionScore> z ML.NET z modelem (domyślnym, bez nazwy)
- Handlery ClassifyImage i TrainImageClassificationModel — wyłącznie przez skan assembly biblioteki w mediatorze

### Konfiguracja (sekcja "ImageClassification")
- ModelFilePath — plik modelu (używany do metadanych modelu i przez powyższą rejestrację)
- TrainingRoot, ModelsRoot — katalogi, z których czytane są zestawy treningowe / do których zapisywane są modele; wymagane do treningu
- MaxImageBytes — limit rozmiaru obrazu dla ClassifyImage, domyślnie 10485760 (10 MB), 0 = bez limitu

### Klasyfikacja obrazu
```csharp
var result = await _mediator.Send(new ClassifyImage
{
    FileByteArray = imageBytes,
    FileName = "photo.jpg"
});
// result.ImagePrediction.PredictedLabel  — przewidywana klasa
// result.ImagePrediction.PredictedScore  — pewność (0-1)
// result.ImagePrediction.Scores          — etykieta -> wynik dla każdej etykiety; null, gdy model nie nazywa swoich wyników
// result.ImagePrediction.ModelInfo       — Name, Checksum, Version, Labels modelu, który wykonał predykcję; null, gdy nie da się go opisać
```

### Trening modelu
```csharp
var result = await _mediator.Send(new TrainImageClassificationModel
{
    Source = "pets",                   // wewnątrz TrainingRoot; podfoldery = nazwy klas
    ModelDestFolderPath = "pets.zip"   // plik modelu wewnątrz ModelsRoot
});
// result.ModelPath, result.ModelVersion, result.Labels, result.ModelInfo (metryki jako tekst)
```

### Zasady
- Przestrzeń nazw to TailoredApps.Shared.Mediator.ImageClassification, a nie nazwa pakietu
- AddMediator musi przeskanować assembly biblioteki — AddPredictionEngine nie rejestruje handlerów
- Model musi być plikiem ZIP (ML.NET format)
- Sekcja konfiguracji `ImageClassification` jest wymagana — jej brak powoduje `InvalidOperationException` przy pierwszym użyciu opcji
- Wersja i etykiety modelu są zapisywane w archiwum jako osobne wpisy `Version.txt` i `Labels.txt`
- Scores i ModelInfo predykcji opisują model, który ją wykonał, a nie obecną zawartość pliku modelu
- Ładuj model przez pool.FromModelFile(path): z FromFile z ML.NET predykcja nie ma ModelInfo
- GetModelInfo() opisuje plik; bez `Labels.txt` (model nietrenowany tą biblioteką) etykiety pochodzą z załadowanego modelu
- Przed użyciem sprawdź, czy ImagePrediction.Scores i ImagePrediction.ModelInfo nie mają wartości null
- Folder treningowy: każdy podfolder = jedna klasa, nazwa folderu = etykieta
- PredictionEnginePool jest thread-safe — bezpieczne współbieżne użycie
- PredictedScore ∈ [0,1] — im bliżej 1, tym wyższe zaufanie modelu
- Skonfiguruj ImageClassification:TrainingRoot i ImageClassification:ModelsRoot — trening odrzuca ścieżki poza tymi katalogami
- ClassifyImage przyjmuje wyłącznie JPEG/PNG do MaxImageBytes (domyślnie 10 MB); większe lub obce pliki dają ArgumentException
- Komendę treningu wystawiaj tylko dla administratorów — uruchamia długi proces TensorFlow na wskazanych danych
````
