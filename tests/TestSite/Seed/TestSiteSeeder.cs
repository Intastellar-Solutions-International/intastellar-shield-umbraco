using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Forms.Core.Models;
using Umbraco.Forms.Core.Providers;
using Umbraco.Forms.Core.Services;
using Intastellar.Shield.Umbraco.Forms;

namespace TestSite.Seed;

/// <summary>Creates one page with every protected form, plus an Umbraco Forms form, on first start.</summary>
public sealed class TestSiteSeeder(
    IRuntimeState runtime,
    ITemplateService templateService,
    IContentTypeService contentTypeService,
    IContentService contentService,
    IShortStringHelper shortStringHelper,
    IFormService formService,
    FieldCollection fieldTypes,
    ILogger<TestSiteSeeder> logger) : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    public const string FormName = "Contact (Umbraco Forms)";

    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtime.Level != RuntimeLevel.Run) return;
        SeedForm();
        if (contentService.GetRootContent().Any()) return;

        var template = (await templateService.CreateAsync("Home", "home", "@inherits Umbraco.Cms.Web.Common.Views.UmbracoViewPage\n@await Html.PartialAsync(\"TestForms\")\n", Constants.Security.SuperUserKey)).Result;
        var type = new ContentType(shortStringHelper, -1) { Alias = "home", Name = "Home", AllowedAsRoot = true, Icon = "icon-home" };
        type.AllowedTemplates = [template];
        type.SetDefaultTemplate(template);
        contentTypeService.Save(type);

        var home = contentService.Create("Home", -1, "home");
        contentService.Save(home);
        contentService.Publish(home, ["*"]);
        logger.LogInformation("Seeded test page and template");
    }

    private void SeedForm()
    {
        if (formService.GetAtRoot().Any(f => f.Name == FormName)) return;
        Guid TypeId(string name) => fieldTypes.First(f => f.GetType().Name == name).Id;
        Field F(string caption, string alias, Guid type, bool mandatory = false) =>
            new() { Id = Guid.NewGuid(), Caption = caption, Alias = alias, FieldTypeId = type, Mandatory = mandatory, Settings = new Dictionary<string, string>() };
        var form = new Form
        {
            Name = FormName,
            StoreRecordsLocally = true,
            MessageOnSubmit = "Thanks, sent.",
            Pages =
            [
                new Page
                {
                    FieldSets =
                    [
                        new FieldSet
                        {
                            Containers =
                            [
                                new FieldsetContainer
                                {
                                    Width = 12,
                                    Fields =
                                    [
                                        F("Name", "name", TypeId("Textfield"), true),
                                        F("Email", "email", TypeId("Textfield"), true),
                                        F("Message", "message", TypeId("Textarea"), true),
                                        F("Spam check", "spamCheck", new Guid(IntaShieldFieldType.FieldTypeId)),
                                    ],
                                },
                            ],
                        },
                    ],
                },
            ],
        };
        formService.Insert(form);
        logger.LogInformation("Seeded Umbraco Forms form");
    }
}

public sealed class TestSiteComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder) =>
        builder.AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, TestSiteSeeder>();
}
