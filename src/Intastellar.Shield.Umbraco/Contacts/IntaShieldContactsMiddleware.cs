using System.Text;
using Intastellar.Shield.Umbraco.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Intastellar.Shield.Umbraco.Contacts;

/// <summary>
/// Protects the email addresses and phone numbers on the site's pages (IntaShield:ProtectContacts,
/// on by default): buffers each HTML page and replaces them with sealed versions the Shield script
/// shows to visitors, so scrapers reading the HTML never see them. The backoffice, previews,
/// non-GET requests, non-HTML and compressed responses pass through untouched, and any problem
/// sends the page as it was.
/// </summary>
public sealed class IntaShieldContactsMiddleware(RequestDelegate next, IOptionsMonitor<IntaShieldOptions> options,
    IIntaShieldContactSealer sealer, ILogger<IntaShieldContactsMiddleware> logger)
{
    /// <summary>Pages bigger than this are sent as they are.</summary>
    public const int MaxPageBytes = 4 * 1024 * 1024;

    public async Task InvokeAsync(HttpContext context)
    {
        var o = options.CurrentValue;
        if (!o.ProtectContacts || !o.IsConfigured || !Applies(context.Request))
        {
            await next(context);
            return;
        }

        var original = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await next(context);
        }
        finally
        {
            context.Response.Body = original;
        }

        buffer.Position = 0;
        var response = context.Response;
        var isHtml = response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true;
        if (response.HasStarted || response.StatusCode != StatusCodes.Status200OK || !isHtml || response.Headers.ContentEncoding.Count > 0 || buffer.Length > MaxPageBytes)
        {
            await buffer.CopyToAsync(original, context.RequestAborted);
            return;
        }

        var html = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        var output = html;
        try
        {
            if (IntaShieldContactRewriter.IsPage(html))
            {
                // Schema markup first: it needs no request.
                output = IntaShieldContactRewriter.ProtectSchema(html);
                var found = IntaShieldContactRewriter.FindContacts(output);
                if (found.Count > 0)
                {
                    var sealedContacts = await sealer.SealAsync(found, context.RequestAborted);
                    output = IntaShieldContactRewriter.Rewrite(output, sealedContacts, o.SiteKey!, o.ScriptUrl, o.ContactEmailText, o.ContactPhoneText, o.ContactBadge);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "{Product}: couldn't protect the contacts on {Path}; sent as it was.", IntaShieldConstants.ProductName, context.Request.Path);
            output = html;
        }

        if (ReferenceEquals(output, html))
        {
            await buffer.CopyToAsync(original, context.RequestAborted);
            return;
        }
        var bytes = Encoding.UTF8.GetBytes(output);
        response.ContentLength = bytes.Length;
        await original.WriteAsync(bytes, context.RequestAborted);
    }

    /// <summary>GET page requests outside the backoffice and previews.</summary>
    public static bool Applies(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method)) return false;
        var path = request.Path.Value ?? "/";
        if (path.StartsWith("/umbraco", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/App_Plugins", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/media/", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/install", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        // Static files and API calls by extension.
        var last = path[(path.LastIndexOf('/') + 1)..];
        if (last.Contains('.') && !last.EndsWith(".html", StringComparison.OrdinalIgnoreCase) && !last.EndsWith(".htm", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        // Editors previewing unpublished content (Umbraco's preview cookie) see the page as it is.
        if (request.Query.ContainsKey("umbDebug") || request.Cookies.ContainsKey("UMB_PREVIEW")) return false;
        var accept = request.Headers.Accept.ToString();
        return accept.Length == 0 || accept.Contains("text/html", StringComparison.OrdinalIgnoreCase) || accept.Contains("*/*", StringComparison.Ordinal);
    }
}
