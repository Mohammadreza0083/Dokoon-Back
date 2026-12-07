using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.OpenApi;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Application.Panel;
using Dokoon.Modules.Catalog.Application.Photos;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Catalog.Endpoints;

internal static class MenuEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var panel = PanelEndpoints.PanelGroup(v1);
        panel.MapGet("/menu", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetPanelMenuQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Read the manager's menu").Produces<PanelMenuDto>().WithStandardErrors()
            .ExemptFromPaging("A restaurant menu has at most 50 categories and 500 foods.");

        panel.MapPost("/categories", async (CategoryInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new CreateCategoryCommand(AccessClaims.UserIdOf(user), body), ct))
                    .ToHttpResult(category => TypedResults.Created($"/v1/r/categories/{category.Id}", category)))
            .WithSummary("Add a category to the manager's menu").Produces<PanelCategoryDto>(StatusCodes.Status201Created)
            .WithStandardErrors().ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        panel.MapPatch("/categories/{id:guid}", async (Guid id, CategoryInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new RenameCategoryCommand(AccessClaims.UserIdOf(user), id, body), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Rename a category in the manager's menu").Produces<PanelCategoryDto>().WithStandardErrors()
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        panel.MapDelete("/categories/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new DeleteCategoryCommand(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.NoContent))
            .WithSummary("Delete an empty category").Produces(StatusCodes.Status204NoContent).WithStandardErrors()
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        panel.MapPost("/foods", async (MenuFoodInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new CreateFoodCommand(AccessClaims.UserIdOf(user), body), ct))
                    .ToHttpResult(food => TypedResults.Created($"/v1/r/foods/{food.Id}", food)))
            .WithSummary("Add a food to the manager's menu").Produces<PanelFoodDto>(StatusCodes.Status201Created)
            .WithStandardErrors().ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        panel.MapPut("/foods/{id:guid}", async (Guid id, MenuFoodInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new UpdateFoodCommand(AccessClaims.UserIdOf(user), id, body), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Replace a food in the manager's menu").Produces<PanelFoodDto>().WithStandardErrors()
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        panel.MapPatch("/foods/{id:guid}", async (Guid id, MenuFoodPatch body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new PatchFoodCommand(AccessClaims.UserIdOf(user), id, body), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Set food availability or end a discount").Produces<PanelFoodDto>().WithStandardErrors()
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        panel.MapDelete("/foods/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new DeleteFoodCommand(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.NoContent))
            .WithSummary("Remove a food from the manager's menu").Produces(StatusCodes.Status204NoContent).WithStandardErrors()
            .ProducesProblem(StatusCodes.Status404NotFound);

        panel.MapPut("/foods/{id:guid}/photo", async (Guid id, SubmitPhotoInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SubmitFoodPhotoCommand(AccessClaims.UserIdOf(user), id, body.UploadId), ct))
                    .ToHttpResult(() => TypedResults.StatusCode(StatusCodes.Status202Accepted)))
            .WithSummary("Submit a food photo for review").Produces(StatusCodes.Status202Accepted).WithStandardErrors()
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    internal sealed record SubmitPhotoInput(Guid? UploadId);
}
