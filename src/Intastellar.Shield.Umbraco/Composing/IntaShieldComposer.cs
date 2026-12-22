using Intastellar.Shield.Umbraco.Configuration;
using Intastellar.Shield.Umbraco.Contacts;
using Intastellar.Shield.Umbraco.Filters;
using Intastellar.Shield.Umbraco.Logging;
using Intastellar.Shield.Umbraco.Verification;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Web.Common.ApplicationBuilder;

namespace Intastellar.Shield.Umbraco.Composing;

public sealed class IntaShieldComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder) => builder.AddIntastellarShield();
}

public static class IntaShieldUmbracoBuilderExtensions
{
    /// <summary>Registers Shield. Called by the package's composer; safe to call again.</summary>
    public static IUmbracoBuilder AddIntastellarShield(this IUmbracoBuilder builder)
    {
        if (builder.Services.Any(s => s.ServiceType == typeof(IIntaShieldVerifier)))
        {
            return builder;
        }
        builder.Services.AddOptions<IntaShieldOptions>().Bind(builder.Config.GetSection(IntaShieldConstants.ConfigurationSection));
        builder.Services.AddHttpClient(IntaShieldConstants.HttpClientName, client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"IntastellarShield-Umbraco/{typeof(IntaShieldComposer).Assembly.GetName().Version?.ToString(3) ?? "1"}");
        });
        builder.Services.TryAddSingleton<IIntaShieldCheckLog, IntaShieldCheckLog>();
        builder.Services.TryAddTransient<IIntaShieldVerifier, IntaShieldVerifier>();
        builder.Services.Configure<MvcOptions>(mvc => mvc.Filters.Add<IntaShieldMemberFilter>());
        // Protected contacts (IntaShield:ProtectContacts): wraps the whole page pipeline, so it sees the finished HTML.
        builder.Services.TryAddSingleton<IIntaShieldContactSealer, IntaShieldContactSealer>();
        builder.Services.Configure<UmbracoPipelineOptions>(pipeline => pipeline.AddFilter(new UmbracoPipelineFilter("IntastellarShieldContacts")
        {
            PrePipeline = app => app.UseMiddleware<IntaShieldContactsMiddleware>(),
        }));
        return builder;
    }
}
