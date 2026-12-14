using Intastellar.Shield.Umbraco.Configuration;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Options;

namespace Intastellar.Shield.Umbraco.TagHelpers;

/// <summary>
/// Renders the Shield widget inside a form: <c>&lt;inta-shield action="contact" /&gt;</c>.
/// Adds the script tag the first time it's used in a request. Prints nothing per visitor,
/// so pages with it can be cached.
/// </summary>
[HtmlTargetElement("inta-shield", TagStructure = TagStructure.WithoutEndTag)]
public sealed class IntaShieldTagHelper(IOptionsMonitor<IntaShieldOptions> options) : TagHelper
{
    private static readonly object ScriptRenderedKey = new();

    /// <summary>Form name sent with the token (data-action). Check it on the server with ValidateIntaShield(Action = "…").</summary>
    public string? Action { get; set; }

    /// <summary>"manual" for forms sent without a submit event; then call <c>await IntaShield.execute(form)</c>.</summary>
    public string? Mode { get; set; }

    /// <summary>Overrides the configured site key.</summary>
    public string? SiteKey { get; set; }

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var settings = options.CurrentValue;
        var siteKey = string.IsNullOrWhiteSpace(SiteKey) ? settings.SiteKey : SiteKey;
        output.TagName = null;
        if (string.IsNullOrWhiteSpace(siteKey))
        {
            output.Content.SetHtmlContent($"<!-- {IntaShieldConstants.ProductName}: no site key set in appsettings ({IntaShieldConstants.ConfigurationSection}:SiteKey) -->");
            return;
        }

        var items = ViewContext.HttpContext.Items;
        if (!items.ContainsKey(ScriptRenderedKey))
        {
            items[ScriptRenderedKey] = true;
            var script = new TagBuilder("script");
            script.Attributes["src"] = settings.ScriptUrl;
            script.Attributes["async"] = "async";
            script.Attributes["defer"] = "defer";
            output.PreContent.AppendHtml(script);
        }

        var div = new TagBuilder("div");
        div.AddCssClass("inta-shield");
        div.Attributes["data-sitekey"] = siteKey.Trim();
        if (!string.IsNullOrWhiteSpace(Action))
        {
            div.Attributes["data-action"] = Action;
        }
        if (!string.IsNullOrWhiteSpace(Mode))
        {
            div.Attributes["data-mode"] = Mode;
        }
        foreach (var attribute in output.Attributes)
        {
            // Pass through class, id, data-* etc.
            if (attribute.Name == "class")
            {
                div.AddCssClass(attribute.Value?.ToString() ?? string.Empty);
            }
            else
            {
                div.Attributes[attribute.Name] = attribute.Value?.ToString();
            }
        }
        output.Attributes.Clear();
        output.Content.SetHtmlContent(div);
    }
}
