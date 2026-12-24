using System.Net;

namespace TaheriShop.WebApi;

// Optional LAN restriction for the private home test host. Public deployments leave this unset.
public sealed class HomeNetworkAccessMiddleware
{
    private readonly RequestDelegate _next;
    private readonly System.Net.IPNetwork[] _networks;
    public HomeNetworkAccessMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _networks = (configuration.GetSection("HomeHosting:AllowedNetworks").Get<string[]>() ?? [])
            .Select(System.Net.IPNetwork.Parse).ToArray();
    }
    public async Task InvokeAsync(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address?.IsIPv4MappedToIPv6 == true) address = address.MapToIPv4();
        if (_networks.Length != 0 && (address is null || !_networks.Any(network => network.Contains(address))))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { error = "HomeNetworkOnly" });
            return;
        }
        await _next(context);
    }
}
