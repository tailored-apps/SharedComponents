using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using SampleProgram = TailoredApps.Demo.OpenApi.Program;

namespace TailoredApps.Demo.IntegrationTests;

/// <summary>The one-project sample of WebApi.OpenApi (samples/TailoredApps.Shared.Demo.OpenApi): what its README says.</summary>
public class OpenApiSampleTests(WebApplicationFactory<SampleProgram> app) : IClassFixture<WebApplicationFactory<SampleProgram>>
{
    [Theory]
    [InlineData("Development", true, true, true)]
    [InlineData("Staging", true, true, false)]      // appsettings.Staging.json: Scalar only
    [InlineData("Production", false, false, false)]
    public async Task When_Started_In_An_Environment_Should_Serve_What_Its_Configuration_Says(string environment, bool document, bool scalar, bool swagger)
    {
        using var started = app.WithWebHostBuilder(builder => builder.UseEnvironment(environment));
        var client = started.CreateClient();

        Assert.Equal(document, (await client.GetAsync("/openapi/v1.json")).IsSuccessStatusCode);
        Assert.Equal(scalar, (await client.GetAsync("/scalar/")).IsSuccessStatusCode);
        Assert.Equal(swagger, (await client.GetAsync("/swagger/index.html")).IsSuccessStatusCode);
    }

    [Fact]
    public async Task When_Reading_The_Document_Should_Find_Every_Feature()
    {
        using var json = JsonDocument.Parse(await app.CreateClient().GetStringAsync("/openapi/v1.json"));
        var schemas = json.RootElement.GetProperty("components").GetProperty("schemas");
        var paths = json.RootElement.GetProperty("paths");
        var registration = schemas.GetProperty("RegisterGuest");
        var fields = registration.GetProperty("properties");

        // The rules of RegisterGuestValidator, and the XML comments of RegisterGuest.
        Assert.Equal(["fullName", "email", "invitationCode", "seats", "workshops"], registration.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal(60, fields.GetProperty("fullName").GetProperty("maxLength").GetInt32());
        Assert.Equal("email", fields.GetProperty("email").GetProperty("format").GetString());
        Assert.Equal("^[A-Z]{3}-[0-9]{4}$", fields.GetProperty("invitationCode").GetProperty("pattern").GetString());
        Assert.Equal(5, fields.GetProperty("seats").GetProperty("maximum").GetInt32());
        Assert.Equal("The ticket is sent here.", fields.GetProperty("email").GetProperty("description").GetString());

        // The names of the operations, the token, and what is left out.
        Assert.Equal("registerGuest", paths.GetProperty("/guests").GetProperty("post").GetProperty("operationId").GetString());
        Assert.Equal("getGuestsByGuestId", paths.GetProperty("/guests/{guestId}").GetProperty("get").GetProperty("operationId").GetString());
        Assert.Equal("changeSeats", paths.GetProperty("/guests/{guestId}/seats").GetProperty("put").GetProperty("operationId").GetString());
        Assert.True(paths.GetProperty("/guests/{guestId}").GetProperty("delete").TryGetProperty("security", out _));
        Assert.Equal(["seats"], schemas.GetProperty("ChangeSeats").GetProperty("properties").EnumerateObject().Select(property => property.Name));
        Assert.DoesNotContain(paths.EnumerateObject(), path => path.Name.StartsWith("/dev", StringComparison.Ordinal));
    }

    [Fact]
    public async Task When_Rules_Are_Not_In_The_Document_Should_Still_Be_Checked_By_The_Server()
    {
        var response = await app.CreateClient().PostAsJsonAsync("/guests", new
        {
            fullName = "Ada Example", email = "ada@demo.example", invitationCode = "ABC-1234", seats = 1,
            workshops = new[] { "Knitting" }, paidByCompany = true,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(["TaxNumber", "Workshops[0]"], error.RootElement.GetProperty("errors").EnumerateArray().Select(item => item.GetProperty("field").GetString()).Order());
    }

    [Fact]
    public async Task When_Changing_Seats_Should_Take_The_Guest_From_The_Route()
    {
        var client = app.CreateClient();

        var changed = await client.PutAsJsonAsync("/guests/1/seats", new { seats = 4 });
        var refused = await client.PutAsJsonAsync("/guests/1/seats", new { seats = 9 });

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Contains("\"guestId\":1", await changed.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [Fact]
    public async Task When_Removing_A_Guest_Should_Need_The_Token()
    {
        var client = app.CreateClient();

        var anonymous = await client.DeleteAsync("/guests/2");
        using var token = JsonDocument.Parse(await (await client.PostAsync("/dev/token", null)).Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.RootElement.GetProperty("accessToken").GetString());
        var removed = await client.DeleteAsync("/guests/2");

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }
}
