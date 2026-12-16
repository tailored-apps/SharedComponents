using TailoredApps.Shared.ExceptionHandling.MinimalApi;
using TailoredApps.Shared.ExceptionHandling.Model;

namespace TailoredApps.Demo.OpenApi.Catering;

/// <summary>A command with rules that depend on its other fields: see <see cref="OrderCateringValidator"/>.</summary>
public static class CateringEndpoints
{
    /// <summary>Maps the endpoint.</summary>
    public static IEndpointRouteBuilder MapCateringEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/catering", Order)
            .WithTags("Catering")
            .WithValidation<OrderCatering>()
            .WithName("orderCatering")
            .Produces<CateringConfirmation>()
            .Produces<ExceptionHandlingResultModel>(StatusCodes.Status400BadRequest);

        return app;
    }

    /// <summary>Orders food for a group of guests.</summary>
    public static IResult Order(OrderCatering order)
        => Results.Ok(new CateringConfirmation(order.Meals.Sum(meal => meal.Portions), order.Delivery));
}
