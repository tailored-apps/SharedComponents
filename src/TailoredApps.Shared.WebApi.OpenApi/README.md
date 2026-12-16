# TailoredApps.Shared.WebApi.OpenApi

The build writes the OpenAPI document of an ASP.NET Core Web API to a file, with the rules of the FluentValidation
validators in its schemas. Scalar and Swagger UI show that file in Development, and client generators read it, so a
frontend gets its types and its form validation from the backend.

## Installation

```bash
dotnet add package TailoredApps.Shared.WebApi.OpenApi
```

## Registration

```csharp
// Program.cs
using TailoredApps.Shared.WebApi.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.AddTailoredOpenApi();
builder.Services.AddOpenApi();   // adds the XML comments

var app = builder.Build();

app.MapTailoredOpenApi();        // /scalar, /swagger, /openapi/v1.json
app.Run();
```

Build the project once and commit `openapi/openapi.json`, which appears next to the project file.

## Configuration

All optional; these are the defaults:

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

`Enabled: null` means Development only. `Scalar` and `Swagger` follow it unless they have a value of their own.

## Good to know

- The file is the only source: the running application serves it and generates nothing.
- It is not published. For a test server: `dotnet publish -p:OpenApiPublishDocuments=true`, and `WebApiOpenApi__Enabled=true` there.
- A Debug build writes it, by starting the application in the Development environment without hosted services. Guard
  work at start, such as migrations, with `app.Environment.IsGeneratingOpenApiDocument()`.
- A body property the action sets itself, for example from the route, is left out when it is marked with `[ReadOnly(true)]`.
- Rules with `Must`, `When` or `Unless` are not in the document. The server still has to validate every request.

## Sample

One project that shows every feature: https://github.com/tailored-apps/SharedComponents/tree/master/samples/TailoredApps.Shared.Demo.OpenApi

## Documentation

https://shared.tailoredapps.pl/en/Libraries/WebApi/OpenApi/
