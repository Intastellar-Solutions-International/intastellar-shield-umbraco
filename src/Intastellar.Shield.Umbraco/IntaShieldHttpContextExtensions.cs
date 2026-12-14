using Intastellar.Shield.Umbraco.Filters;
using Intastellar.Shield.Umbraco.Verification;
using Microsoft.AspNetCore.Http;

namespace Intastellar.Shield.Umbraco;

public static class IntaShieldHttpContextExtensions
{
    /// <summary>The Shield result of this request, set by [ValidateIntaShield] or the member filter; null when the request wasn't checked.</summary>
    public static IntaShieldResult? GetIntaShieldResult(this HttpContext httpContext) =>
        httpContext.Items.TryGetValue(IntaShieldFilterSupport.ResultKey, out var value) ? value as IntaShieldResult : null;
}
