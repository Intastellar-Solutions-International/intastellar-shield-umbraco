namespace Intastellar.Shield.Umbraco;

/// <summary>Names and URLs shared by the package. The product name lives here only, so a rename is one change.</summary>
public static class IntaShieldConstants
{
    /// <summary>Product name shown to editors and developers ("Intastellar Shield" is a working name).</summary>
    public const string ProductName = "Intastellar Shield";

    /// <summary>appsettings.json section.</summary>
    public const string ConfigurationSection = "IntaShield";

    public const string DefaultScriptUrl = "https://shield.cdn.intastellar.eu/shield";
    public const string DefaultVerifyUrl = "https://analytics.consentsmanagement.com/api/shield-siteverify";
    public const string DefaultSealUrl = "https://analytics.consentsmanagement.com/api/shield-seal";
    public const string DashboardUrl = "https://www.intastellarconsents.com/shield/activity";

    /// <summary>Hidden field the widget fills with the single-use token.</summary>
    public const string ResponseField = "inta-shield-response";

    /// <summary>Honeypot field the widget adds.</summary>
    public const string HoneypotField = "inta_shield_hp";

    /// <summary>Named HttpClient used for siteverify.</summary>
    public const string HttpClientName = "IntastellarShield";

    public static class Verdicts
    {
        public const string Pass = "pass";
        public const string Review = "review";
        public const string Block = "block";
    }

    public static class ErrorCodes
    {
        public const string MissingInputResponse = "missing-input-response";
        public const string ServiceUnavailable = "service-unavailable";
        public const string NotConfigured = "not-configured";
        public const string ActionMismatch = "action-mismatch";
        public const string InvalidInputSecret = "invalid-input-secret";
        public const string InvalidInputResponse = "invalid-input-response";
    }
}
