using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.BearerToken;
using TailoredApps.Demo.OpenApi.Catering;
using TailoredApps.Demo.OpenApi.Guests;
using TailoredApps.Shared.ExceptionHandling.Interfaces;
using TailoredApps.Shared.ExceptionHandling.MinimalApi;
using TailoredApps.Shared.ExceptionHandling.WebApiCore.Middleware;
using TailoredApps.Shared.WebApi.OpenApi;

namespace TailoredApps.Demo.OpenApi;

/// <summary>The guest list of a conference: everything TailoredApps.Shared.WebApi.OpenApi does, in one project.</summary>
public class Program
{
    /// <summary>Starts the application - for its users, or for the build that writes the OpenAPI document.</summary>
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // 1. The library. Options come from the "WebApiOpenApi" section: appsettings.json has the title, and
        //    appsettings.Staging.json switches Scalar on for a test server.
        builder.AddTailoredOpenApi();

        // 2. Microsoft's own call. Made here, in the application, it adds the XML comments to the document.
        builder.Services.AddOpenApi();

        // 3. The validators. Registered in the container, their rules go into the schemas.
        builder.Services.AddValidatorsFromAssemblyContaining<Program>();

        // 4. Bearer authentication. The document describes the token, and the pages get a field for it.
        builder.Services.AddAuthentication().AddBearerToken();
        builder.Services.AddAuthorization();

        builder.Services.AddControllers();
        // The fields of an error are named as in the document, so that a form can show the error at its field.
        builder.Services.AddExceptionHandlingForMinimalApi<IExceptionHandlingProvider, JsonFieldNamesProvider>();
        builder.Services.AddSingleton<GuestList>();

        var app = builder.Build();

        // 5. The build runs this method too. Work that needs a real environment, here filling the list and in a
        //    real service the database migrations, is skipped then.
        if (!app.Environment.IsGeneratingOpenApiDocument())
            app.Services.GetRequiredService<GuestList>().AddSampleGuests();

        app.ConfigureExceptionHandler();   // a ValidationException becomes a 400 with one error per field
        app.UseDefaultFiles();
        app.UseStaticFiles();              // wwwroot/index.html: a form with the rules of the document
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapControllers();
        app.MapGuestEndpoints();
        app.MapCateringEndpoints();

        // 6. A development endpoint is mapped while the document is written, so it has to be left out explicitly.
        if (app.Environment.IsDevelopment())
        {
            app.MapPost("/dev/token", () => Results.SignIn(
                    new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "developer")], BearerTokenDefaults.AuthenticationScheme)),
                    authenticationScheme: BearerTokenDefaults.AuthenticationScheme))
                .ExcludeFromDescription();
        }

        // 7. /openapi/v1.json, /scalar and /swagger, where the options allow them.
        app.MapTailoredOpenApi();

        app.Run();
    }
}
