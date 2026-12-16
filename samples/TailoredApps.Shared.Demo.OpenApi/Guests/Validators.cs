using FluentValidation;

namespace TailoredApps.Demo.OpenApi.Guests;

/// <summary>
/// The only place with the rules of a registration. The first group is in the OpenAPI document, so a page or a
/// generated client can check it before the request; the second one cannot be expressed in a schema and is checked
/// here alone.
/// </summary>
public class RegisterGuestValidator : AbstractValidator<RegisterGuest>
{
    /// <summary>Defines the rules.</summary>
    public RegisterGuestValidator()
    {
        // In the document.
        RuleFor(guest => guest.FullName).NotEmpty().MaximumLength(60);            // required, minLength, maxLength
        RuleFor(guest => guest.Email).NotEmpty().EmailAddress();                  // required, format
        RuleFor(guest => guest.InvitationCode).NotEmpty().Matches("^[A-Z]{3}-[0-9]{4}$");   // required, pattern
        RuleFor(guest => guest.Seats).NotEmpty().InclusiveBetween(1, 5);          // required, minimum, maximum
        RuleFor(guest => guest.Phone).Length(9, 15);                              // minLength, maxLength
        RuleFor(guest => guest.Workshops).NotEmpty();                             // required, minItems

        // On the server only: a condition, and a check in code.
        RuleFor(guest => guest.TaxNumber).NotEmpty().When(guest => guest.PaidByCompany);
        RuleForEach(guest => guest.Workshops)
            .Must(workshop => GuestList.Workshops.Contains(workshop, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"The workshops are {string.Join(", ", GuestList.Workshops)}.");
    }
}

/// <summary>The rules of a change of seats.</summary>
public class ChangeSeatsValidator : AbstractValidator<ChangeSeats>
{
    /// <summary>Defines the rules.</summary>
    public ChangeSeatsValidator() => RuleFor(change => change.Seats).NotEmpty().InclusiveBetween(1, 5);
}
