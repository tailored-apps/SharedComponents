using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace TailoredApps.Shared.WebApi.OpenApi.Transformers;

/// <summary>
/// Removes values from the request side of the document that the server has from elsewhere: query parameters made of
/// read-only properties (nothing can be bound to them), and body properties marked with <c>[ReadOnly(true)]</c>, which
/// the action sets itself (<c>request.Number = number</c>). Only the mark counts: a body property with the name of a
/// route parameter can be a value of its own.
/// </summary>
internal sealed class ServerValueTransformer : IOpenApiOperationTransformer, IOpenApiDocumentTransformer
{
    /// <summary>Key of the note the operation step leaves for the document step. Metadata is not written to the document.</summary>
    private const string ServerValuesKey = "TailoredApps.ServerValues";

    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var parameters = context.Description.ParameterDescriptions;

        foreach (var name in parameters.Where(IsReadOnlyQueryValue).Select(parameter => parameter.Name))
        {
            var written = operation.Parameters?.FirstOrDefault(parameter => parameter.In == ParameterLocation.Query && parameter.Name == name);
            if (written is not null)
                operation.Parameters!.Remove(written);
        }

        var body = parameters.FirstOrDefault(parameter => parameter.Source == BindingSource.Body);
        if (body?.Type is null)
            return Task.CompletedTask;

        // A property the serializer requires (the C# keyword "required") has to be sent, whatever the mark says.
        var json = context.ApplicationServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        var serverValues = json.GetTypeInfo(body.Type).Properties
            .Where(property => !property.IsRequired && IsMarkedReadOnly(property))
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);

        if (serverValues.Count > 0)
            (operation.Metadata ??= new Dictionary<string, object>())[ServerValuesKey] = serverValues;

        return Task.CompletedTask;
    }

    /// <summary>
    /// A schema is shared by everything that refers to it. It is changed only when it is nothing but a request body: in a
    /// response the property means something.
    /// </summary>
    public async Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var operations = document.Paths.Values.SelectMany(path => path.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>());
        var bodies = operations
            .SelectMany(operation => (operation.RequestBody?.Content?.Values ?? [])
                .Select(content => (content.Schema as OpenApiSchemaReference)?.Reference.Id)
                .OfType<string>()
                .Select(id => (Id: id, ServerValues: ServerValues(operation))))
            .GroupBy(body => body.Id, StringComparer.Ordinal)
            .Where(group => group.All(body => body.ServerValues.Count > 0))
            .ToList();
        if (bodies.Count == 0)
            return;

        var references = CountReferences(await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, cancellationToken));
        foreach (var body in bodies)
        {
            if (references.GetValueOrDefault(body.Key) != body.Count())
                continue;
            if (document.Components?.Schemas?.TryGetValue(body.Key, out var schema) != true || schema is not OpenApiSchema target)
                continue;

            foreach (var name in body.First().ServerValues)   // the same in every use: they belong to the type
            {
                target.Properties?.Remove(name);
                target.Required?.Remove(name);
            }
        }
    }

    private static HashSet<string> ServerValues(OpenApiOperation operation)
        => operation.Metadata?.TryGetValue(ServerValuesKey, out var value) == true ? (HashSet<string>)value : [];

    private static bool IsMarkedReadOnly(JsonPropertyInfo property)
        => property.AttributeProvider?.GetCustomAttributes(typeof(ReadOnlyAttribute), inherit: true)
            .OfType<ReadOnlyAttribute>().Any(attribute => attribute.IsReadOnly) == true;

    private static bool IsReadOnlyQueryValue(ApiParameterDescription parameter)
        => parameter.Source == BindingSource.Query
            && parameter.ModelMetadata is { MetadataKind: ModelMetadataKind.Property, IsReadOnly: true, IsEnumerableType: false };

    private static Dictionary<string, int> CountReferences(string json)
    {
        const string prefix = "#/components/schemas/";
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        using var parsed = JsonDocument.Parse(json);
        Visit(parsed.RootElement);
        return counts;

        void Visit(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray())
                    Visit(item);
            }
            else if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    if (property.Name == "$ref" && property.Value.ValueKind == JsonValueKind.String
                        && property.Value.GetString() is { } target && target.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        var id = target[prefix.Length..];
                        counts[id] = counts.GetValueOrDefault(id) + 1;
                    }
                    else
                    {
                        Visit(property.Value);
                    }
                }
            }
        }
    }
}
