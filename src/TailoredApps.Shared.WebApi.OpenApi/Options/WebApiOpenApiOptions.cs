namespace TailoredApps.Shared.WebApi.OpenApi.Options;

/// <summary>
/// Configuration of the OpenAPI document and of the pages that show it. Bind it from the <c>WebApiOpenApi</c>
/// configuration section and/or set it in code.
/// </summary>
public class WebApiOpenApiOptions
{
    /// <summary>
    /// Whether the document and its pages are served. <c>null</c> (default) means: in the Development environment only.
    /// <c>true</c> serves them in every environment the setting applies to, <c>false</c> in none, whatever
    /// <see cref="Scalar"/> and <see cref="Swagger"/> say.
    /// </summary>
    public bool? Enabled { get; set; }

    /// <summary>The address the document is served at. Default <c>/openapi/v1.json</c>.</summary>
    public string DocumentPath { get; set; } = "/openapi/v1.json";

    /// <summary>
    /// The file that is served: the one the build has written. A relative path is looked up in the content root, then
    /// next to the application's assemblies. Default <c>openapi/openapi.json</c>.
    /// </summary>
    public string DocumentFile { get; set; } = "openapi/openapi.json";

    /// <summary>The Scalar page, at <c>/scalar</c> by default.</summary>
    public ApiReferencePageSettings Scalar { get; set; } = new ApiReferencePageSettings { Path = "/scalar" };

    /// <summary>The Swagger UI page, at <c>/swagger</c> by default.</summary>
    public ApiReferencePageSettings Swagger { get; set; } = new ApiReferencePageSettings { Path = "/swagger" };

    /// <summary>What the build writes into the document.</summary>
    public OpenApiDocumentSettings Document { get; set; } = new OpenApiDocumentSettings();
}

/// <summary>One page that shows the OpenAPI document.</summary>
public class ApiReferencePageSettings
{
    /// <summary>
    /// Whether the page is served. <c>null</c> (default) follows <see cref="WebApiOpenApiOptions.Enabled"/>. <c>true</c>
    /// serves this page, and the document it needs, outside Development as well.
    /// </summary>
    public bool? Enabled { get; set; }

    /// <summary>The address of the page.</summary>
    public string Path { get; set; } = string.Empty;
}

/// <summary>
/// Content of the OpenAPI document. These settings are used when the document is written, so a change is visible after
/// the next build.
/// </summary>
public class OpenApiDocumentSettings
{
    /// <summary>The title of the API. <c>null</c> (default) uses the name of the application.</summary>
    public string? Title { get; set; }

    /// <summary>The version of the API contract. Default <c>1.0.0</c>.</summary>
    public string Version { get; set; } = "1.0.0";

    /// <summary>The description of the API, Markdown allowed.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// Puts the rules of the registered FluentValidation validators into the schemas (<c>required</c>,
    /// <c>maxLength</c>, <c>format</c>, ...). Rules that a schema cannot express, such as <c>Must</c>, and rules with
    /// a condition are left out. Default <c>true</c>.
    /// </summary>
    public bool ValidationRules { get; set; } = true;

    /// <summary>
    /// Describes numbers as numbers only. ASP.NET Core also accepts them as strings and says so in the schema, which
    /// gives generated clients the type <c>number | string</c>. Default <c>true</c>.
    /// </summary>
    public bool StrictNumbers { get; set; } = true;

    /// <summary>
    /// Gives every operation without a name an <c>operationId</c>, the name of the method in generated clients: the
    /// name of the controller action, or the HTTP method and the path. Default <c>true</c>.
    /// </summary>
    public bool OperationIds { get; set; } = true;

    /// <summary>
    /// Leaves out what a client cannot or does not have to send: read-only properties of a query object, and
    /// properties of a request body marked with <see cref="System.ComponentModel.ReadOnlyAttribute"/>
    /// (<c>[ReadOnly(true)]</c>), which the action sets itself, for example from the route. Default <c>true</c>.
    /// </summary>
    public bool OmitServerValues { get; set; } = true;

    /// <summary>
    /// Describes the bearer token and the operations that need it, when the application uses bearer authentication.
    /// Default <c>true</c>.
    /// </summary>
    public bool BearerAuthentication { get; set; } = true;
}
