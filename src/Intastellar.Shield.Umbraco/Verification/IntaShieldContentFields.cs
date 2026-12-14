using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace Intastellar.Shield.Umbraco.Verification;

/// <summary>Picks the fields that are sent for the content check (same rules as IntaShield.php).</summary>
public static partial class IntaShieldContentFields
{
    /// <summary>
    /// Never sent: Shield's own fields, passwords, card numbers, IBANs, CSRF/anti-forgery tokens, nonces,
    /// and ASP.NET/Umbraco internals (names starting with "__", Umbraco's "ufprt").
    /// </summary>
    [GeneratedRegex(@"^inta[-_]shield|pass(word)?|pwd|card|cc[-_]?num|cvc|cvv|iban|csrf|token|nonce|^__|^ufprt$", RegexOptions.IgnoreCase)]
    public static partial Regex SkipField();

    /// <summary>The posted form without skipped fields; multi-value fields become string arrays.</summary>
    public static Dictionary<string, object?> FromForm(IFormCollection form)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (name, values) in form)
        {
            Add(fields, name, values.Count == 1 ? values[0] : values.ToArray());
        }
        return fields;
    }

    /// <summary>Adds a field unless its name is skipped. Null values are skipped.</summary>
    public static void Add(IDictionary<string, object?> fields, string name, object? value)
    {
        if (string.IsNullOrEmpty(name) || SkipField().IsMatch(name) || value is null)
        {
            return;
        }
        fields[name] = value switch
        {
            string s => s,
            string?[] a => a.Where(v => v is not null).ToArray(),
            IEnumerable<string?> e => e.Where(v => v is not null).ToArray(),
            _ => value.ToString(),
        };
    }

    /// <summary>Applies the skip rules to fields a developer passed in.</summary>
    public static Dictionary<string, object?> Filter(IReadOnlyDictionary<string, object?> input)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (name, value) in input)
        {
            Add(fields, name, value);
        }
        return fields;
    }
}
