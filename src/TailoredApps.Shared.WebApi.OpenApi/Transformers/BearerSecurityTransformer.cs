using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace TailoredApps.Shared.WebApi.OpenApi.Transformers;

/// <summary>
/// Describes the bearer token and marks the operations that need it, so that the pages have a field for the token and
/// a generated client knows where to send it. An application without bearer authentication is left as it is.
/// </summary>
internal sealed class BearerSecurityTransformer : IOpenApiOperationTransformer, IOpenApiDocumentTransformer
{
    private const string SchemeId = "Bearer";

    public async Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAllowAnonymous>().Any())
            return;

        var protectedByItself = metadata.Any(item => item is IAuthorizeData or AuthorizationPolicy);
        var protectedByDefault = context.ApplicationServices.GetService<IOptions<AuthorizationOptions>>()?.Value.FallbackPolicy is not null;
        if ((!protectedByItself && !protectedByDefault) || !await UsesBearerAsync(context.ApplicationServices))
            return;

        (operation.Security ??= []).Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(SchemeId, context.Document)] = [],
        });
    }

    public async Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        if (!await UsesBearerAsync(context.ApplicationServices))
            return;

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes.TryAdd(SchemeId, new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
        });
    }

    /// <summary>By the name of the handler: the JWT one is in a package this library does not need.</summary>
    private static async Task<bool> UsesBearerAsync(IServiceProvider services)
        => services.GetService<IAuthenticationSchemeProvider>() is { } provider
            && (await provider.GetAllSchemesAsync()).Any(scheme => scheme.HandlerType.Name is "JwtBearerHandler" or "BearerTokenHandler");
}
