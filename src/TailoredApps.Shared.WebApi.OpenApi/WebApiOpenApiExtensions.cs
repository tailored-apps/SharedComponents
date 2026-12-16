using System;
using System.IO;
using System.Linq;
using System.Reflection;
using MicroElements.AspNetCore.OpenApi.FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using Scalar.AspNetCore;
using TailoredApps.Shared.WebApi.OpenApi.Options;
using TailoredApps.Shared.WebApi.OpenApi.Transformers;

namespace TailoredApps.Shared.WebApi.OpenApi;

/// <summary>
/// Entry points of the library: the OpenAPI document is written to a file when the project is built, and that file is
/// what Scalar and Swagger UI show in the Development environment.
/// </summary>
/// <example>
/// <code>
/// var builder = WebApplication.CreateBuilder(args);
/// builder.AddTailoredOpenApi();
///
/// var app = builder.Build();
/// app.MapTailoredOpenApi();
/// app.Run();
/// </code>
/// </example>
public static class WebApiOpenApiExtensions
{
    /// <summary>The default configuration section (<c>WebApiOpenApi</c>) bound into <see cref="WebApiOpenApiOptions"/>.</summary>
    public const string DefaultConfigurationSectionName = "WebApiOpenApi";

    /// <summary>The name of the document inside the application. The build expects this one.</summary>
    internal const string DocumentName = "v1";

    private const string LogCategory = "TailoredApps.Shared.WebApi.OpenApi";

    /// <summary>
    /// Registers what the build needs to write the OpenAPI document, with options from the <c>WebApiOpenApi</c>
    /// configuration section and the optional <paramref name="configure"/> overrides.
    /// </summary>
    /// <param name="builder">The host application builder (for example a <see cref="WebApplicationBuilder"/>).</param>
    /// <param name="configure">An optional callback to override the options in code. Applied after configuration binding.</param>
    /// <returns>The same <paramref name="builder"/> instance so calls can be chained.</returns>
    public static IHostApplicationBuilder AddTailoredOpenApi(this IHostApplicationBuilder builder, Action<WebApiOpenApiOptions>? configure = null)
        => builder.AddTailoredOpenApi(DefaultConfigurationSectionName, configure);

    /// <summary>
    /// Registers what the build needs to write the OpenAPI document, with options from the given configuration section
    /// and the optional <paramref name="configure"/> overrides.
    /// </summary>
    /// <param name="builder">The host application builder (for example a <see cref="WebApplicationBuilder"/>).</param>
    /// <param name="configurationSectionName">The configuration section to bind. Pass <c>null</c> or empty to skip binding.</param>
    /// <param name="configure">An optional callback to override the options in code. Applied after configuration binding.</param>
    /// <returns>The same <paramref name="builder"/> instance so calls can be chained.</returns>
    public static IHostApplicationBuilder AddTailoredOpenApi(
        this IHostApplicationBuilder builder,
        string? configurationSectionName,
        Action<WebApiOpenApiOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = new WebApiOpenApiOptions();
        if (!string.IsNullOrWhiteSpace(configurationSectionName))
            builder.Configuration.GetSection(configurationSectionName).Bind(options);

        configure?.Invoke(options);

        RequireRootedPath(options.DocumentPath, nameof(options.DocumentPath));
        RequireRootedPath(options.Scalar.Path, $"{nameof(options.Scalar)}:{nameof(options.Scalar.Path)}");
        RequireRootedPath(options.Swagger.Path, $"{nameof(options.Swagger)}:{nameof(options.Swagger.Path)}");
        ArgumentException.ThrowIfNullOrWhiteSpace(options.DocumentFile);

        builder.Services.AddSingleton(options);

        var document = options.Document;
        if (document.ValidationRules)
            builder.Services.AddFluentValidationRulesToOpenApi();

        builder.Services.AddOpenApi(DocumentName, openApi =>
        {
            // The default is 3.1 on .NET 10 and 3.2 on .NET 11. One version, and the one generators can read.
            openApi.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;

            // Before the validation rules: a validator can make such a property required in a request.
            openApi.AddSchemaTransformer(new OptionalPropertyTransformer());
            if (document.StrictNumbers)
                openApi.AddSchemaTransformer(new StrictNumberTransformer());
            if (document.ValidationRules)
                openApi.AddFluentValidationRules();
            if (document.OmitServerValues)
            {
                var serverValues = new ServerValueTransformer();
                openApi.AddOperationTransformer(serverValues);
                openApi.AddDocumentTransformer(serverValues);
            }

            if (document.OperationIds)
            {
                var operationIds = new OperationIdTransformer();
                openApi.AddOperationTransformer(operationIds);
                openApi.AddDocumentTransformer(operationIds);
            }

            if (document.BearerAuthentication)
            {
                var bearer = new BearerSecurityTransformer();
                openApi.AddOperationTransformer(bearer);
                openApi.AddDocumentTransformer(bearer);
            }

            openApi.AddDocumentTransformer((description, context, _) =>
            {
                description.Info.Title = document.Title ?? context.ApplicationServices.GetRequiredService<IHostEnvironment>().ApplicationName;
                description.Info.Version = document.Version;
                description.Info.Description = document.Description;
                return System.Threading.Tasks.Task.CompletedTask;
            });
        });

        return builder;
    }

    /// <summary>
    /// Serves the document the build has written, and the Scalar and Swagger UI pages for it, where the options allow
    /// it: by default in the Development environment only. Nothing is mapped otherwise.
    /// </summary>
    /// <param name="app">The built web application.</param>
    /// <returns>The same <paramref name="app"/> instance so calls can be chained.</returns>
    /// <exception cref="InvalidOperationException"><c>AddTailoredOpenApi</c> was not called.</exception>
    public static WebApplication MapTailoredOpenApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var options = app.Services.GetService<WebApiOpenApiOptions>()
            ?? throw new InvalidOperationException("Call builder.AddTailoredOpenApi() before app.MapTailoredOpenApi().");

        if (options.Enabled == false)
            return app;

        var enabled = options.Enabled ?? app.Environment.IsDevelopment();
        var scalar = options.Scalar.Enabled ?? enabled;
        var swagger = options.Swagger.Enabled ?? enabled;
        if (!enabled && !scalar && !swagger)
            return app;

        var candidates = DocumentLocations(options.DocumentFile, app.Environment.ContentRootPath);
        if (!app.Environment.IsGeneratingOpenApiDocument() && FindDocument(candidates) is null)
        {
            app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory).LogWarning(
                "The OpenAPI document was not found ({Locations}), so {Path} answers 404. A Debug build writes it; see the OpenApiPublishDocuments property to publish it.",
                string.Join(", ", candidates), options.DocumentPath);
        }

        // The file is looked up for every request: a build while the application runs is visible after a page reload.
        app.MapGet(options.DocumentPath, IResult (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-cache";
            return FindDocument(candidates) is { } file
                ? Results.File(file, "application/json", lastModified: File.GetLastWriteTimeUtc(file))
                : Results.Problem("The OpenAPI document has not been written. Build the project in the Debug configuration.", statusCode: StatusCodes.Status404NotFound);
        }).ExcludeFromDescription();

        var title = options.Document.Title ?? app.Environment.ApplicationName;
        if (scalar)
        {
            app.MapScalarApiReference(options.Scalar.Path, page => page
                .WithTitle(title)
                .AddDocument(DocumentName, title, options.DocumentPath)).ExcludeFromDescription();
        }

        if (swagger)
        {
            // Relative, so that the page also works behind a proxy that adds a path prefix.
            var prefix = options.Swagger.Path.Trim('/');
            var root = string.Concat(Enumerable.Repeat("../", prefix.Split('/').Length));
            app.MapSwaggerUI(prefix, page =>
            {
                page.DocumentTitle = title;
                page.SwaggerEndpoint(root + options.DocumentPath.TrimStart('/'), title);
            }).ExcludeFromDescription();
        }

        return app;
    }

    /// <summary>
    /// Whether the application was started by the build to write the OpenAPI document, not to serve requests. Use it to
    /// skip what must not happen then, such as applying database migrations.
    /// </summary>
    /// <param name="environment">The host environment.</param>
    /// <returns><c>true</c> while the document is written.</returns>
    public static bool IsGeneratingOpenApiDocument(this IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
    }

    private static string[] DocumentLocations(string file, string contentRoot)
        => Path.IsPathRooted(file)
            ? [file]
            : new[] { Path.GetFullPath(file, contentRoot), Path.GetFullPath(file, AppContext.BaseDirectory) }.Distinct().ToArray();

    private static string? FindDocument(string[] candidates) => Array.Find(candidates, File.Exists);

    private static void RequireRootedPath(string path, string setting)
    {
        if (string.IsNullOrWhiteSpace(path) || path[0] != '/' || path.Length == 1)
            throw new ArgumentException($"{setting} must be an address that starts with '/' and is not the root, but is '{path}'.", setting);
    }
}
