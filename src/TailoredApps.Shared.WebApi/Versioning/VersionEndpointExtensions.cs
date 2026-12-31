using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TailoredApps.Shared.WebApi.Options;

namespace TailoredApps.Shared.WebApi.Versioning;

/// <summary>Maps the endpoint that names the running build.</summary>
internal static class VersionEndpointExtensions
{
    public static WebApplication MapDefaultVersionEndpoint(this WebApplication app, WebApiDefaultsOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.VersionPath))
        {
            return app;
        }

        // The build does not change while the process runs.
        var body = Serialize(Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

        app.MapGet(options.VersionPath, (RequestDelegate)(context =>
        {
            context.Response.ContentType = "application/json; charset=utf-8";
            // Right after a deployment nobody may be shown the previous version.
            context.Response.Headers.CacheControl = "no-cache";
            return context.Response.WriteAsync(body);
        })).ExcludeFromDescription();

        return app;
    }

    private static string Serialize(string? version)
    {
        using var stream = new MemoryStream();
        // The relaxed encoder leaves the "+" before the commit readable.
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteString("version", version);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
