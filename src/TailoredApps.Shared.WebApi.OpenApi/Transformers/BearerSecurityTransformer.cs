using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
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

        if (!await AcceptsBearerAsync(metadata, context.ApplicationServices))
            return;

        (operation.Security ??= []).Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(SchemeId, context.Document)] = [],
        });
    }

    public async Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.ApplicationServices.GetService<IAuthenticationSchemeProvider>() is not { } schemes || !await HasBearerAsync(schemes))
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

    /// <summary>
    /// Whether the endpoint needs a user, and a bearer token is a way to be one: the schemes of its policy count, and
    /// the default scheme when the policy names none. The same rules as in the authorization middleware.
    /// </summary>
    private static async Task<bool> AcceptsBearerAsync(IList<object> metadata, IServiceProvider services)
    {
        if (services.GetService<IAuthenticationSchemeProvider>() is not { } schemes || services.GetService<IAuthorizationPolicyProvider>() is not { } policies)
            return false;

        // With the fallback policy, when the endpoint says nothing itself.
        var policy = await AuthorizationPolicy.CombineAsync(policies, metadata.OfType<IAuthorizeData>(), metadata.OfType<AuthorizationPolicy>());
        if (policy is null && !metadata.OfType<IAuthorizationRequirementData>().Any())
            return false;

        if (policy is not { AuthenticationSchemes.Count: > 0 })
            return await IsBearerAsync(await schemes.GetDefaultAuthenticateSchemeAsync(), schemes);

        foreach (var name in policy.AuthenticationSchemes)
        {
            if (await IsBearerAsync(await schemes.GetSchemeAsync(name), schemes))
                return true;
        }

        return false;
    }

    /// <summary>
    /// A scheme that forwards to others chooses for every request, so it accepts a token when the application has a
    /// bearer scheme: AddPolicyScheme, and the "bearer or cookie" scheme of ASP.NET Core Identity.
    /// </summary>
    private static async Task<bool> IsBearerAsync(AuthenticationScheme? scheme, IAuthenticationSchemeProvider schemes)
        => scheme is not null
            && (IsHandler(scheme, "JwtBearerHandler", "BearerTokenHandler")
                || (IsHandler(scheme, "PolicySchemeHandler", "CompositeIdentityHandler") && await HasBearerAsync(schemes)));

    private static async Task<bool> HasBearerAsync(IAuthenticationSchemeProvider schemes)
        => (await schemes.GetAllSchemesAsync()).Any(scheme => IsHandler(scheme, "JwtBearerHandler", "BearerTokenHandler"));

    /// <summary>By the name of the handler or of a base class: the JWT one is in a package this library does not need.</summary>
    private static bool IsHandler(AuthenticationScheme scheme, params string[] names)
    {
        for (var type = scheme.HandlerType; type is not null; type = type.BaseType)
        {
            if (names.Contains(type.Name))
                return true;
        }

        return false;
    }
}
