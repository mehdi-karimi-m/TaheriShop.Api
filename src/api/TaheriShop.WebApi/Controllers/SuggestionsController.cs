using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Route("api/suggestions")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SuggestionsController(IdentityDataContext db, IAuthorizationService authorization) : ControllerBase
{
    private async Task<bool> Can(string permission) => User.Identity?.IsAuthenticated == true && (await authorization.AuthorizeAsync(User, permission)).Succeeded;
    [HttpGet("{kind}")]
    public async Task<IActionResult> Get(string kind, [FromQuery] string? search, CancellationToken ct)
    {
        var term = search?.Trim() ?? "";
        if (term.Length > 200) return BadRequest();
        var permitted = kind switch
        {
            "products" => true,
            "staff-products" => await Can(UserPermissions.ViewProducts),
            "invoice-products" => await Can(UserPermissions.CreateInvoices),
            "pricing-products" or "pricing-customers" => await Can(UserPermissions.ManagePricing),
            "customers" => await Can(UserPermissions.ViewCustomerAccounts) || await Can(UserPermissions.ManageCustomers),
            "finance-customers" => await Can(UserPermissions.CreateInvoices) || await Can(UserPermissions.RecordPayments) || await Can(UserPermissions.CorrectTransactions) || await Can(UserPermissions.ManageReturns) || await Can(UserPermissions.ManageInstallments),
            "users" => User.IsInRole(UserRoles.SuperAdmin),
            _ => false
        };
        if (!permitted) return User.Identity?.IsAuthenticated == true ? Forbid() : Unauthorized();
        if (term.EnumerateRunes().Count() < 3) return Ok(Array.Empty<object>());
        if (kind.EndsWith("products", StringComparison.Ordinal))
        {
            var query = db.Products.AsNoTracking().Where(p => p.Name.Contains(term));
            if (kind == "products") query = query.Where(p => p.IsPublished);
            var rows = await query.OrderByDescending(p => p.Name.StartsWith(term)).ThenBy(p => p.Name).ThenBy(p => p.Id).Take(10)
                .Select(p => new { p.Id, p.Name, p.Slug }).ToArrayAsync(ct);
            return Ok(rows.Select(p => new { id = p.Id.ToString(), label = p.Name, detail = "", url = "/products/" + p.Id.ToString() + "/" + Uri.EscapeDataString(p.Slug) }));
        }
        var users = db.Users.AsNoTracking().Where(u => (u.FirstName + " " + u.LastName).Contains(term) || u.UserName!.Contains(term) || u.PhoneNumber!.Contains(term));
        if (kind == "users")
        {
            var rows = await users.OrderByDescending(u => u.FirstName.StartsWith(term) || u.UserName!.StartsWith(term)).ThenBy(u => u.LastName).ThenBy(u => u.Id).Take(10)
                .Select(u => new { u.Id, u.FirstName, u.LastName, u.UserName }).ToArrayAsync(ct);
            return Ok(rows.Select(u => new { id = u.Id.ToString(), label = u.FirstName + " " + u.LastName, detail = u.UserName }));
        }
        var customers = await (from c in db.Customers.AsNoTracking()
                               join u in users on c.UserId equals u.Id
                               orderby u.FirstName.StartsWith(term) descending, u.LastName, c.Id
                               select new { c.Id, u.FirstName, u.LastName, u.UserName }).Take(10).ToArrayAsync(ct);
        return Ok(customers.Select(c => new { id = c.Id.ToString(), label = c.FirstName + " " + c.LastName, detail = c.UserName }));
    }
}
