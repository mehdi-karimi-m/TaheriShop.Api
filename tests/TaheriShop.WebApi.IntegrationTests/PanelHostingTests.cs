using System.Net;

namespace TaheriShop.WebApi.IntegrationTests;

public sealed class PanelHostingTests
{
    [Theory]
    [InlineData("/panel")]
    [InlineData("/panel/")]
    [InlineData("/panel/login")]
    [InlineData("/panel/admin/users")]
    public async Task PanelDeepLinks_ServeSpaWithNoIndexAndNoStore(string path)
    {
        var root = CreateStaticRoot();
        try
        {
            using var factory = new AuthenticationFactory { StaticRoot = root };
            using var client = factory.NewClient();
            var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Synthetic panel fixture", await response.Content.ReadAsStringAsync());
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains("noindex", response.Headers.GetValues("X-Robots-Tag").Single());
            Assert.True(response.Headers.CacheControl?.NoStore);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Theory]
    [InlineData("/api/unknown-endpoint")]
    [InlineData("/public-unknown")]
    [InlineData("/panel/missing.js")]
    public async Task NonPanelAndMissingAssetRoutes_DoNotReturnSpa(string path)
    {
        var root = CreateStaticRoot();
        try
        {
            using var factory = new AuthenticationFactory { StaticRoot = root };
            using var client = factory.NewClient();

            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static string CreateStaticRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "taheri-panel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "panel"));
        File.WriteAllText(Path.Combine(root, "panel", "index.html"), "<!doctype html><title>Synthetic panel fixture</title>");
        return root;
    }
}
