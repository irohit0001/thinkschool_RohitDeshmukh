using Microsoft.AspNetCore.Http.HttpResults;
using RefactorGodMethodController.Services;

namespace RefactorGodMethodController.Endpoints;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/orders", async Task<Results<Created<OrderResponse>, ValidationProblem>> (
            CreateOrderRequest request,
            IOrderService orderService,
            CancellationToken ct) =>
        {
            var outcome = await orderService.CreateOrderAsync(request, ct);
            if (!outcome.IsValid || outcome.Order is null)
            {
                return TypedResults.ValidationProblem(
                    outcome.ValidationErrors ?? new Dictionary<string, string[]>
                    {
                        ["Order"] = ["Order request could not be processed."]
                    });
            }

            return TypedResults.Created($"/api/orders/{outcome.Order.OrderId}", outcome.Order);
        })
            .WithName("CreateOrder")
            .WithSummary("Create an order")
            .WithDescription("Validates, prices, and creates an order.")
            .Produces<OrderResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem();

        return app;
    }
}