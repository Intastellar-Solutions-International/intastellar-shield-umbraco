using System.Text.RegularExpressions;

namespace Intastellar.Shield.Umbraco.Configuration;

/// <summary>What to do with submissions the checks weren't sure about (verdict "review").</summary>
public enum UnsureHandling
{
    /// <summary>Let them through, marked: <see cref="Verification.IntaShieldResult.IsUnsure"/> is true, Umbraco Forms stores "Unsure" on the entry.</summary>
    Mark,

    /// <summary>Reject them like spam.</summary>
    Block,
}

/// <summary>
/// The "IntaShield" section of appsettings.json. Keep the secret out of source control:
/// set it as the environment variable <c>IntaShield__SecretKey</c> or in user secrets.
/// </summary>
public sealed partial class IntaShieldOptions
{
    /// <summary>Public site key (shk_…).</summary>
    public string? SiteKey { get; set; }

    /// <summary>Secret key (shs_…). Server only.</summary>
    public string? SecretKey { get; set; }

    /// <summary>Let submissions through when Intastellar can't be reached (timeout, 5xx, not JSON). Default true.</summary>
    public bool FailOpen { get; set; } = true;

    /// <summary>Send the form's text fields for the written-content check. They're checked in memory and not stored. Default true.</summary>
    public bool CheckContent { get; set; } = true;

    /// <summary>Verdict "review" (unsure): deliver marked (default) or block.</summary>
    public UnsureHandling UnsureHandling { get; set; } = UnsureHandling.Mark;

    /// <summary>Check Umbraco's member login (UmbLoginController). Put &lt;inta-shield /&gt; in the login form first. Default false.</summary>
    public bool ProtectMemberLogin { get; set; }

    /// <summary>Check Umbraco's member registration (UmbRegisterController). Put &lt;inta-shield /&gt; in the form first. Default false.</summary>
    public bool ProtectMemberRegistration { get; set; }

    /// <summary>
    /// Hide the email addresses and phone numbers on the site's pages from address scrapers: mailto: and
    /// tel: links and addresses in the text are sent encrypted and shown to visitors by the Shield script.
    /// Default true.
    /// </summary>
    public bool ProtectContacts { get; set; } = true;

    /// <summary>
    /// On pages with protected contacts, add the "Protected by Intastellar Shield" badge at the end of the
    /// last &lt;footer&gt; (or before &lt;/body&gt;). Default false. Protected contacts always say so on hover;
    /// for the badge elsewhere, put &lt;div class="inta-shield-badge"&gt;&lt;/div&gt; in a template (it's drawn on
    /// pages that load the Shield script: with a protected form or contact).
    /// </summary>
    public bool ContactBadge { get; set; }

    /// <summary>What a protected email address shows until it's revealed.</summary>
    public string ContactEmailText { get; set; } = "Show email address";

    /// <summary>What a protected phone number shows until it's revealed.</summary>
    public string ContactPhoneText { get; set; } = "Show phone number";

    /// <summary>Override the seal URL (for a local API or a test stub).</summary>
    public string SealUrl { get; set; } = IntaShieldConstants.DefaultSealUrl;

    /// <summary>Message shown when a submission is rejected.</summary>
    public string ErrorMessage { get; set; } = "Your message couldn't be sent. Please try again.";

    /// <summary>Seconds to wait for siteverify. Default 5.</summary>
    public int TimeoutSeconds { get; set; } = 5;

    /// <summary>Override the widget script URL (for testing).</summary>
    public string ScriptUrl { get; set; } = IntaShieldConstants.DefaultScriptUrl;

    /// <summary>Override the siteverify URL (for a local API or a test stub).</summary>
    public string VerifyUrl { get; set; } = IntaShieldConstants.DefaultVerifyUrl;

    /// <summary>Both keys are set: until then nothing is checked and every submission passes.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(SiteKey) && !string.IsNullOrWhiteSpace(SecretKey);

    /// <summary>shk_ + 32 hex characters, or a public test key.</summary>
    public bool SiteKeyLooksValid => SiteKey is not null && SiteKeyPattern().IsMatch(SiteKey);

    [GeneratedRegex("^shk_([0-9a-f]{32}|test_always_(pass|block))$", RegexOptions.IgnoreCase)]
    private static partial Regex SiteKeyPattern();
}
