using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace TailoredApps.Shared.WebApi.OpenApi.Transformers;

/// <summary>
/// Names the operations that have no name: a client generator makes a method of every operationId. An endpoint named
/// with <c>WithName</c>, or a route with a name, keeps it.
/// </summary>
internal sealed class OperationIdTransformer : IOpenApiOperationTransformer, IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(operation.OperationId) && context.Description.ActionDescriptor is ControllerActionDescriptor action)
            operation.OperationId = CamelCase(action.ActionName);

        return Task.CompletedTask;
    }

    /// <summary>
    /// The rest is named here, where all operations are known. The same action name in two controllers would be the
    /// same id twice, which is not a valid document, so those are named by method and path as well.
    /// </summary>
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var operations = document.Paths
            .SelectMany(path => (path.Value.Operations ?? []).Select(operation => (Path: path.Key, Method: operation.Key.Method, Operation: operation.Value)))
            .ToList();

        var repeated = operations
            .Where(entry => !string.IsNullOrEmpty(entry.Operation.OperationId))
            .GroupBy(entry => entry.Operation.OperationId!, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (path, method, operation) in operations)
        {
            if (string.IsNullOrEmpty(operation.OperationId) || repeated.Contains(operation.OperationId))
                operation.OperationId = FromPath(method, path);
        }

        return Task.CompletedTask;
    }

    /// <summary><c>GET /api/products/{id}</c> becomes <c>getApiProductsById</c>.</summary>
    internal static string FromPath(string method, string path)
    {
        var name = new StringBuilder(method.ToLowerInvariant());
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment.Contains('{', StringComparison.Ordinal))
                name.Append("By");
            foreach (var word in Words(segment))
                name.Append(char.ToUpperInvariant(word[0])).Append(word, 1, word.Length - 1);
        }

        return name.ToString();
    }

    private static IEnumerable<string> Words(string segment)
    {
        var start = -1;
        for (var i = 0; i <= segment.Length; i++)
        {
            var isWord = i < segment.Length && char.IsAsciiLetterOrDigit(segment[i]);
            if (isWord && start < 0)
                start = i;
            else if (!isWord && start >= 0)
            {
                yield return segment[start..i];
                start = -1;
            }
        }
    }

    private static string CamelCase(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
