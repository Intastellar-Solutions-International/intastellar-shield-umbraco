using Microsoft.AspNetCore.Http;

namespace Intastellar.Shield.Umbraco.Verification;

/// <summary>Checks a submission's Shield token with Intastellar.</summary>
public interface IIntaShieldVerifier
{
    /// <summary>
    /// Verifies the token posted in <c>inta-shield-response</c>. The result is cached for the request,
    /// so calling this twice (for example from a filter and from your action) checks the token once.
    /// </summary>
    /// <param name="httpContext">The request with the posted form.</param>
    /// <param name="fields">
    /// Fields for the content check (name → string or string[]). Null sends the posted form, without
    /// Shield fields and anything that looks like a password, card number or token. An empty dictionary
    /// skips the content check. Ignored when CheckContent is off.
    /// </param>
    /// <param name="expectedAction">When set, a token made for another form (another data-action) is rejected.</param>
    /// <param name="formName">Name shown in the backoffice's recent checks.</param>
    Task<IntaShieldResult> VerifyAsync(
        HttpContext httpContext,
        IReadOnlyDictionary<string, object?>? fields = null,
        string? expectedAction = null,
        string? formName = null,
        CancellationToken cancellationToken = default);

    /// <summary>Calls siteverify with the secret and a dummy token to see whether the keys and the connection work.</summary>
    Task<ConnectionTestResult> TestConnectionAsync(CancellationToken cancellationToken = default);
}

public sealed record ConnectionTestResult(bool Ok, int? StatusCode, string Message);
