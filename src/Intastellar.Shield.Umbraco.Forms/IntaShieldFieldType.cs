using Intastellar.Shield.Umbraco.Verification;
using Microsoft.AspNetCore.Http;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Forms.Core;
using Umbraco.Forms.Core.Attributes;
using Umbraco.Forms.Core.Enums;
using Umbraco.Forms.Core.Models;
using Umbraco.Forms.Core.Providers.Extensions;
using Umbraco.Forms.Core.Services;
using Intastellar.Shield.Umbraco.Composing;

namespace Intastellar.Shield.Umbraco.Forms;

/// <summary>
/// Umbraco Forms field: add it to a form (on the last page of multi-page forms) and the submission is
/// checked with Intastellar Shield. Nothing to configure per form; the keys come from appsettings.
/// The entry stores the outcome ("Passed", "Unsure – please check"), usable in mails as {fieldAlias}.
/// </summary>
public sealed class IntaShieldFieldType : FieldType
{
    public const string FieldTypeId = "5c3f2e57-4a1e-4f0b-9d55-1f6a9a8e0b71";
    public const string Alias_ = "intastellarShield";
    private static readonly object ResultKey = new();
    private readonly IIntaShieldVerifier _verifier;

    public IntaShieldFieldType(IIntaShieldVerifier verifier)
    {
        _verifier = verifier;
        Id = new Guid(FieldTypeId);
        Name = IntaShieldConstants.ProductName;
        Alias = Alias_;
        Description = "Spam protection without puzzles or cookies. Put it on the form's last page.";
        Icon = "icon-shield";
        DataType = FieldDataType.String;
        SortOrder = 100;
        Category = "Simple";
        SupportsMandatory = false;
        SupportsRegex = false;
        HideLabel = true;
        RenderInputType = RenderInputType.Custom;
        FieldTypeViewName = "FieldType.IntastellarShield.cshtml";
        PreviewView = "Intastellar.Shield.Forms.FieldPreview";
    }

    [Setting("Form name", Description = "Optional, e.g. \"contact\". Sent with the token (data-action): a token from another form is rejected, and the name can get its own pass mark under Scores.", View = "Umb.PropertyEditorUi.TextBox", DisplayOrder = 10)]
    public string? FormAction { get; set; }

    [Setting("Error message", Description = "Shown when the submission is rejected. Leave empty for the default from appsettings.", View = "Umb.PropertyEditorUi.TextBox", DisplayOrder = 20)]
    public string? ErrorMessage { get; set; }

    [Setting("Store the outcome", Description = "On by default. Keeps \"Passed\" / \"Unsure – please check\" on the entry, so it can be used in mails and the entries list.", View = "Umb.PropertyEditorUi.Toggle", DisplayOrder = 30)]
    public string? StoreOutcome { get; set; }

    public override IEnumerable<string> ValidateField(Form form, Field field, IEnumerable<object> postedValues, HttpContext context, IPlaceholderParsingService placeholderParsingService, IFieldTypeStorage fieldTypeStorage)
    {
        var action = Setting(field, nameof(FormAction));
        var result = _verifier
            .VerifyAsync(context, ContentFields(form, context), string.IsNullOrWhiteSpace(action) ? null : action.Trim(), form.Name, context.RequestAborted)
            .GetAwaiter().GetResult(); // Forms' validation API is synchronous.
        context.Items[ResultKey] = result;
        if (result.Accepted)
        {
            return [];
        }
        var message = Setting(field, nameof(ErrorMessage));
        return [string.IsNullOrWhiteSpace(message) ? DefaultMessage(context) : message];
    }

    public override IEnumerable<object> ConvertToRecord(Field field, IEnumerable<object> postedValues, HttpContext context)
    {
        var store = Setting(field, nameof(StoreOutcome));
        if (!string.Equals(store, "False", StringComparison.OrdinalIgnoreCase)
            && context.Items.TryGetValue(ResultKey, out var value) && value is IntaShieldResult result)
        {
            var outcome = result switch
            {
                { NotConfigured: true } => "Not checked (keys not set)",
                { ServiceUnavailable: true } => "Not checked (Intastellar unreachable)",
                { IsUnsure: true } => $"Unsure – please check{Score(result)}",
                _ => $"Passed{Score(result)}",
            };
            return [outcome];
        }
        return [];
    }

    /// <summary>Field captions/aliases → posted values, without sensitive and file fields.</summary>
    private static Dictionary<string, object?> ContentFields(Form form, HttpContext context)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (!context.Request.HasFormContentType)
        {
            return fields;
        }
        var posted = context.Request.Form;
        foreach (var field in form.Pages.SelectMany(p => p.FieldSets).SelectMany(fs => fs.AllFields))
        {
            if (field.ContainsSensitiveData || field.FieldTypeId == new Guid(FieldTypeId))
            {
                continue;
            }
            var values = posted[field.Id.ToString()];
            if (values.Count == 0)
            {
                continue;
            }
            var name = string.IsNullOrWhiteSpace(field.Alias) ? field.Caption ?? field.Id.ToString() : field.Alias;
            IntaShieldContentFields.Add(fields, name, values.Count == 1 ? values[0] : values.ToArray());
        }
        return fields;
    }

    private static string? Setting(Field field, string name) =>
        field.Settings is not null && field.Settings.TryGetValue(name, out var v) ? v : null;

    private static string Score(IntaShieldResult result) =>
        result.Score is { } s ? $" (score {s:0.00})" : string.Empty;

    private static string DefaultMessage(HttpContext context) =>
        context.RequestServices.GetService(typeof(Microsoft.Extensions.Options.IOptionsMonitor<Configuration.IntaShieldOptions>))
            is Microsoft.Extensions.Options.IOptionsMonitor<Configuration.IntaShieldOptions> o
            ? o.CurrentValue.ErrorMessage
            : "Your message couldn't be sent. Please try again.";
}

public sealed class IntaShieldFormsComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.AddIntastellarShield();
        builder.FormsFields().Add<IntaShieldFieldType>();
    }
}
