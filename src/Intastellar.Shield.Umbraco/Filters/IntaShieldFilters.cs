using Intastellar.Shield.Umbraco.Configuration;
using Intastellar.Shield.Umbraco.Verification;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Web.Website.Controllers;

namespace Intastellar.Shield.Umbraco.Filters;

/// <summary>
/// Checks the Shield token before the action runs, on POST/PUT/PATCH/DELETE.
/// <list type="bullet">
/// <item>MVC and SurfaceController actions: a rejected submission adds a model error (key ""), so check
/// <c>ModelState.IsValid</c> as usual and return <c>CurrentUmbracoPage()</c>.</item>
/// <item>[ApiController] actions: a rejected submission gets a 400 problem response and the action doesn't run.</item>
/// </list>
/// The result is available in the action through <c>HttpContext.GetIntaShieldResult()</c>,
/// e.g. to put "[Unsure]" in the mail subject when <c>IsUnsure</c> is true.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class ValidateIntaShieldAttribute : Attribute, IFilterFactory, IOrderedFilter
{
    /// <summary>Expected data-action; a token from another form is rejected.</summary>
    public string? Action { get; set; }

    /// <summary>Send the form's fields for the content check (when CheckContent is on). Default true.</summary>
    public bool CheckContent { get; set; } = true;

    /// <summary>Always short-circuit with 400, even for MVC actions. Default false.</summary>
    public bool RejectWithBadRequest { get; set; }

    public bool IsReusable => true;

    public int Order { get; set; }

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider) => new Filter(
        serviceProvider.GetRequiredService<IIntaShieldVerifier>(),
        serviceProvider.GetRequiredService<IOptionsMonitor<IntaShieldOptions>>(),
        this);

    private sealed class Filter(IIntaShieldVerifier verifier, IOptionsMonitor<IntaShieldOptions> options, ValidateIntaShieldAttribute attribute) : IAsyncActionFilter
    {
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (!IntaShieldFilterSupport.IsSubmission(context.HttpContext.Request))
            {
                await next();
                return;
            }
            var formName = attribute.Action ?? (context.ActionDescriptor as ControllerActionDescriptor) switch
            {
                { } d => $"{d.ControllerName}.{d.ActionName}",
                null => null,
            };
            var result = await verifier.VerifyAsync(
                context.HttpContext,
                attribute.CheckContent ? null : new Dictionary<string, object?>(),
                attribute.Action,
                formName,
                context.HttpContext.RequestAborted);
            if (IntaShieldFilterSupport.Reject(context, result, options.CurrentValue, attribute.RejectWithBadRequest))
            {
                return;
            }
            await next();
        }
    }
}

/// <summary>Protects Umbraco's member login and registration when switched on in appsettings.</summary>
internal sealed class IntaShieldMemberFilter(IIntaShieldVerifier verifier, IOptionsMonitor<IntaShieldOptions> options) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var settings = options.CurrentValue;
        var controller = (context.ActionDescriptor as ControllerActionDescriptor)?.ControllerTypeInfo.AsType();
        var (protect, formName, fields) = controller switch
        {
            // Login: no content check (username and password aren't a message).
            _ when controller == typeof(UmbLoginController) => (settings.ProtectMemberLogin, "Member login", new Dictionary<string, object?>()),
            _ when controller == typeof(UmbRegisterController) => (settings.ProtectMemberRegistration, "Member registration", (Dictionary<string, object?>?)null),
            _ => (false, null, null),
        };
        if (!protect || !IntaShieldFilterSupport.IsSubmission(context.HttpContext.Request))
        {
            await next();
            return;
        }
        var result = await verifier.VerifyAsync(context.HttpContext, fields, null, formName, context.HttpContext.RequestAborted);
        // Login and registration go by the verdict only: an unsure login isn't "delivered marked".
        if (IntaShieldFilterSupport.Reject(context, result, settings, badRequest: false, strict: true))
        {
            return;
        }
        await next();
    }
}

internal static class IntaShieldFilterSupport
{
    internal static readonly object ResultKey = typeof(IntaShieldResult);

    public static bool IsSubmission(HttpRequest request) =>
        HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method) || HttpMethods.IsPatch(request.Method) || HttpMethods.IsDelete(request.Method);

    /// <summary>Stores the result and returns true when the request was short-circuited.</summary>
    public static bool Reject(ActionExecutingContext context, IntaShieldResult result, IntaShieldOptions settings, bool badRequest, bool strict = false)
    {
        context.HttpContext.Items[ResultKey] = result;
        // strict: unsure counts by siteverify's own success (upper half of the band passes).
        var accepted = strict && result.Verdict == IntaShieldConstants.Verdicts.Review ? result.Success : result.Accepted;
        if (accepted)
        {
            return false;
        }
        var isApi = context.ActionDescriptor.EndpointMetadata.OfType<ApiControllerAttribute>().Any();
        if (badRequest || isApi)
        {
            context.Result = new BadRequestObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = settings.ErrorMessage,
                Extensions = { ["error-codes"] = result.ErrorCodes, ["reasons"] = result.Reasons },
            });
            return true;
        }
        context.ModelState.AddModelError(string.Empty, settings.ErrorMessage);
        return false;
    }
}
