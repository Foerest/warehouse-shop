using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using WarehouseShop.Api.Auth;
using WarehouseShop.Application.Common;
using WarehouseShop.Application.Warehouses;

namespace WarehouseShop.Api.Endpoints;

public static class WarehouseEndpoints
{
    public static void MapWarehouseEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/warehouses").WithTags("Warehouses");

        group.MapGet("/", async (
                [FromQuery] int? pageSize,
                [FromQuery] string? continuationToken,
                IQueryHandler<GetWarehousesPageQuery, ContinuationPage<WarehouseSummaryDto>> handler,
                CancellationToken cancellationToken) =>
            {
                ContinuationPage<WarehouseSummaryDto> page = await handler
                    .HandleAsync(new GetWarehousesPageQuery(pageSize ?? 10, continuationToken), cancellationToken)
                    .ConfigureAwait(false);
                return Results.Ok(page);
            })
            .WithName("GetWarehouses")
            .Produces<ContinuationPage<WarehouseSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/{id}", async (
                string id,
                HttpContext httpContext,
                IQueryHandler<GetWarehouseByIdQuery, WarehouseDetailDto> handler,
                CancellationToken cancellationToken) =>
            {
                WarehouseDetailDto detail = await handler
                    .HandleAsync(new GetWarehouseByIdQuery(id), cancellationToken)
                    .ConfigureAwait(false);

                if (!string.IsNullOrWhiteSpace(detail.ETag))
                {
                    httpContext.Response.Headers.ETag = detail.ETag;
                }

                return Results.Ok(detail);
            })
            .WithName("GetWarehouseById")
            .Produces<WarehouseDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{id}/purchases", async (
                string id,
                [FromBody] BuyWarehouseVehiclesRequest request,
                ClaimsPrincipal user,
                HttpContext httpContext,
                ICommandHandler<BuyWarehouseVehiclesCommand, PurchaseReceiptDto> handler,
                CancellationToken cancellationToken) =>
            {
                string expectedETag = httpContext.Request.Headers.IfMatch.FirstOrDefault()
                    ?? request.ExpectedETag
                    ?? string.Empty;

                PurchaseReceiptDto receipt = await handler
                    .HandleAsync(
                        new BuyWarehouseVehiclesCommand(
                            WarehouseId: id,
                            BuyerId: user.GetSubject(),
                            ExpectedETag: expectedETag,
                            VehicleIds: request.VehicleIds),
                        cancellationToken)
                    .ConfigureAwait(false);

                if (!string.IsNullOrWhiteSpace(receipt.NewETag))
                {
                    httpContext.Response.Headers.ETag = receipt.NewETag;
                }

                return Results.Ok(receipt);
            })
            .WithName("BuyWarehouseVehicles")
            .RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .Produces<PurchaseReceiptDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        app.MapGet("/api/v1/purchases/me", async (
                ClaimsPrincipal user,
                IQueryHandler<GetMyPurchasesQuery, IReadOnlyList<MyPurchaseDto>> handler,
                CancellationToken cancellationToken) =>
            {
                IReadOnlyList<MyPurchaseDto> purchases = await handler
                    .HandleAsync(new GetMyPurchasesQuery(user.GetSubject()), cancellationToken)
                    .ConfigureAwait(false);
                return Results.Ok(purchases);
            })
            .WithTags("Purchases")
            .WithName("GetMyPurchases")
            .RequireAuthorization()
            .Produces<IReadOnlyList<MyPurchaseDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }
}

public sealed record BuyWarehouseVehiclesRequest(
    IReadOnlyCollection<int> VehicleIds,
    string? ExpectedETag = null);
