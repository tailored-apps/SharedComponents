using System.ComponentModel;

namespace TailoredApps.Demo.OpenApi.Guests;

/// <summary>Registers a guest for the conference.</summary>
public class RegisterGuest
{
    /// <summary>First and last name, as printed on the badge.</summary>
    public string FullName { get; set; } = string.Empty;

    /// <summary>The ticket is sent here.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Printed on the invitation: three letters, a dash and four digits.</summary>
    public string InvitationCode { get; set; } = string.Empty;

    /// <summary>How many people come, this guest included.</summary>
    public int Seats { get; set; }

    /// <summary>For a message on the day of the conference.</summary>
    public string? Phone { get; set; }

    /// <summary>The names of the chosen workshops.</summary>
    public string[] Workshops { get; set; } = [];

    /// <summary>Whether a company pays.</summary>
    public bool PaidByCompany { get; set; }

    /// <summary>The tax number for the invoice. Needed when a company pays.</summary>
    public string? TaxNumber { get; set; }
}

/// <summary>Changes the number of seats of a guest.</summary>
public class ChangeSeats
{
    /// <summary>
    /// The guest. The action copies it from the route, so a client does not send it: the mark leaves it out of the
    /// document.
    /// </summary>
    [ReadOnly(true)]
    public int GuestId { get; set; }

    /// <summary>The new number of seats.</summary>
    public int Seats { get; set; }
}

/// <summary>What to look for in the guest list.</summary>
public class GuestSearch
{
    /// <summary>A part of the name.</summary>
    public string? Name { get; set; }

    /// <summary>Guests with at least this many seats.</summary>
    public int? MinimumSeats { get; set; }

    /// <summary>Nothing can be bound to a read-only property, so the document does not list it as a parameter.</summary>
    public bool IsEmpty => Name is null && MinimumSeats is null;
}

/// <summary>A registered guest.</summary>
/// <param name="GuestId">The number of the registration. A response keeps it: here it tells the client something.</param>
/// <param name="FullName">First and last name.</param>
/// <param name="Email">Where the ticket was sent.</param>
/// <param name="Seats">How many people come.</param>
/// <param name="Workshops">The chosen workshops.</param>
public record Guest(int GuestId, string FullName, string Email, int Seats, string[] Workshops);
