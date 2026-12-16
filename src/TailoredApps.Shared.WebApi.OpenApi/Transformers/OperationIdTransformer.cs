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
    // In the metadata of an operation, which is not written to the document: the id is ours, not the application's.
    private const string FromAction = "tailored-id-from-action";

    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(operation.OperationId) && context.Description.ActionDescriptor is ControllerActionDescriptor action)
        {
            operation.OperationId = CamelCase(action.ActionName);
            (operation.Metadata ??= new Dictionary<string, object>())[FromAction] = true;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// The rest is named here, where all operations are known, because an id that is there twice makes the document
    /// invalid. A name the application gave comes first, then the name of an action, then the method and the path.
    /// Different paths can give the same name (<c>/foo-bar</c> and <c>/foo/bar</c>): the next one gets a number.
    /// </summary>
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var operations = document.Paths
            .SelectMany(path => (path.Value.Operations ?? []).Select(operation => (Path: path.Key, Method: operation.Key.Method, Operation: operation.Value)))
            .ToList();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var named = new HashSet<OpenApiOperation>(ReferenceEqualityComparer.Instance);

        foreach (var fromAction in new[] { false, true })
        {
            var unique = operations
                .Select(entry => entry.Operation)
                .Where(operation => !string.IsNullOrEmpty(operation.OperationId) && (operation.Metadata?.ContainsKey(FromAction) == true) == fromAction)
                .GroupBy(operation => operation.OperationId!, StringComparer.Ordinal)
                .Where(group => group.Count() == 1 && !taken.Contains(group.Key))
                .ToList();
            foreach (var group in unique)
            {
                taken.Add(group.Key);
                named.Add(group.Single());
            }
        }

        // Sorted, so that the numbers do not depend on the order in which the endpoints are mapped.
        foreach (var (path, method, operation) in operations
            .Where(entry => !named.Contains(entry.Operation))
            .OrderBy(entry => entry.Path, StringComparer.Ordinal).ThenBy(entry => entry.Method, StringComparer.Ordinal))
        {
            var name = FromPath(method, path);
            var id = name;
            for (var number = 2; !taken.Add(id); number++)
                id = $"{name}{number}";
            operation.OperationId = id;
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
