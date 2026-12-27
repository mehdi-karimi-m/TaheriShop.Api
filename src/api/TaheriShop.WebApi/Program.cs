using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TaheriShop.Infrastructure.Identity;
using TaheriShop.Infrastructure.Identity.Captcha;
using TaheriShop.Infrastructure.Identity.Sms;
using TaheriShop.WebApi;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
    .AddJsonOptions(options => options.JsonSerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString);
builder.Services.AddTaheriIdentity(builder.Configuration);
var protection = builder.Services.AddDataProtection().SetApplicationName("TaheriShop");
if (builder.Configuration["DataProtection:KeyRingPath"] is { Length: > 0 } keyRing)
    protection.PersistKeysToFileSystem(new DirectoryInfo(keyRing));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("authentication", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("Authentication:RequestsPerMinute", 30),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

var app = builder.Build();
if (args.Contains("--bootstrap-admin", StringComparer.Ordinal))
{
    await AdminBootstrap.CreateAsync(app.Services, app.Configuration);
    return;
}
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    context.Response.StatusCode = error is SmsDeliveryException or CaptchaUnavailableException
        ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { error = context.Response.StatusCode == 503 ? "VerificationServiceUnavailable" : "UnexpectedError" });
}));
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.UseMiddleware<HomeNetworkAccessMiddleware>();
app.UseHttpsRedirection();
app.UseWhen(context => context.Request.Path.StartsWithSegments("/panel"), panel =>
    panel.Use(async (context, next) =>
    {
        context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        context.Response.Headers.CacheControl = "no-store";
        await next(context);
    }));
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "Running" }));
// Only panel routes fall back to the SPA; unknown API and public routes retain HTTP 404.
app.MapFallbackToFile("/panel/{*path:nonfile}", "panel/index.html");
app.Run();

public partial class Program;
