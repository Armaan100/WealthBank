using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WealthBank.Application.Abstractions;
using WealthBank.Domain.Entities;

namespace WealthBank.Api.Controllers;

/// <summary>APP-01/APP-02: the product catalog. Browsing is public - only the eligibility check needs a logged-in customer with a complete profile.</summary>
[ApiController]
[Route("api/products")]
public sealed class ProductsController(IApplicationService applicationService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetCatalog(CancellationToken cancellationToken)
    {
        var products = await applicationService.GetCatalogAsync(cancellationToken);
        return Ok(products.Select(ToResponse));
    }

    [HttpGet("{code}")]
    public async Task<IActionResult> GetDetail(string code, CancellationToken cancellationToken)
    {
        var product = await applicationService.GetProductDetailAsync(code, cancellationToken);
        if (product is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Product not found.");
        }

        return Ok(new
        {
            code = product.Code,
            name = product.Name,
            category = product.Category,
            description = product.Description,
            features = product.Features,
            requiredProductDocuments = product.RequiredProductDocuments,
            minAge = product.MinAge,
            maxAge = product.MaxAge,
            minAnnualIncome = product.MinAnnualIncome,
            requiresEmployment = product.RequiresEmployment,
            fields = product.Fields.Select(f => new { key = f.Key, label = f.Label, type = f.Type, required = f.Required }),
        });
    }

    /// <summary>APP-02. Requires login + a complete profile (enforced inside ApplicationService.CheckEligibilityAsync).</summary>
    [HttpGet("{code}/eligibility")]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> CheckEligibility(string code, CancellationToken cancellationToken)
    {
        var result = await applicationService.CheckEligibilityAsync(CurrentUserId, code, cancellationToken);
        return Ok(new { eligible = result.Eligible, reasons = result.Reasons });
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);

    private static object ToResponse(ProductSummary product) => new
    {
        code = product.Code,
        name = product.Name,
        category = product.Category,
        description = product.Description,
        features = product.Features,
        requiredProductDocuments = product.RequiredProductDocuments,
    };
}
