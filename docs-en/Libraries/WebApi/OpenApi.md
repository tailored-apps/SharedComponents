# TailoredApps.Shared.WebApi.OpenApi

[![NuGet](https://img.shields.io/nuget/v/TailoredApps.Shared.WebApi.OpenApi)](https://www.nuget.org/packages/TailoredApps.Shared.WebApi.OpenApi/)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](https://github.com/tailored-apps/SharedComponents/blob/master/LICENSE)

---

## Description

One contract for the API, its documentation and its clients. The build writes the OpenAPI document of the application to a
file, with the rules of your **FluentValidation** validators in the schemas. The same file is shown in **Scalar** and
**Swagger UI** and is what a client generator reads, so a frontend gets its types and its form validation from the backend.

- **Written by the build, not at run time.** `openapi/openapi.json` is the only source. The running application serves that
  file and generates nothing.
- **Not published by mistake.** The file is outside `wwwroot` and is kept out of the publish output. (The Web SDK publishes
  every `*.json` file of a project, so the directory alone would not be enough.)
- **Development only by default.** The document, Scalar and Swagger UI can be switched separately by configuration.
- **Ready for client generators:** OpenAPI 3.1 on every target framework, a unique `operationId` for every operation, numbers
  described as numbers, and no request properties that the server fills from the route.

A sample in one project that shows all of it: [The OpenAPI sample](../../Demo/OpenApi.md).

---

## Installation

```bash
dotnet add package TailoredApps.Shared.WebApi.OpenApi
```

---

## DI Registration

```csharp
// Program.cs
using TailoredApps.Shared.WebApi.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.AddTailoredOpenApi();
builder.Services.AddOpenApi();   // adds the XML comments, see below

var app = builder.Build();

app.MapTailoredOpenApi();        // /scalar, /swagger, /openapi/v1.json
app.Run();
```

Build the project once: `openapi/openapi.json` appears next to the project file. Commit it, so that a change of the contract is
visible in a pull request.

`AddTailoredOpenApi` works alone. The second call is Microsoft's own: its source generator reads XML comments only for a call
made in the application's code. It also needs `<GenerateDocumentationFile>true</GenerateDocumentationFile>` in the project.

---

## Configuration

Everything is optional; these are the defaults (`Title` defaults to the name of the application):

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

| Setting | Meaning |
|---------|---------|
| `Enabled` | `null`: Development only. `true`: everywhere. `false`: nowhere, whatever the pages say |
| `Scalar:Enabled`, `Swagger:Enabled` | `null`: the same as `Enabled`. `true` or `false` overrides it for this page |
| `DocumentPath`, `Scalar:Path`, `Swagger:Path` | Addresses |
| `DocumentFile` | The file that is served; relative to the content root, then to the application's assemblies |
| `Document` | What the build writes. A change is visible after the next build |

The same options can be set in code, and take precedence: `builder.AddTailoredOpenApi(options => options.Swagger.Enabled = false)`.

### Build properties

Set in the project file:

| Property | Default | Meaning |
|----------|---------|---------|
| `OpenApiPublishDocuments` | `false` | `true` puts the document in the publish output |
| `OpenApiGenerateDocumentsOnBuild` | `true` for Debug, `false` otherwise | Whether a build writes the document |
| `OpenApiGenerationEnvironment` | `Development` | The environment the application is started in to write it |
| `OpenApiDocumentsDirectory` | `openapi` | Where it is written. A directory inside `wwwroot` is refused (`TAOA001`) |

---

## Usage

### Validation rules for the frontend

A validator registered in the container is enough:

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

Generators such as Orval or Hey API make typed calls and validation schemas from the file:

```bash
npx orval --input ../Shop.Api/openapi/openapi.json --output ./src/api
```

| FluentValidation | In the document |
|------------------|-----------------|
| `NotEmpty`, `NotNull` | `required`, `minLength` or `minItems` |
| `MaximumLength`, `Length`, `Matches`, `EmailAddress` | `maxLength`, `minLength`, `pattern`, `format` |
| `GreaterThan`, `InclusiveBetween`, ... | `minimum`, `maximum`, `exclusiveMinimum`, ... |
| `Must`, rules with `When` or `Unless`, checks in a database | nothing: the server still checks them and answers 400 |

A number with `GreaterThan(0)` is not `required`, because the rule alone does not say so; add `NotEmpty()` when it is.

### A test server

The default publish has neither the file nor the pages. To show them on a test server, publish the document for it and switch
the pages on there:

```bash
dotnet publish -c Release -p:OpenApiPublishDocuments=true
```

```bash
WebApiOpenApi__Enabled=true
```

Both are needed, so one wrong setting in production shows nothing.

### Work at application start

To write the document the build starts the application, without its hosted services and without listening on a port, but the
code in `Program.cs` runs. Skip what must not happen then:

```csharp
if (!app.Environment.IsGeneratingOpenApiDocument())
    await app.MigrateDatabaseAsync();
```

### Checking the document in CI

A Release build does not write the document. This step fails when somebody forgot to build before a commit:

```bash
dotnet build src/Shop.Api
git diff --exit-code -- src/Shop.Api/openapi
```

### Good to know

- A project with several target frameworks writes the document from the first one, and only when all of them are built:
  `dotnet run -f net11.0` does not update it.
- XML comments of a minimal API come from a handler that is a public method; a lambda or a private method has none.
- With several authentication schemes, an operation is marked with the bearer token only when its policy, or the default scheme,
  accepts one.
- A fallback authorization policy also covers the document and the pages: they need a signed-in user then.
- Development-only endpoints are mapped when the document is written. Leave them out with `.ExcludeFromDescription()`.
- A property of a request body that repeats a route parameter (`request.Number = number`) is left out only when the type is
  nothing but a request body. A type that is also returned keeps it.

---

## API Reference

| Type | Kind | Description |
|------|------|-------------|
| `WebApiOpenApiExtensions.AddTailoredOpenApi` | Ext. method | Registers what the build needs to write the document |
| `WebApiOpenApiExtensions.MapTailoredOpenApi` | Ext. method | Serves the document, Scalar and Swagger UI where the options allow it |
| `WebApiOpenApiExtensions.IsGeneratingOpenApiDocument` | Ext. method | `true` when the build has started the application to write the document |
| `WebApiOpenApiOptions` | Options | Root configuration (`WebApiOpenApi` section) |
| `ApiReferencePageSettings` | Options | One page: switched on or off, and its address |
| `OpenApiDocumentSettings` | Options | Content of the document |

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
- Skip migrations and other work at start when app.Environment.IsGeneratingOpenApiDocument() is true
- Mark development-only endpoints with ExcludeFromDescription()
````
