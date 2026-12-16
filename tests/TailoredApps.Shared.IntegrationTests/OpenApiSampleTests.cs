using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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
        Assert.Equal(["taxNumber", "workshops[0]"], error.RootElement.GetProperty("errors").EnumerateArray().Select(item => item.GetProperty("field").GetString()).Order());
    }

    [Fact]
    public async Task When_Rules_Have_Conditions_Should_Not_Say_In_The_Document_That_They_Always_Apply()
    {
        using var json = JsonDocument.Parse(await app.CreateClient().GetStringAsync("/openapi/v1.json"));
        var schemas = json.RootElement.GetProperty("components").GetProperty("schemas");
        string[] Required(string schema) => [.. schemas.GetProperty(schema).GetProperty("required").EnumerateArray().Select(name => name.GetString()!)];
        JsonElement Property(string schema, string name) => schemas.GetProperty(schema).GetProperty("properties").GetProperty(name);

        // A client that believed in more would refuse an order the server accepts.
        Assert.Equal(["email", "meals"], Required("OrderCatering"));     // not address, pickedUpBy, note
        Assert.Equal(["name", "portions"], Required("Meal"));            // not allergens
        Assert.Equal(["street", "country"], Required("DeliveryAddress")); // not state

        // What always applies is there, also next to a condition on the same property.
        Assert.Equal(60, Property("OrderCatering", "pickedUpBy").GetProperty("maxLength").GetInt32());
        Assert.Equal(200, Property("OrderCatering", "note").GetProperty("maxLength").GetInt32());
        Assert.False(Property("OrderCatering", "pickedUpBy").TryGetProperty("minLength", out _));
        Assert.False(Property("OrderCatering", "note").TryGetProperty("minLength", out _));
        Assert.False(Property("Meal", "allergens").TryGetProperty("minLength", out _));
        Assert.Equal(50, Property("Meal", "portions").GetProperty("maximum").GetInt32());
    }

    public static TheoryData<string, string[]> RefusedOrders => new()
    {
        { "{}", ["email", "meals", "pickedUpBy"] },
        { """{"email":"ada@demo.example","meals":null,"pickedUpBy":"Ada"}""", ["meals"] },
        { """{"email":"ada@demo.example","meals":[null],"pickedUpBy":"Ada"}""", ["meals[0]"] },
        { """{"email":"ada@demo.example","delivery":true,"meals":[{"name":"Soup","portions":2}]}""", ["address"] },
        {
            """
            {"email":"ada@demo.example","delivery":true,"address":{"street":"","country":"US"},
             "meals":[{"name":"Soup","portions":2},{"name":"Cake","portions":0,"special":true}]}
            """,
            ["address.state", "address.street", "meals[1].allergens", "meals[1].portions", "note"]
        },
    };

    [Theory]
    [MemberData(nameof(RefusedOrders))]
    public async Task When_An_Order_Is_Refused_Should_Name_The_Fields_As_The_Document_Does(string order, string[] fields)
    {
        var client = app.CreateClient();
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));

        var response = await client.PostAsync("/catering", new StringContent(order, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var named = error.RootElement.GetProperty("errors").EnumerateArray().Select(item => item.GetProperty("field").GetString()!).Distinct().Order(StringComparer.Ordinal).ToList();
        Assert.Equal(fields, named);
        Assert.All(named, field => Assert.True(IsInSchema(document.RootElement, "OrderCatering", field), $"The document has no {field}."));
        Assert.False(IsInSchema(document.RootElement, "OrderCatering", "Email"));   // the case counts, as it does in a form
    }

    [Theory]
    [InlineData("""{"email":"ada@demo.example","pickedUpBy":"Ada","meals":[{"name":"Soup","portions":2}]}""")]
    [InlineData("""{"email":"ada@demo.example","delivery":true,"address":{"street":"Main 1","country":"PL"},"meals":[{"name":"Soup","portions":2}]}""")]
    public async Task When_A_Condition_Does_Not_Apply_Should_Accept_An_Order_Without_The_Field(string order)
    {
        var response = await app.CreateClient().PostAsync("/catering", new StringContent(order, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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

    /// <summary>Follows a path such as <c>meals[1].portions</c> through the schemas, the way a form follows it through its groups.</summary>
    private static bool IsInSchema(JsonElement document, string schema, string path)
    {
        var schemas = document.GetProperty("components").GetProperty("schemas");
        var current = schemas.GetProperty(schema);
        foreach (var step in path.Replace("[", ".[", StringComparison.Ordinal).Split('.'))
        {
            JsonElement next;
            if (step.StartsWith('['))
            {
                if (!current.TryGetProperty("items", out next))
                    return false;
            }
            else if (!current.TryGetProperty("properties", out var properties) || !properties.TryGetProperty(step, out next))
            {
                return false;
            }

            current = Follow(next);
        }

        return true;

        // A nullable model is "null or a reference".
        JsonElement Follow(JsonElement element)
        {
            if (element.TryGetProperty("oneOf", out var choices))
                element = choices.EnumerateArray().Single(choice => choice.TryGetProperty("$ref", out _));
            return element.TryGetProperty("$ref", out var reference) ? schemas.GetProperty(reference.GetString()!.Split('/')[^1]) : element;
        }
    }
}
