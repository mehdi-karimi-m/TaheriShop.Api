using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using TaheriShop.WebApi;

namespace TaheriShop.WebApi.IntegrationTests;

public sealed class HomeNetworkAccessTests
{
    [Theory]
    [InlineData("192.168.0.12", true)]
    [InlineData("192.168.0.255", true)]
    [InlineData("192.168.1.12", false)]
    [InlineData("203.0.113.1", false)]
    [InlineData("::ffff:192.168.0.12", true)]
    [InlineData("::1", true)]
    [InlineData("2001:db8::1", false)]
    public async Task Configured_host_allows_only_the_actual_connection_network(string source, bool allowed)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["HomeHosting:AllowedNetworks:0"] = "192.168.0.0/24", ["HomeHosting:AllowedNetworks:1"] = "::1/128" }).Build();
        var reached = false;
        var middleware = new HomeNetworkAccessMiddleware(_ => { reached = true; return Task.CompletedTask; }, config);
        var context = new DefaultHttpContext(); context.Response.Body = new MemoryStream();
        context.Connection.RemoteIpAddress = IPAddress.Parse(source);
        context.Request.Headers["X-Forwarded-For"] = "192.168.0.20";
        await middleware.InvokeAsync(context);
        Assert.Equal(allowed, reached); Assert.Equal(allowed ? 200 : 403, context.Response.StatusCode);
    }
    [Fact]
    public async Task Default_configuration_preserves_public_hosting_and_invalid_networks_fail_startup()
    {
        var reached = false;
        await new HomeNetworkAccessMiddleware(_ => { reached = true; return Task.CompletedTask; }, new ConfigurationBuilder().Build()).InvokeAsync(new DefaultHttpContext());
        Assert.True(reached);
        var invalid = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["HomeHosting:AllowedNetworks:0"] = "invalid" }).Build();
        Assert.Throws<FormatException>(() => new HomeNetworkAccessMiddleware(_ => Task.CompletedTask, invalid));
    }
}
