namespace TailoredApps.Demo.OpenApi.Catering;

/// <summary>Orders food for a group of guests.</summary>
public class OrderCatering
{
    /// <summary>The confirmation is sent here.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>The meals, at least one.</summary>
    public Meal[] Meals { get; set; } = [];

    /// <summary>Whether the food is delivered. Otherwise somebody picks it up.</summary>
    public bool Delivery { get; set; }

    /// <summary>Where to deliver. Needed with a delivery, and checked only then.</summary>
    public DeliveryAddress? Address { get; set; }

    /// <summary>Who picks the food up. Needed without a delivery.</summary>
    public string? PickedUpBy { get; set; }

    /// <summary>A note for the kitchen. Needed when one of the meals is special.</summary>
    public string? Note { get; set; }
}

/// <summary>One kind of meal.</summary>
public class Meal
{
    /// <summary>The name on the menu.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>How many.</summary>
    public int Portions { get; set; }

    /// <summary>Whether the kitchen has to prepare it separately.</summary>
    public bool Special { get; set; }

    /// <summary>What must not be in it. Needed for a special meal.</summary>
    public string? Allergens { get; set; }
}

/// <summary>An address for a delivery.</summary>
public class DeliveryAddress
{
    /// <summary>Street and number.</summary>
    public string Street { get; set; } = string.Empty;

    /// <summary>The country, two letters.</summary>
    public string Country { get; set; } = string.Empty;

    /// <summary>The state. Needed in the United States.</summary>
    public string? State { get; set; }
}

/// <summary>An accepted order.</summary>
/// <param name="Portions">All portions together.</param>
/// <param name="Delivery">Whether the food is delivered.</param>
public record CateringConfirmation(int Portions, bool Delivery);
