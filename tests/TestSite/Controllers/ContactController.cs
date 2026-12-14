using Intastellar.Shield.Umbraco;
using Intastellar.Shield.Umbraco.Filters;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Logging;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Web;
using Umbraco.Cms.Infrastructure.Persistence;
using Umbraco.Cms.Web.Website.Controllers;

namespace TestSite.Controllers;

public sealed class ContactModel
{
    public string? Name { get; set; }
    public string? Email { get; set; }
    public string? Message { get; set; }
}

/// <summary>A custom Razor form, protected the documented way.</summary>
public sealed class ContactSurfaceController(
    IUmbracoContextAccessor umbracoContextAccessor, IUmbracoDatabaseFactory databaseFactory, ServiceContext services,
    AppCaches appCaches, IProfilingLogger profilingLogger, IPublishedUrlProvider publishedUrlProvider)
    : SurfaceController(umbracoContextAccessor, databaseFactory, services, appCaches, profilingLogger, publishedUrlProvider)
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ValidateIntaShield(Action = "contact")]
    public IActionResult Submit(ContactModel model)
    {
        if (!ModelState.IsValid)
        {
            return CurrentUmbracoPage();
        }
        var shield = HttpContext.GetIntaShieldResult();
        var subject = (shield?.IsUnsure == true ? "[Unsure] " : "") + $"Contact from {model.Name}";
        TempData["contact"] = $"Sent: \"{subject}\" (verdict {shield?.Verdict}, score {shield?.Score})";
        return RedirectToCurrentUmbracoPage();
    }
}

/// <summary>A JSON endpoint, protected the same way: rejected requests get 400.</summary>
[ApiController]
[Route("api/contact")]
public sealed class ContactApiController : ControllerBase
{
    [HttpPost]
    [ValidateIntaShield]
    public IActionResult Post([FromForm] ContactModel model) =>
        Ok(new { ok = true, unsure = HttpContext.GetIntaShieldResult()?.IsUnsure });
}
