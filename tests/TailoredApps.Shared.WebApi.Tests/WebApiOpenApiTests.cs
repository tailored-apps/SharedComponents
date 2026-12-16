#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TailoredApps.Shared.WebApi.OpenApi;
using TailoredApps.Shared.WebApi.OpenApi.Options;
using Xunit;

namespace TailoredApps.Shared.WebApi.Tests;

public sealed class WebApiOpenApiTests : IDisposable
{
    private const string DocumentUrl = "/openapi/v1.json";

    private readonly string contentRoot = Directory.CreateTempSubdirectory("tailored-openapi").FullName;

    public void Dispose() => Directory.Delete(contentRoot, recursive: true);

    [Theory]
    [InlineData("Development", null, null, null, true, true, true)]
    [InlineData("Production", null, null, null, false, false, false)]
    [InlineData("Staging", null, null, null, false, false, false)]
    [InlineData("Staging", true, null, null, true, true, true)]
    [InlineData("Staging", null, true, null, true, true, false)]
    [InlineData("Staging", null, null, true, true, false, true)]
    [InlineData("Development", null, false, null, true, false, true)]
    [InlineData("Development", null, false, false, true, false, false)]
    [InlineData("Development", false, null, null, false, false, false)]
    [InlineData("Development", false, true, true, false, false, false)]
    public async Task When_Configured_Should_Serve_Only_What_Is_Enabled(
        string environment, bool? enabled, bool? scalar, bool? swagger, bool document, bool scalarPage, bool swaggerPage)
    {
        WriteDocument("{}");
        var settings = new Dictionary<string, string?>
        {
            ["WebApiOpenApi:Enabled"] = enabled?.ToString(),
            ["WebApiOpenApi:Scalar:Enabled"] = scalar?.ToString(),
            ["WebApiOpenApi:Swagger:Enabled"] = swagger?.ToString(),
        }.Where(setting => setting.Value is not null).ToDictionary();

        await using var app = await StartAsync(environment, settings);
        var client = app.GetTestClient();

        Assert.Equal(document, await IsServedAsync(client, DocumentUrl));
        Assert.Equal(scalarPage, await IsServedAsync(client, "/scalar/"));
        Assert.Equal(swaggerPage, await IsServedAsync(client, "/swagger/index.html"));
    }

    [Fact]
    public async Task When_Paths_Are_Configured_Should_Serve_There()
    {
        File.WriteAllText(Path.Combine(contentRoot, "contract.json"), """{"from":"contract.json"}""");

        await using var app = await StartAsync("Development", configure: options =>
        {
            options.DocumentFile = "contract.json";
            options.DocumentPath = "/docs/shop.json";
            options.Scalar.Path = "/docs/scalar";
            options.Swagger.Path = "/docs/swagger";
        });
        var client = app.GetTestClient();

        Assert.Contains("contract.json", await client.GetStringAsync("/docs/shop.json"));
        Assert.True(await IsServedAsync(client, "/docs/scalar/"));
        Assert.True(await IsServedAsync(client, "/docs/swagger/index.html"));
        Assert.Contains("../../docs/shop.json", await client.GetStringAsync("/docs/swagger/index.js"));
        Assert.False(await IsServedAsync(client, DocumentUrl));
    }

    [Fact]
    public async Task When_File_Is_Written_Again_Should_Serve_The_New_One()
    {
        await using var app = await StartAsync("Development");
        var client = app.GetTestClient();

        var missing = await client.GetAsync(DocumentUrl);
        WriteDocument("""{"build":1}""");
        var first = await client.GetStringAsync(DocumentUrl);
        WriteDocument("""{"build":2}""");
        var second = await client.GetStringAsync(DocumentUrl);

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("Debug", await missing.Content.ReadAsStringAsync());
        Assert.Equal("""{"build":1}""", first);
        Assert.Equal("""{"build":2}""", second);
    }

    [Theory]
    [InlineData("openapi.json")]
    [InlineData("/")]
    [InlineData("")]
    public void When_Document_Path_Is_Not_An_Address_Should_Throw(string path)
    {
        var builder = WebApplication.CreateBuilder();

        Assert.Throws<ArgumentException>(() => builder.AddTailoredOpenApi(options => options.DocumentPath = path));
    }

    [Fact]
    public async Task When_Not_Registered_Should_Say_So()
    {
        await using var app = WebApplication.CreateBuilder().Build();

        var exception = Assert.Throws<InvalidOperationException>(() => app.MapTailoredOpenApi());

        Assert.Contains("AddTailoredOpenApi", exception.Message);
    }

    [Fact]
    public async Task When_Written_Should_Carry_Validation_Rules()
    {
        var document = await GenerateAsync();

        var person = Schema(document, "Person");
        Assert.Equal(["name"], Required(person));
        Assert.Equal(100, person.GetProperty("properties").GetProperty("name").GetProperty("maxLength").GetInt32());
        Assert.Equal("email", person.GetProperty("properties").GetProperty("email").GetProperty("format").GetString());
        Assert.Equal("3.1", document.GetProperty("openapi").GetString()![..3]);
    }

    [Fact]
    public async Task When_Written_Should_Describe_Numbers_As_Numbers()
    {
        var document = await GenerateAsync();

        var age = Schema(document, "Person").GetProperty("properties").GetProperty("age");
        Assert.Equal("integer", age.GetProperty("type").GetString());
        Assert.False(age.TryGetProperty("pattern", out _));
    }

    [Fact]
    public async Task When_Route_Parameter_Is_A_Number_Should_Not_Have_The_Pattern_Of_A_String()
    {
        var document = await GenerateAsync();

        var id = document.GetProperty("paths").GetProperty("/first/{id}/name").GetProperty("post").GetProperty("parameters")[0].GetProperty("schema");
        Assert.Equal("integer", id.GetProperty("type").GetString());
        Assert.False(id.TryGetProperty("pattern", out _));
    }

    [Fact]
    public async Task When_Property_May_Be_Left_Out_Of_The_Json_Should_Not_Be_Required()
    {
        var document = await GenerateAsync();

        Assert.Equal(["text"], Required(Schema(document, "Problem")));
    }

    [Fact]
    public async Task When_Written_Should_Give_Every_Operation_Its_Own_Id()
    {
        var document = await GenerateAsync();

        var ids = document.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject())
            .Select(operation => operation.Value.GetProperty("operationId").GetString())
            .ToList();
        Assert.Equal(ids.Distinct(), ids);
        Assert.Contains("addPerson", ids);          // WithName
        Assert.Contains("putPeopleById", ids);      // method and path
        Assert.Contains("rename", ids);             // controller action
        Assert.Contains("getFirstList", ids);       // the same action name in two controllers
        Assert.Contains("getSecondList", ids);
    }

    [Fact]
    public async Task When_Generated_Ids_Meet_Should_Stay_Different_And_Leave_Given_Names_Alone()
    {
        static string Ok() => "ok";
        var forward = await GenerateAsync(map: app =>
        {
            app.MapGet("/api/foo/bar", Ok);
            app.MapGet("/api/foo-bar", Ok);
            app.MapGet("/api/taken", Ok);
            app.MapGet("/other", Ok).WithName("getApiTaken");       // the name /api/taken would get
            app.MapGet("/another", Ok).WithName("rename");          // the name of a controller action
        });
        var backward = await GenerateAsync(map: app =>
        {
            app.MapGet("/api/foo-bar", Ok);
            app.MapGet("/api/foo/bar", Ok);
        });

        string? Id(JsonElement document, string path, string method = "get")
            => document.GetProperty("paths").GetProperty(path).GetProperty(method).GetProperty("operationId").GetString();
        Assert.Equal("getApiFooBar", Id(forward, "/api/foo-bar"));
        Assert.Equal("getApiFooBar2", Id(forward, "/api/foo/bar"));
        Assert.Equal("getApiFooBar2", Id(backward, "/api/foo/bar"));
        Assert.Equal("getApiTaken", Id(forward, "/other"));
        Assert.Equal("getApiTaken2", Id(forward, "/api/taken"));
        Assert.Equal("rename", Id(forward, "/another"));
        Assert.Equal("postFirstByIdName", Id(forward, "/first/{id}/name", "post"));
        Assert.DoesNotContain("tailored-id", forward.GetRawText());
    }

    [Fact]
    public async Task When_Body_Property_Is_Marked_Read_Only_Should_Leave_It_Out_Of_The_Request_Only()
    {
        var document = await GenerateAsync(map: app =>
        {
            app.MapPut("/unmarked/{id}", (int id, UnmarkedRequest request) => Results.Ok());
            app.MapPost("/audited", (AuditedRequest request) => Results.Ok());
        });

        // Only ever a request body, and the application says that it sets the id.
        Assert.Equal(["newName"], Properties(document, "RenameRequest"));
        // The same name as in the route says nothing: the endpoint can read both.
        Assert.Equal(["id", "city"], Properties(document, "UnmarkedRequest"));
        // Marked, and from elsewhere than the route; [ReadOnly(false)] is no mark.
        Assert.Equal(["note", "draft"], Properties(document, "AuditedRequest"));
        // Returned as well: the id in the response means something.
        Assert.Contains("id", Properties(document, "PersonDetails"));
        // The serializer refuses a body without it.
        Assert.Contains("id", Properties(document, "StrictRequest"));
    }

    [Fact]
    public async Task When_Query_Property_Is_Read_Only_Should_Leave_It_Out()
    {
        var document = await GenerateAsync();

        var names = document.GetProperty("paths").GetProperty("/first/list").GetProperty("get").GetProperty("parameters")
            .EnumerateArray().Select(parameter => parameter.GetProperty("name").GetString());
        Assert.Equal(["Page"], names);
    }

    [Fact]
    public async Task When_Bearer_Is_Used_Should_Mark_Protected_Operations()
    {
        var document = await GenerateAsync();

        var paths = document.GetProperty("paths");
        Assert.Equal("bearer", document.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer").GetProperty("scheme").GetString());
        Assert.True(paths.GetProperty("/people/{id}").GetProperty("put").TryGetProperty("security", out _));
        Assert.False(paths.GetProperty("/people").GetProperty("post").TryGetProperty("security", out _));
    }

    [Theory]
    [InlineData("BearerToken", false, true, false, true)]
    [InlineData("Cookies", false, false, false, true)]      // [Authorize] alone means the default scheme: cookies
    [InlineData("Either", false, true, false, true)]        // a scheme that forwards to one of the two
    [InlineData("Cookies", true, false, false, true)]       // the fallback policy, with the default scheme
    [InlineData("BearerToken", true, true, false, true)]
    public async Task When_There_Are_More_Schemes_Should_Mark_Only_What_Accepts_A_Token(
        string defaultScheme, bool fallback, bool byDefault, bool cookieOnly, bool bearerOnly)
    {
        static string Ok() => "ok";
        var document = await GenerateAsync(
            services: services =>
            {
                services.AddAuthentication(defaultScheme).AddCookie("Cookies")
                    .AddPolicyScheme("Either", null, options => options.ForwardDefaultSelector = _ => "BearerToken");
                if (fallback)
                    services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
                services.AddAuthorizationBuilder().AddPolicy("token", policy => policy.AddAuthenticationSchemes("BearerToken").RequireAuthenticatedUser());
            },
            map: app =>
            {
                app.MapGet("/default", Ok).RequireAuthorization();
                app.MapGet("/silent", Ok);
                app.MapGet("/cookie", Ok).RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = "Cookies" });
                app.MapGet("/both", Ok).RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = "Cookies,BearerToken" });
                app.MapGet("/policy", Ok).RequireAuthorization("token");
                app.MapGet("/open", Ok).RequireAuthorization().AllowAnonymous();
            });

        bool Marked(string path) => document.GetProperty("paths").GetProperty(path).GetProperty("get").TryGetProperty("security", out _);
        Assert.Equal(byDefault, Marked("/default"));
        Assert.Equal(fallback && byDefault, Marked("/silent"));
        Assert.Equal(cookieOnly, Marked("/cookie"));
        Assert.Equal(bearerOnly, Marked("/both"));
        Assert.Equal(bearerOnly, Marked("/policy"));
        Assert.False(Marked("/open"));
    }

    [Fact]
    public async Task When_Parts_Are_Switched_Off_Should_Leave_The_Document_As_AspNetCore_Writes_It()
    {
        var document = await GenerateAsync(options =>
        {
            options.Document.ValidationRules = false;
            options.Document.StrictNumbers = false;
            options.Document.OperationIds = false;
            options.Document.OmitServerValues = false;
            options.Document.BearerAuthentication = false;
            options.Document.Title = "People";
            options.Document.Version = "2.1";
        });

        var person = Schema(document, "Person");
        Assert.Empty(Required(person));
        Assert.Equal(JsonValueKind.Array, person.GetProperty("properties").GetProperty("age").GetProperty("type").ValueKind);
        Assert.Contains("id", Properties(document, "RenameRequest"));
        Assert.False(document.GetProperty("paths").GetProperty("/people/{id}").GetProperty("put").TryGetProperty("operationId", out _));
        Assert.False(document.GetProperty("components").TryGetProperty("securitySchemes", out _));
        Assert.Equal("People", document.GetProperty("info").GetProperty("title").GetString());
        Assert.Equal("2.1", document.GetProperty("info").GetProperty("version").GetString());
    }

    private static async Task<bool> IsServedAsync(HttpClient client, string path)
        => (await client.GetAsync(path)).StatusCode == HttpStatusCode.OK;

    private static JsonElement Schema(JsonElement document, string name) => document.GetProperty("components").GetProperty("schemas").GetProperty(name);

    private static IEnumerable<string> Properties(JsonElement document, string schema)
        => Schema(document, schema).GetProperty("properties").EnumerateObject().Select(property => property.Name);

    private static IEnumerable<string?> Required(JsonElement schema)
        => schema.TryGetProperty("required", out var required) ? required.EnumerateArray().Select(name => name.GetString()) : [];

    private void WriteDocument(string json)
    {
        Directory.CreateDirectory(Path.Combine(contentRoot, "openapi"));
        File.WriteAllText(Path.Combine(contentRoot, "openapi", "openapi.json"), json);
    }

    private async Task<WebApplication> StartAsync(
        string environment, Dictionary<string, string?>? settings = null, Action<WebApiOpenApiOptions>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment, ContentRootPath = contentRoot });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(settings ?? []);
        builder.AddTailoredOpenApi(configure);

        var app = builder.Build();
        app.MapTailoredOpenApi();
        await app.StartAsync();
        return app;
    }

    /// <summary>The document as the build would write it: here the application answers with it.</summary>
    private static async Task<JsonElement> GenerateAsync(
        Action<WebApiOpenApiOptions>? configure = null, Action<IServiceCollection>? services = null, Action<WebApplication>? map = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.AddTailoredOpenApi(configure);
        builder.Services.AddScoped<IValidator<Person>, PersonValidator>();
        builder.Services.AddAuthentication().AddBearerToken();
        builder.Services.AddAuthorization();
        builder.Services.AddControllers().AddApplicationPart(typeof(WebApiOpenApiTests).Assembly);
        services?.Invoke(builder.Services);

        await using var app = builder.Build();
        app.MapOpenApi("/generated/{documentName}.json").AllowAnonymous();
        app.MapControllers();
        app.MapPost("/people", (Person person) => Results.Ok()).WithName("addPerson");
        app.MapPut("/people/{id}", (int id, PersonDetails details) => details).RequireAuthorization();
        app.MapGet("/problem", () => new Problem(null, "text"));
        app.MapPut("/strict/{id}", (int id, StrictRequest request) => Results.Ok());
        map?.Invoke(app);
        await app.StartAsync();

        using var document = JsonDocument.Parse(await app.GetTestClient().GetStringAsync("/generated/v1.json"));
        return document.RootElement.Clone();
    }
}

public class Person
{
    public string Name { get; set; } = string.Empty;

    public string? Email { get; set; }

    public int Age { get; set; }
}

public class PersonValidator : AbstractValidator<Person>
{
    public PersonValidator()
    {
        RuleFor(person => person.Name).NotEmpty().MaximumLength(100);
        RuleFor(person => person.Email).EmailAddress();
    }
}

public record Problem([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Field, string Text);

public class PersonDetails
{
    [ReadOnly(true)]
    public int Id { get; set; }

    public string City { get; set; } = string.Empty;
}

public class StrictRequest
{
    [ReadOnly(true)]
    public required int Id { get; set; }

    public string City { get; set; } = string.Empty;
}

public class RenameRequest
{
    [ReadOnly(true)]
    public int Id { get; set; }

    public string NewName { get; set; } = string.Empty;
}

public class UnmarkedRequest
{
    public int Id { get; set; }

    public string City { get; set; } = string.Empty;
}

public class AuditedRequest
{
    [ReadOnly(true)]
    public string? UserName { get; set; }

    public string Note { get; set; } = string.Empty;

    [ReadOnly(false)]
    public bool Draft { get; set; }
}

public class PageQuery
{
    public int? Page { get; set; }

    public bool IsPaged => Page.HasValue;
}

[ApiController]
[Route("first")]
public class FirstController : ControllerBase
{
    [HttpGet("list")]
    public IActionResult List([FromQuery] PageQuery query) => Ok(query.Page);

    [HttpPost("{id:int}/name")]
    public IActionResult Rename([FromRoute] int id, [FromBody] RenameRequest request) => Ok(id + request.NewName);
}

[ApiController]
[Route("second")]
public class SecondController : ControllerBase
{
    [HttpGet("list")]
    public IActionResult List() => Ok();
}
