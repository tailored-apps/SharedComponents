using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace TailoredApps.Shared.WebApi.OpenApi.Transformers;

/// <summary>
/// The JSON options of ASP.NET Core let a number arrive as a string, so its schema is "number or string, with this
/// pattern". The contract is the number; that the service forgives more is not something a client should be built on.
/// </summary>
internal sealed class StrictNumberTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        const JsonSchemaType numbers = JsonSchemaType.Integer | JsonSchemaType.Number;

        // An application that writes its numbers as strings does return strings.
        var writtenAsString = (context.JsonTypeInfo.Options.NumberHandling & JsonNumberHandling.WriteAsString) != 0;
        if (!writtenAsString && schema.Type is { } type && (type & numbers) != 0)
        {
            // The pattern describes the string. A route parameter has it even when its type is already a number.
            schema.Type = type & ~JsonSchemaType.String;
            schema.Pattern = null;
        }

        return Task.CompletedTask;
    }
}
