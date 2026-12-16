using System.Collections.Concurrent;

namespace TailoredApps.Demo.OpenApi.Guests;

/// <summary>The guests, in memory.</summary>
public class GuestList
{
    private readonly ConcurrentDictionary<int, Guest> guests = new();
    private int lastId;

    /// <summary>The workshops of the conference.</summary>
    public static IReadOnlyList<string> Workshops { get; } = ["OpenAPI", "Validation", "Testing"];

    /// <summary>All guests, in the order of registration.</summary>
    public IEnumerable<Guest> All => guests.Values.OrderBy(guest => guest.GuestId);

    /// <summary>Adds two guests to start with.</summary>
    public void AddSampleGuests()
    {
        Add(new RegisterGuest { FullName = "Ada Example", Email = "ada@demo.example", Seats = 2, Workshops = ["OpenAPI"] });
        Add(new RegisterGuest { FullName = "Jan Example", Email = "jan@demo.example", Seats = 1, Workshops = ["Testing"] });
    }

    /// <summary>Registers a guest.</summary>
    public Guest Add(RegisterGuest registration)
    {
        var guest = new Guest(Interlocked.Increment(ref lastId), registration.FullName, registration.Email, registration.Seats, registration.Workshops);
        return guests[guest.GuestId] = guest;
    }

    /// <summary>Finds a guest, or <c>null</c>.</summary>
    public Guest? Find(int guestId) => guests.GetValueOrDefault(guestId);

    /// <summary>Changes the seats of a guest; <c>null</c> when there is no such guest.</summary>
    public Guest? ChangeSeats(ChangeSeats change)
        => Find(change.GuestId) is { } guest ? guests[guest.GuestId] = guest with { Seats = change.Seats } : null;

    /// <summary>Removes a guest.</summary>
    public bool Remove(int guestId) => guests.TryRemove(guestId, out _);
}
