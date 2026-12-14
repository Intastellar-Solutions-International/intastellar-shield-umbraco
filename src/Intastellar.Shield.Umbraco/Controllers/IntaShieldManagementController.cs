using Asp.Versioning;
using Intastellar.Shield.Umbraco.Configuration;
using Intastellar.Shield.Umbraco.Logging;
using Intastellar.Shield.Umbraco.Verification;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Api.Common.Filters;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Cms.Web.Common.Routing;

namespace Intastellar.Shield.Umbraco.Controllers;

/// <summary>Backs the Settings → Intastellar Shield dashboard. Settings-section users only.</summary>
[ApiController]
[ApiVersion("1.0")]
[BackOfficeRoute("intastellar-shield/api/v{version:apiVersion}")]
[Authorize(Policy = AuthorizationPolicies.SectionAccessSettings)]
[ApiExplorerSettings(IgnoreApi = true)]
[JsonOptionsName(global::Umbraco.Cms.Core.Constants.JsonOptionsNames.BackOffice)]
public sealed class IntaShieldManagementController(
    IOptionsMonitor<IntaShieldOptions> options,
    IIntaShieldVerifier verifier,
    IIntaShieldCheckLog checkLog) : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Status()
    {
        var o = options.CurrentValue;
        return Ok(new
        {
            productName = IntaShieldConstants.ProductName,
            configured = o.IsConfigured,
            siteKey = o.SiteKey,
            siteKeyValid = o.SiteKeyLooksValid,
            // Never send the secret back: only enough to recognise it.
            secretHint = string.IsNullOrWhiteSpace(o.SecretKey) ? null : o.SecretKey.Trim()[..Math.Min(8, o.SecretKey.Trim().Length)] + "…",
            o.FailOpen,
            o.CheckContent,
            unsureHandling = o.UnsureHandling.ToString(),
            o.ProtectMemberLogin,
            o.ProtectMemberRegistration,
            customVerifyUrl = o.VerifyUrl == IntaShieldConstants.DefaultVerifyUrl ? null : o.VerifyUrl,
            dashboardUrl = IntaShieldConstants.DashboardUrl,
            configurationSection = IntaShieldConstants.ConfigurationSection,
        });
    }

    [HttpPost("test")]
    public async Task<IActionResult> Test(CancellationToken cancellationToken) =>
        Ok(await verifier.TestConnectionAsync(cancellationToken));

    [HttpGet("recent")]
    public IActionResult Recent() => Ok(checkLog.Recent());

    [HttpDelete("recent")]
    public IActionResult ClearRecent()
    {
        checkLog.Clear();
        return NoContent();
    }
}
