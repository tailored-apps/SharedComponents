# TailoredApps.Shared.WebApi.OpenApi

[![NuGet](https://img.shields.io/nuget/v/TailoredApps.Shared.WebApi.OpenApi)](https://www.nuget.org/packages/TailoredApps.Shared.WebApi.OpenApi/)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](https://github.com/tailored-apps/SharedComponents/blob/master/LICENSE)

---

## Opis

Jeden kontrakt dla API, jego dokumentacji i klientów. Build zapisuje dokument OpenAPI aplikacji do pliku, razem z regułami
walidatorów **FluentValidation** w schematach. Ten sam plik pokazują **Scalar** i **Swagger UI** i ten sam plik czyta generator
klienta, więc frontend dostaje typy i walidację formularzy z backendu.

```mermaid
flowchart LR
    code["endpointy i komunikaty"] --> build["dotnet build"]
    rules["walidatory FluentValidation"] --> build
    build --> file[("openapi/openapi.json")]
    file --> app["działająca aplikacja (Development)"]
    app --> scalar[Scalar]
    app --> swagger[Swagger UI]
    file --> gen["generator klienta"]
    gen --> front["typy i walidacja formularzy"]
    file --> ci["CI: czy dokument jest aktualny"]
```

- **Zapisywany przez build, nie w trakcie działania.** `openapi/openapi.json` to jedyne źródło. Działająca aplikacja serwuje
  ten plik i niczego nie generuje.
- **Nie zostanie opublikowany przez pomyłkę.** Plik leży poza `wwwroot` i jest wyłączony z wyniku publikacji. (Web SDK publikuje
  każdy plik `*.json` z projektu, więc sam katalog by nie wystarczył.)
- **Domyślnie tylko w środowisku Development.** Dokument, Scalar i Swagger UI można przełączać osobno w konfiguracji.
- **Gotowy dla generatorów klientów:** OpenAPI 3.1 na każdym frameworku, unikalny `operationId` dla każdej operacji, liczby
  opisane jako liczby i brak w żądaniu właściwości oznaczonych jako ustawiane przez serwer.

Przykład w jednym projekcie, który pokazuje to wszystko: [Przykład OpenAPI](../../Demo/OpenApi.md).

---

## Instalacja

```bash
dotnet add package TailoredApps.Shared.WebApi.OpenApi
```

---

## Rejestracja w DI

```csharp
// Program.cs
using TailoredApps.Shared.WebApi.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.AddTailoredOpenApi();
builder.Services.AddOpenApi();   // dodaje komentarze XML, patrz niżej

var app = builder.Build();

app.MapTailoredOpenApi();        // /scalar, /swagger, /openapi/v1.json
app.Run();
```

Wystarczy raz zbudować projekt: obok pliku projektu pojawi się `openapi/openapi.json`. Dodaj go do repozytorium, żeby zmiana
kontraktu była widoczna w pull requeście.

Samo `AddTailoredOpenApi` działa bez drugiego wywołania. Drugie pochodzi od Microsoftu: jego generator kodu czyta komentarze XML
tylko dla wywołania w kodzie aplikacji. Wymaga też `<GenerateDocumentationFile>true</GenerateDocumentationFile>` w projekcie.

---

## Konfiguracja

Wszystko jest opcjonalne; poniżej wartości domyślne (`Title` to domyślnie nazwa aplikacji):

```json
{
  "WebApiOpenApi": {
    "Enabled": null,
    "DocumentPath": "/openapi/v1.json",
    "DocumentFile": "openapi/openapi.json",
    "Scalar": { "Enabled": null, "Path": "/scalar" },
    "Swagger": { "Enabled": null, "Path": "/swagger" },
    "Document": {
      "Title": "Shop API",
      "Version": "1.0.0",
      "Description": null,
      "ValidationRules": true,
      "StrictNumbers": true,
      "OperationIds": true,
      "OmitServerValues": true,
      "BearerAuthentication": true
    }
  }
}
```

| Ustawienie | Znaczenie |
|------------|-----------|
| `Enabled` | `null`: tylko Development. `true`: wszędzie. `false`: nigdzie, niezależnie od ustawień stron |
| `Scalar:Enabled`, `Swagger:Enabled` | `null`: tak samo jak `Enabled`. `true` lub `false` nadpisuje je dla tej strony |
| `DocumentPath`, `Scalar:Path`, `Swagger:Path` | Adresy |
| `DocumentFile` | Serwowany plik; względem katalogu aplikacji (content root), a potem względem jej bibliotek |
| `Document` | Co zapisuje build. Zmianę widać po następnym buildzie |

Te same opcje można ustawić w kodzie i mają one pierwszeństwo: `builder.AddTailoredOpenApi(options => options.Swagger.Enabled = false)`.

### Właściwości builda

Ustawiane w pliku projektu:

| Właściwość | Domyślnie | Znaczenie |
|------------|-----------|-----------|
| `OpenApiPublishDocuments` | `false` | `true` dodaje dokument do wyniku publikacji |
| `OpenApiGenerateDocumentsOnBuild` | `true` dla Debug, `false` dla pozostałych | Czy build zapisuje dokument |
| `OpenApiGenerationEnvironment` | `Development` | Środowisko, w którym aplikacja jest uruchamiana, żeby go zapisać |
| `OpenApiDocumentsDirectory` | `openapi` | Gdzie jest zapisywany. Katalog wewnątrz `wwwroot` jest odrzucany (`TAOA001`) |

---

## Przykład użycia

### Reguły walidacji dla frontendu

Wystarczy walidator zarejestrowany w kontenerze:

```csharp
public class CreateOrderValidator : AbstractValidator<CreateOrder>
{
    public CreateOrderValidator()
    {
        RuleFor(order => order.CustomerEmail).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(order => order.ProductIds).NotEmpty();
    }
}
```

```json
"CreateOrder": {
  "required": ["customerEmail", "productIds"],
  "type": "object",
  "properties": {
    "customerEmail": { "maxLength": 254, "minLength": 1, "type": "string", "format": "email" },
    "productIds": { "minItems": 1, "type": "array", "items": { "type": "integer", "format": "int32" } }
  }
}
```

Generatory takie jak Orval czy Hey API tworzą z pliku typowane wywołania i schematy walidacji:

```bash
npx orval --input ../Shop.Api/openapi/openapi.json --output ./src/api
```

| FluentValidation | W dokumencie |
|------------------|--------------|
| `NotEmpty`, `NotNull` | `required`, `minLength` lub `minItems` |
| `MaximumLength`, `Length`, `Matches`, `EmailAddress` | `maxLength`, `minLength`, `pattern`, `format` |
| `GreaterThan`, `InclusiveBetween`, ... | `minimum`, `maximum`, `exclusiveMinimum`, ... |
| `Must`, reguły z `When` lub `Unless`, sprawdzenia w bazie | nic: serwer nadal je sprawdza i odpowiada 400 |

Liczba z regułą `GreaterThan(0)` nie jest `required`, bo sama reguła tego nie mówi; jeśli jest wymagana, dodaj `NotEmpty()`.

### Warunki i błędy w formularzu Angulara

Reguły z warunkiem nie ma w dokumencie, a pole nie jest w nim `required`, bo nie zawsze jest wymagane. Formularz przepuszcza takie
żądanie, serwer odpowiada 400, a formularz musi pokazać błąd przy właściwym polu.

```csharp
RuleFor(order => order.PickedUpBy).MaximumLength(60);                              // in the document
RuleFor(order => order.PickedUpBy).NotEmpty().Unless(order => order.Delivery);     // on the server only
```

Warunek na końcu łańcucha dotyczy całego łańcucha, więc reguła, która obowiązuje zawsze, potrzebuje osobnego łańcucha, jak wyżej,
albo `ApplyConditionTo.CurrentValidator` w warunku. Inaczej ona też zniknie z dokumentu.

Żeby błąd trafił do pola, oba muszą mieć tę samą nazwę. FluentValidation zgłasza `Meals[1].Portions`, a w dokumencie i w JSON są
`meals` i `portions`, więc `form.get('Meals')` w Angularze zwraca `null`. Przykład ma `IExceptionHandlingProvider`, który odpowiada
nazwami z JSON:
[`JsonFieldNamesProvider`](https://github.com/tailored-apps/SharedComponents/blob/master/samples/TailoredApps.Shared.Demo.OpenApi/JsonFieldNamesProvider.cs).
W Angularze wystarczy wtedy:

```typescript
import { FormGroup } from '@angular/forms';

/** Shows every error at its field; returns the messages that belong to none. */
export function showServerErrors(form: FormGroup, errors: { field?: string; message: string }[]): string[] {
  const others: string[] = [];
  for (const { field, message } of errors) {
    const control = field ? form.get(field.replace(/\[(\d+)\]/g, '.$1')) : null;   // meals[1].portions -> meals.1.portions
    if (!control) {
      others.push(message);
      continue;
    }
    control.setErrors({ ...control.errors, server: [...(control.errors?.['server'] ?? []), message] });
    control.markAsTouched();
  }
  return others;
}
```

Angular usuwa błąd `server`, gdy użytkownik zmieni pole. Pole, które w dokumencie nie może być `null`, potrzebuje w formularzu
wartości początkowej: `false` dla `boolean`, a nie `null`.

### Wartości ustawiane przez serwer

Akcja często kopiuje do wiadomości wartość z adresu. Oznacz taką właściwość atrybutem `[ReadOnly(true)]` z
`System.ComponentModel`, a dokument nie będzie jej wymagał od klientów:

```csharp
public class CheckoutOrder
{
    [ReadOnly(true)]                  // request.Number = number, z adresu
    public string Number { get; set; } = string.Empty;

    public string Provider { get; set; } = string.Empty;
}
```

Biblioteka niczego nie zgaduje: właściwość, która ma tylko taką samą nazwę jak parametr z adresu, zostaje w dokumencie. Atrybut
zmienia dokument, a nie JSON: wartość, którą klient mimo to wyśle, zostanie odczytana, więc akcja musi ją nadpisać.

### Serwer testowy

Domyślna publikacja nie zawiera ani pliku, ani stron. Żeby pokazać je na serwerze testowym, opublikuj dla niego dokument i włącz
tam strony:

```bash
dotnet publish -c Release -p:OpenApiPublishDocuments=true
```

```bash
WebApiOpenApi__Enabled=true
```

Potrzebne jest jedno i drugie, więc jedno błędne ustawienie na produkcji niczego nie pokaże.

### Praca przy starcie aplikacji

Żeby zapisać dokument, build uruchamia aplikację bez jej usług w tle (hosted services) i bez nasłuchiwania na porcie, ale kod w
`Program.cs` się wykonuje. Pomiń to, co nie może się wtedy wydarzyć:

```csharp
if (!app.Environment.IsGeneratingOpenApiDocument())
    await app.MigrateDatabaseAsync();
```

### Sprawdzanie dokumentu w CI

Build w konfiguracji Release nie zapisuje dokumentu. Ten krok kończy się błędem, gdy ktoś zapomniał zbudować projekt przed commitem:

```bash
dotnet build src/Shop.Api
git diff --exit-code -- src/Shop.Api/openapi
```

### Warto wiedzieć

- Projekt z kilkoma frameworkami zapisuje dokument z pierwszego z nich i tylko wtedy, gdy budowane są wszystkie:
  `dotnet run -f net11.0` go nie aktualizuje.
- Komentarze XML w minimal API pochodzą z publicznej metody obsługującej endpoint; lambda i metoda prywatna ich nie mają.
- Przy kilku schematach uwierzytelniania operacja jest oznaczona tokenem Bearer tylko wtedy, gdy przyjmuje go jej polityka albo
  schemat domyślny.
- Domyślna polityka autoryzacji (fallback policy) obejmuje też dokument i strony: wymagają wtedy zalogowanego użytkownika.
- Endpointy tylko dla środowiska Development są zmapowane w chwili zapisu dokumentu. Pomiń je przez `.ExcludeFromDescription()`.
- Właściwość oznaczona `[ReadOnly(true)]` jest pomijana tylko wtedy, gdy typ jest wyłącznie treścią żądania. Typ, który jest też
  zwracany, ją zachowuje; zostaje również właściwość ze słowem kluczowym `required`, bo JSON musi ją zawierać.

---

## API Reference

| Typ | Rodzaj | Opis |
|-----|--------|------|
| `WebApiOpenApiExtensions.AddTailoredOpenApi` | Ext. method | Rejestruje to, czego build potrzebuje do zapisania dokumentu |
| `WebApiOpenApiExtensions.MapTailoredOpenApi` | Ext. method | Serwuje dokument, Scalar i Swagger UI tam, gdzie pozwalają na to opcje |
| `WebApiOpenApiExtensions.IsGeneratingOpenApiDocument` | Ext. method | `true`, gdy aplikację uruchomił build, żeby zapisać dokument |
| `WebApiOpenApiOptions` | Opcje | Główna konfiguracja (sekcja `WebApiOpenApi`) |
| `ApiReferencePageSettings` | Opcje | Jedna strona: włączona lub nie, i jej adres |
| `OpenApiDocumentSettings` | Opcje | Zawartość dokumentu |

---

## 🤖 AI Agent Prompt

````markdown
## TailoredApps.Shared.WebApi.OpenApi - AI agent instructions

You are using TailoredApps.Shared.WebApi.OpenApi: the build writes the OpenAPI document of the API to
openapi/openapi.json, with the FluentValidation rules in it, and Scalar and Swagger UI show that file in Development.

### Registration
```csharp
// Program.cs
builder.AddTailoredOpenApi();
builder.Services.AddOpenApi();   // in the application itself: adds the XML comments
var app = builder.Build();
app.MapTailoredOpenApi();
```
In the csproj: <GenerateDocumentationFile>true</GenerateDocumentationFile> for the XML comments.

### What gets configured
- A Debug build starts the application in the Development environment and writes openapi/openapi.json
- GET /openapi/v1.json (the file), /scalar and /swagger, in Development only
- Schemas with the rules of every registered IValidator<T>, an operationId per operation, the bearer token

### Configuration (WebApiOpenApi section)
- Enabled, Scalar:Enabled, Swagger:Enabled - null: Development only; true/false: override
- DocumentPath, DocumentFile, Scalar:Path, Swagger:Path
- Document: Title, Version, Description, ValidationRules, StrictNumbers, OperationIds, OmitServerValues, BearerAuthentication
- MSBuild: OpenApiPublishDocuments, OpenApiGenerateDocumentsOnBuild, OpenApiGenerationEnvironment, OpenApiDocumentsDirectory

### Rules
- Commit openapi/openapi.json; never edit it by hand - change the message, the validator or the endpoint and build
- Never put the document in wwwroot, and do not call MapOpenApi(): the file is the only source
- Register validators in the container (AddValidatorsFromAssemblyContaining<T>()), otherwise their rules are missing
- Keep the validation on the server: Must, conditions and database checks are not in the document
- Give a rule that always applies a chain of its own, apart from rules with When or Unless, otherwise it is missing as well
- Answer validation errors with the names of the JSON (meals[1].portions), so that a form can show them at the field
- Skip migrations and other work at start when app.Environment.IsGeneratingOpenApiDocument() is true
- Mark development-only endpoints with ExcludeFromDescription()
- Mark a body property the action sets itself (from the route, from the user) with [ReadOnly(true)] from System.ComponentModel, and
  always overwrite it in the action: the mark changes the document only
````
