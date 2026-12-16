using System.Linq;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace TailoredApps.Shared.WebApi.OpenApi.Transformers;

/// <summary>
/// A constructor parameter makes its property required in the schema, also when the property is left out of the JSON
/// while it has no value (<c>JsonIgnoreCondition.WhenWritingNull</c>). The error model of ExceptionHandling is such a
/// type, and a client that checks what it receives would refuse a valid answer.
/// </summary>
internal sealed class OptionalPropertyTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        // Not for a part of another schema: there the type information is the one of the property.
        if (context.JsonPropertyInfo is null && schema.Required is { Count: > 0 } required)
        {
            foreach (var property in context.JsonTypeInfo.Properties.Where(property => !property.IsRequired && MayBeLeftOut(property.AttributeProvider)))
                required.Remove(property.Name);
        }

        return Task.CompletedTask;
    }

    private static bool MayBeLeftOut(System.Reflection.ICustomAttributeProvider? member)
        => member?.GetCustomAttributes(typeof(JsonIgnoreAttribute), inherit: true).OfType<JsonIgnoreAttribute>()
            .Any(ignore => ignore.Condition is JsonIgnoreCondition.WhenWritingNull or JsonIgnoreCondition.WhenWritingDefault) == true;
}
