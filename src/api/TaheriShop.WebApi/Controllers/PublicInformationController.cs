using Microsoft.AspNetCore.Mvc;
using TaheriShop.WebApi.Models;

namespace TaheriShop.WebApi.Controllers;

public sealed class PublicInformationController(IConfiguration configuration) : Controller
{
    [HttpGet("about")]
    public IActionResult About() => Page("About");

    [HttpGet("contact")]
    public IActionResult Contact() => Page("Contact");

    [HttpGet("perfume-guide")]
    public IActionResult PerfumeGuide() => Page("PerfumeGuide");

    [HttpGet("terms")]
    public IActionResult Terms() => Page("Terms");

    // Preserve inbound links from the Web Forms site when the domain is switched.
    [HttpGet("aboutus.aspx")]
    public IActionResult LegacyAbout() => RedirectPermanent("/about");

    [HttpGet("contactus.aspx")]
    public IActionResult LegacyContact() => RedirectPermanent("/contact");

    [HttpGet("perfumeinfo.aspx")]
    public IActionResult LegacyPerfumeGuide() => RedirectPermanent("/perfume-guide");

    [HttpGet("terms.aspx")]
    public IActionResult LegacyTerms() => RedirectPermanent("/terms");

    private ViewResult Page(string name) => View($"~/Views/Information/{name}.cshtml",
        new PublicInformation((configuration["Catalog:PublicBaseUrl"] ?? "https://taherishop.com").TrimEnd('/')));
}
