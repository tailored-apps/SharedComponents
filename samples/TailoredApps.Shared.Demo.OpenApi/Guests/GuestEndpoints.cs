using TailoredApps.Shared.ExceptionHandling.MinimalApi;
using TailoredApps.Shared.ExceptionHandling.Model;

namespace TailoredApps.Demo.OpenApi.Guests;

/// <summary>
/// Minimal APIs. An endpoint gets its <c>operationId</c> from <c>WithName</c>, or from the method and the path. The
/// handlers are public methods, because only those have their XML comments in the document.
/// </summary>
public static class GuestEndpoints
{
    /// <summary>Maps the endpoints.</summary>
    public static IEndpointRouteBuilder MapGuestEndpoints(this IEndpointRouteBuilder app)
    {
        var guests = app.MapGroup("/guests").WithTags("Guests");

        // Named here, so the operationId is "registerGuest".
        guests.MapPost("/", Register)
            .WithValidation<RegisterGuest>()
            .WithName("registerGuest")
            .Produces<Guest>(StatusCodes.Status201Created)
            .Produces<ExceptionHandlingResultModel>(StatusCodes.Status400BadRequest);

        // Not named: method and path, "getGuestsByGuestId".
        guests.MapGet("/{guestId:int}", Find)
            .Produces<Guest>()
            .Produces(StatusCodes.Status404NotFound);

        // Protected: the document says that this one needs the token.
        guests.MapDelete("/{guestId:int}", Remove)
            .RequireAuthorization()
            .WithName("removeGuest")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    /// <summary>Registers a guest.</summary>
    /// <remarks>The body is validated before this method runs, with the rules the document shows and the ones it cannot show.</remarks>
    public static IResult Register(RegisterGuest registration, GuestList list)
    {
        var guest = list.Add(registration);
        return Results.Created($"/guests/{guest.GuestId}", guest);
    }

    /// <summary>Finds a guest by the number of the registration.</summary>
    public static IResult Find(int guestId, GuestList list) => list.Find(guestId) is { } guest ? Results.Ok(guest) : Results.NotFound();

    /// <summary>Removes a guest. Needs a token.</summary>
    public static IResult Remove(int guestId, GuestList list) => list.Remove(guestId) ? Results.NoContent() : Results.NotFound();
}
