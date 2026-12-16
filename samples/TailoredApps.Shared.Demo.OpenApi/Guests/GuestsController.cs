using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using TailoredApps.Shared.ExceptionHandling.Model;

namespace TailoredApps.Demo.OpenApi.Guests;

/// <summary>Controllers: the name of the action is the <c>operationId</c>.</summary>
[ApiController]
[Route("guests")]
public class GuestsController(GuestList list) : ControllerBase
{
    /// <summary>Searches the guest list.</summary>
    [HttpGet]
    [ProducesResponseType<IEnumerable<Guest>>(StatusCodes.Status200OK)]
    public IActionResult SearchGuests([FromQuery] GuestSearch search)
        => Ok(search.IsEmpty
            ? list.All
            : list.All.Where(guest =>
                (search.Name is null || guest.FullName.Contains(search.Name, StringComparison.OrdinalIgnoreCase))
                && (search.MinimumSeats is null || guest.Seats >= search.MinimumSeats)));

    /// <summary>Changes the number of seats of a guest.</summary>
    [HttpPut("{guestId:int}/seats")]
    [ProducesResponseType<Guest>(StatusCodes.Status200OK)]
    [ProducesResponseType<ExceptionHandlingResultModel>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ChangeSeats(
        [FromRoute] int guestId, [FromBody] ChangeSeats change, [FromServices] IValidator<ChangeSeats> validator, CancellationToken cancellationToken)
    {
        change.GuestId = guestId;
        await validator.ValidateAndThrowAsync(change, cancellationToken);
        return list.ChangeSeats(change) is { } guest ? Ok(guest) : NotFound();
    }
}
