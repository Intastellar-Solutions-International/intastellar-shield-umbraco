using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Intastellar.Shield.Umbraco.Contacts;

/// <summary>A contact sealed by Intastellar: "email" or "phone", and the encrypted value for the page.</summary>
public sealed record IntaShieldSealedContact(string Type, string Sealed);

/// <summary>
/// Finds and replaces the email addresses and phone numbers in a page: mailto: and tel: links,
/// and email addresses written in the text. Addresses in &lt;head&gt;, &lt;script&gt;, &lt;style&gt;,
/// &lt;textarea&gt;, &lt;title&gt;, &lt;noscript&gt; and attributes other than href are left alone.
/// The same rules as IntaShield::protectPage in the PHP library and the WordPress plugin.
/// </summary>
public static partial class IntaShieldContactRewriter
{
    private const string EmailPattern = @"[A-Za-z0-9._%+-]{1,64}@(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,63}";

    [GeneratedRegex(@"<a\b([^>]*?)\bhref\s*=\s*([""'])(mailto|tel):([^""'?]+)(?:\?[^""']*)?\2([^>]*)>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(EmailPattern)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"(<script\b[^>]*\btype\s*=\s*[""']?application/ld\+json[""']?[^>]*>)(.*?)(</script>)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex SchemaRegex();

    /// <summary>
    /// Email addresses in schema markup (&lt;script type="application/ld+json"&gt;) with their @ written as the
    /// JSON escape \u0040: the same address to search engines, which read the JSON, but no longer a
    /// name@domain that scrapers searching the HTML pick up. Returns the same string when there's nothing to change.
    /// </summary>
    public static string ProtectSchema(string html) =>
        SchemaRegex().Replace(html, s => s.Groups[2].Value.Contains('@')
            ? s.Groups[1].Value + EmailRegex().Replace(s.Groups[2].Value, e => e.Value.Replace("@", "\\u0040")) + s.Groups[3].Value
            : s.Value);

    [GeneratedRegex(@"(<!--.*?-->|<[^>]*>)", RegexOptions.Singleline)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"^<(head|script|style|textarea|title|noscript)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SkipOpenRegex();

    [GeneratedRegex(@"\bclass\s*=\s*([""'])(.*?)\1", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ClassRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex AnyTagRegex();

    [GeneratedRegex(@"[^\d+]")]
    private static partial Regex NotDialable();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Whether the text looks like a whole HTML page.</summary>
    public static bool IsPage(string html) =>
        html.Contains("<body", StringComparison.OrdinalIgnoreCase) || html.Contains("<html", StringComparison.OrdinalIgnoreCase);

    /// <summary>Every address in the page that would be replaced.</summary>
    public static IReadOnlyList<string> FindContacts(string html)
    {
        var values = new List<string>();
        foreach (Match m in LinkRegex().Matches(html))
        {
            values.Add(WebUtility.UrlDecode(m.Groups[4].Value.Replace("+", "%2B")).Trim());
        }
        foreach (var (text, visible) in TextParts(html))
        {
            if (!visible) continue;
            foreach (Match m in EmailRegex().Matches(text)) values.Add(m.Value);
        }
        return values.Where(v => v.Length > 0).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>The widget draws "Protected by Intastellar Shield" in this element.</summary>
    public const string Badge = "<div class=\"inta-shield-badge\"></div>";

    /// <summary>
    /// The page with each sealed address replaced, and the Shield script added when the page
    /// doesn't load it yet. Addresses missing from <paramref name="sealedContacts"/> stay as they are.
    /// </summary>
    public static string Rewrite(string html, IReadOnlyDictionary<string, IntaShieldSealedContact> sealedContacts, string siteKey,
        string scriptUrl, string emailText, string phoneText, bool footerBadge = false)
    {
        if (sealedContacts.Count == 0) return html;
        string Placeholder(string type) => type == "email" ? emailText : phoneText;
        var key = WebUtility.HtmlEncode(siteKey);

        html = LinkRegex().Replace(html, l =>
        {
            var value = WebUtility.UrlDecode(l.Groups[4].Value.Replace("+", "%2B")).Trim();
            if (!sealedContacts.TryGetValue(value, out var c)) return l.Value;
            var inner = l.Groups[6].Value;
            var plain = WebUtility.HtmlDecode(AnyTagRegex().Replace(inner, "")).Trim();
            var digits = NotDialable().Replace(plain, "");
            var showsAddress = plain.Length == 0 || plain.Contains(value, StringComparison.OrdinalIgnoreCase)
                || (c.Type == "phone" && digits.Length > 0 && digits == NotDialable().Replace(value, ""));
            var attrs = l.Groups[1].Value + l.Groups[5].Value;
            attrs = ClassRegex().IsMatch(attrs)
                ? ClassRegex().Replace(attrs, m => $"class={m.Groups[1].Value}{m.Groups[2].Value} inta-shield-contact{m.Groups[1].Value}", 1)
                : attrs + " class=\"inta-shield-contact\"";
            var tag = $"<a {Spaces().Replace(attrs, " ").Trim()} href=\"#\" data-sitekey=\"{key}\" data-contact=\"{WebUtility.HtmlEncode(c.Sealed)}\""
                + (showsAddress ? "" : " data-text=\"keep\"") + ">";
            return tag + (showsAddress ? WebUtility.HtmlEncode(Placeholder(c.Type)) : inner) + "</a>";
        });

        var sb = new StringBuilder(html.Length + 512);
        foreach (var (text, visible) in TextParts(html))
        {
            if (!visible)
            {
                sb.Append(text);
                continue;
            }
            sb.Append(EmailRegex().Replace(text, e => sealedContacts.TryGetValue(e.Value, out var c)
                ? $"<a class=\"inta-shield-contact\" href=\"#\" data-sitekey=\"{key}\" data-contact=\"{WebUtility.HtmlEncode(c.Sealed)}\">{WebUtility.HtmlEncode(Placeholder(c.Type))}</a>"
                : e.Value));
        }
        html = sb.ToString();

        var protectedAny = html.Contains("inta-shield-contact", StringComparison.Ordinal);
        if (protectedAny && footerBadge && !html.Contains("inta-shield-badge", StringComparison.Ordinal))
        {
            var pos = html.LastIndexOf("</footer>", StringComparison.OrdinalIgnoreCase);
            if (pos < 0) pos = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            html = pos < 0 ? html + Badge : html.Insert(pos, Badge);
        }

        if (protectedAny && !html.Contains(scriptUrl, StringComparison.Ordinal))
        {
            var script = $"<script src=\"{WebUtility.HtmlEncode(scriptUrl)}\" data-sitekey=\"{key}\" async defer></script>";
            var pos = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            html = pos < 0 ? html + script : html.Insert(pos, script);
        }
        return html;
    }

    /// <summary>The page cut into (text, isVisibleText) pieces: tags, and what's inside skipped elements and links, aren't text.</summary>
    private static IEnumerable<(string Text, bool Visible)> TextParts(string html)
    {
        var pieces = TagRegex().Split(html);
        string? skip = null;
        var inLink = 0;
        for (var i = 0; i < pieces.Length; i++)
        {
            var piece = pieces[i];
            if (i % 2 == 1)
            {
                Match open;
                if (skip is null && (open = SkipOpenRegex().Match(piece)).Success)
                {
                    skip = open.Groups[1].Value.ToLowerInvariant();
                }
                else if (skip is not null && Regex.IsMatch(piece, $@"^</{skip}\s*>", RegexOptions.IgnoreCase))
                {
                    skip = null;
                }
                else if (Regex.IsMatch(piece, @"^<a\b", RegexOptions.IgnoreCase))
                {
                    inLink++;
                }
                else if (inLink > 0 && Regex.IsMatch(piece, @"^</a\s*>", RegexOptions.IgnoreCase))
                {
                    inLink--;
                }
                yield return (piece, false);
            }
            else
            {
                yield return (piece, skip is null && inLink == 0);
            }
        }
    }
}
