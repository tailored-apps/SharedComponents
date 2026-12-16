using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace TailoredApps.Demo.IntegrationTests;

/// <summary>WebApi.OpenApi: the document the build of the sample service has written, and the pages that show it.</summary>
public class OpenApiDocumentTests(DemoApplication app) : IClassFixture<DemoApplication>
{
    [Fact]
    public async Task When_Reading_The_Document_Should_Find_The_Rules_Of_The_Validators()
    {
        using var document = JsonDocument.Parse(await app.CreateClient().GetStringAsync("/openapi/v1.json"));

        var order = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("CreateOrder");
        var email = order.GetProperty("properties").GetProperty("customerEmail");
        Assert.Equal("email", email.GetProperty("format").GetString());
        Assert.Equal(254, email.GetProperty("maxLength").GetInt32());
        Assert.Equal(1, order.GetProperty("properties").GetProperty("productIds").GetProperty("minItems").GetInt32());
    }

    [Fact]
    public async Task When_Reading_The_Document_Should_Not_Find_Development_Endpoints()
    {
        using var document = JsonDocument.Parse(await app.CreateClient().GetStringAsync("/openapi/v1.json"));

        var paths = document.RootElement.GetProperty("paths").EnumerateObject().Select(path => path.Name).ToList();
        Assert.Contains("/api/orders", paths);
        Assert.DoesNotContain(paths, path => path.StartsWith("/api/dev/", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/scalar/", "scalar.js")]
    [InlineData("/swagger/index.html", "swagger-ui")]
    public async Task When_Opening_A_Page_In_Development_Should_Show_It(string path, string content)
        => Assert.Contains(content, await app.CreateClient().GetStringAsync(path));

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/scalar/scalar.js")]
    [InlineData("/swagger/index.html")]
    public async Task When_In_Production_Should_Not_Serve_Any_Of_It(string path)
    {
        using var production = app.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Jwt:Key", "integration-test-signing-key-0123456789");
        });

        var response = await production.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
