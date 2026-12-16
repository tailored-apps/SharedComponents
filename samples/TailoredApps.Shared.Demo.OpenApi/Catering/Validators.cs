using FluentValidation;

namespace TailoredApps.Demo.OpenApi.Catering;

/// <summary>
/// Rules with conditions, on the command and on the models inside it. A condition is code, so a schema cannot express it:
/// the document has the rules that always apply, and never says that a field is required when it only sometimes is. The
/// server checks the rest and names the field the way the document does.
/// </summary>
public class OrderCateringValidator : AbstractValidator<OrderCatering>
{
    /// <summary>Defines the rules.</summary>
    public OrderCateringValidator(IValidator<Meal> meal, IValidator<DeliveryAddress> address)
    {
        // Always: in the document.
        RuleFor(order => order.Email).NotEmpty().EmailAddress();
        RuleFor(order => order.Meals).NotEmpty();
        RuleForEach(order => order.Meals).NotNull().SetValidator(meal);

        // A condition around several rules: on the server only.
        When(order => order.Delivery, () =>
        {
            RuleFor(order => order.Address).NotNull();
            RuleFor(order => order.Address!).SetValidator(address);
        });

        // A condition at the end of a chain is one for the whole chain, so a rule that always applies has a chain of its own.
        RuleFor(order => order.PickedUpBy).MaximumLength(60);
        RuleFor(order => order.PickedUpBy).NotEmpty().Unless(order => order.Delivery);

        // Or the condition says that it is for the rule before it alone.
        RuleFor(order => order.Note)
            .MaximumLength(200)
            .NotEmpty().When(HasSpecialMeal, ApplyConditionTo.CurrentValidator);
    }

    // A condition runs even when another rule has failed, so it has to live with what a client can send: "meals": null, or [null].
    private static bool HasSpecialMeal(OrderCatering order) => order.Meals?.Any(meal => meal?.Special == true) == true;
}

/// <summary>The rules of a meal.</summary>
public class MealValidator : AbstractValidator<Meal>
{
    /// <summary>Defines the rules.</summary>
    public MealValidator()
    {
        RuleFor(meal => meal.Name).NotEmpty().MaximumLength(40);
        RuleFor(meal => meal.Portions).NotEmpty().InclusiveBetween(1, 50);
        RuleFor(meal => meal.Allergens).NotEmpty().When(meal => meal.Special);
    }
}

/// <summary>The rules of an address. Used only with a delivery, but the rules themselves have no condition.</summary>
public class DeliveryAddressValidator : AbstractValidator<DeliveryAddress>
{
    /// <summary>Defines the rules.</summary>
    public DeliveryAddressValidator()
    {
        RuleFor(address => address.Street).NotEmpty().MaximumLength(80);
        RuleFor(address => address.Country).NotEmpty().Matches("^[A-Z]{2}$");
        RuleFor(address => address.State).NotEmpty().When(address => address.Country == "US");
    }
}
