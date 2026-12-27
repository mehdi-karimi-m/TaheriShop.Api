using System.Net;
using System.Xml.Linq;

namespace TaheriShop.WebApi.IntegrationTests;

public sealed class PublicInformationTests
{
    [Theory]
    [InlineData("/about", "درباره ما", "محمد باقر طاهری")]
    [InlineData("/contact", "تماس با ما", "09123778621")]
    [InlineData("/perfume-guide", "عطر و ادکلن", "نکاتی که در انتخاب عطر بهتر است در نظر بگیرید")]
    [InlineData("/terms", "قوانین و مقررات", "اطلاعات محصولات و کاربران:")]
    public async Task Information_is_public_server_rendered_and_has_canonical_metadata(string path, string title, string content)
    {
        using var factory = new AuthenticationFactory();
        using var client = factory.NewClient();
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("<html lang=\"fa\" dir=\"rtl\">", html);
        Assert.Contains($"<h1>{title}</h1>", html);
        Assert.Contains(content, html);
        Assert.Contains($"href=\"https://taherishop.com{path}\"", html);
        Assert.Contains("name=\"description\"", html);
        Assert.DoesNotContain("__VIEWSTATE", html);
        if (path == "/contact")
        {
            Assert.Contains("href=\"tel:09123778621\"", html);
            Assert.Contains("href=\"mailto:info@taherishop.com\"", html);
            Assert.DoesNotContain("<form", html);
        }
    }

    [Theory]
    [InlineData("/aboutus.aspx", "/about")]
    [InlineData("/contactus.aspx", "/contact")]
    [InlineData("/perfumeinfo.aspx", "/perfume-guide")]
    [InlineData("/terms.aspx", "/terms")]
    public async Task Original_information_links_permanently_redirect(string legacy, string replacement)
    {
        using var factory = new AuthenticationFactory();
        using var client = factory.NewClient();
        var response = await client.GetAsync(legacy);
        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal(replacement, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Catalog_navigation_and_sitemap_include_the_information_pages()
    {
        using var factory = new AuthenticationFactory();
        await factory.InitializeAsync();
        using var client = factory.NewClient();
        var catalog = await client.GetStringAsync("/products");
        var sitemap = XDocument.Parse(await client.GetStringAsync("/sitemap.xml"));
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var locations = sitemap.Descendants(ns + "loc").Select(e => e.Value).ToArray();
        foreach (var path in new[] { "/about", "/contact", "/perfume-guide", "/terms" })
        {
            Assert.Contains($"href=\"{path}\"", catalog);
            Assert.Contains("https://taherishop.com" + path, locations);
        }
    }
}
