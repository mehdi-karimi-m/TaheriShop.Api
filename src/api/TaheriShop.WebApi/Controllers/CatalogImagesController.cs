using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Persistence.EF.Catalog;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
public sealed class CatalogImagesController(IdentityDataContext db, IConfiguration configuration, IWebHostEnvironment environment,
    IAuthorizationService authorization, TimeProvider clock) : ControllerBase
{
    private string DirectoryPath => Path.GetFullPath(configuration["Catalog:ImageStoragePath"] ?? Path.Combine(environment.ContentRootPath, "App_Data", "catalog-images"));
    [HttpPost("api/catalog/images")]
    [Authorize]
    [RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> Upload(IFormFile file, CancellationToken ct)
    {
        if (!(await authorization.AuthorizeAsync(User, UserPermissions.CreateProducts)).Succeeded &&
            !(await authorization.AuthorizeAsync(User, UserPermissions.EditProducts)).Succeeded) return Forbid();
        var maximum = configuration.GetValue<long>("Catalog:MaximumImageBytes", 10 * 1024 * 1024);
        if (file.Length < 12 || file.Length > maximum) return BadRequest(new { error = "InvalidProductImage" });
        await using var input = file.OpenReadStream();
        var header = new byte[12];
        await input.ReadExactlyAsync(header, ct);
        var contentType = header.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ? "image/png" :
            header[0] == 255 && header[1] == 216 && header[2] == 255 ? "image/jpeg" :
            header.AsSpan(0, 4).SequenceEqual("RIFF"u8) && header.AsSpan(8, 4).SequenceEqual("WEBP"u8) ? "image/webp" : null;
        if (contentType is null) return BadRequest(new { error = "InvalidProductImage" });
        var image = new CatalogImage { ContentType = contentType, Length = file.Length, CreatedAtUtc = clock.GetUtcNow().UtcDateTime };
        Directory.CreateDirectory(DirectoryPath);
        var path = Path.Combine(DirectoryPath, image.Id.ToString("N"));
        try
        {
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await output.WriteAsync(header, ct);
                await input.CopyToAsync(output, ct);
            }
            db.CatalogImages.Add(image); await db.SaveChangesAsync(ct);
        }
        catch { System.IO.File.Delete(path); throw; }
        return Ok(new { imageId = image.Id, url = $"/media/products/{image.Id:N}" });
    }
    [HttpGet("media/products/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var image = await db.CatalogImages.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct);
        if (image is null) return NotFound();
        var published = await (from link in db.ProductImages
                               join product in db.Products on link.ProductId equals product.Id
                               where link.ImageId == id && product.IsPublished
                               select link).AnyAsync(ct);
        if (!published && !(await authorization.AuthorizeAsync(User, UserPermissions.CreateProducts)).Succeeded &&
            !(await authorization.AuthorizeAsync(User, UserPermissions.EditProducts)).Succeeded &&
            !(await authorization.AuthorizeAsync(User, UserPermissions.ViewProducts)).Succeeded) return NotFound();
        var path = Path.Combine(DirectoryPath, id.ToString("N"));
        if (!System.IO.File.Exists(path)) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        Response.Headers.CacheControl = published ? "public, max-age=3600" : "private, no-store";
        return PhysicalFile(path, image.ContentType, enableRangeProcessing: true);
    }
}
