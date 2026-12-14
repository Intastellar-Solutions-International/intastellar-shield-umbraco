using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Intastellar.Shield.Umbraco.Configuration;
using Intastellar.Shield.Umbraco.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static Intastellar.Shield.Umbraco.IntaShieldConstants;

namespace Intastellar.Shield.Umbraco.Verification;

internal sealed class IntaShieldVerifier(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<IntaShieldOptions> options,
    IIntaShieldCheckLog checkLog,
    ILogger<IntaShieldVerifier> logger) : IIntaShieldVerifier
{
    private static readonly object ResultKey = new();
    private const string DummyToken = "intastellar-shield-umbraco-connection-test";

    public async Task<IntaShieldResult> VerifyAsync(
        HttpContext httpContext,
        IReadOnlyDictionary<string, object?>? fields = null,
        string? expectedAction = null,
        string? formName = null,
        CancellationToken cancellationToken = default)
    {
        // Tokens verify once: a second call in the same request reuses the first answer.
        if (httpContext.Items.TryGetValue(ResultKey, out var cached) && cached is IntaShieldResult earlier)
        {
            return WithActionCheck(earlier, expectedAction);
        }

        var settings = options.CurrentValue;
        IntaShieldResult result;
        if (!settings.IsConfigured)
        {
            logger.LogWarning("{Product}: SiteKey and SecretKey aren't set in the {Section} section, so the submission wasn't checked.", ProductName, ConfigurationSection);
            result = new IntaShieldResult { Success = true, Verdict = Verdicts.Pass, Accepted = true, ErrorCodes = [ErrorCodes.NotConfigured] };
            httpContext.Items[ResultKey] = result;
            return result;
        }

        var token = await ReadTokenAsync(httpContext, cancellationToken);
        if (string.IsNullOrEmpty(token))
        {
            result = Decide(new Raw(false, Verdicts.Block, null, null, [], [ErrorCodes.MissingInputResponse], null, null, null), settings);
        }
        else
        {
            var contentFields = settings.CheckContent
                ? fields is null
                    ? httpContext.Request.HasFormContentType ? IntaShieldContentFields.FromForm(httpContext.Request.Form) : []
                    : IntaShieldContentFields.Filter(fields)
                : [];
            result = Decide(await PostAsync(settings, token, contentFields, cancellationToken), settings);
        }

        httpContext.Items[ResultKey] = result;
        result = WithActionCheck(result, expectedAction);
        checkLog.Add(IntaShieldCheck.From(result, formName ?? expectedAction ?? httpContext.Request.Path.Value ?? "form"));
        return result;
    }

    public async Task<ConnectionTestResult> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.CurrentValue;
        if (string.IsNullOrWhiteSpace(settings.SecretKey))
        {
            return new ConnectionTestResult(false, null, "No secret key is set.");
        }
        try
        {
            using var response = await SendAsync(settings, DummyToken, [], cancellationToken);
            var raw = await TryParseAsync(response, cancellationToken);
            var codes = raw?.ErrorCodes ?? [];
            if (response.StatusCode == HttpStatusCode.Unauthorized || codes.Contains(ErrorCodes.InvalidInputSecret))
            {
                return new ConnectionTestResult(false, (int)response.StatusCode, "Intastellar rejected the secret key. Copy it again from Sites & keys.");
            }
            if (response.IsSuccessStatusCode && raw is not null)
            {
                // A dummy token can't pass: invalid-input-response means the secret was accepted.
                // The public test secrets answer without looking at the token.
                return new ConnectionTestResult(true, (int)response.StatusCode, "Connected. The secret key works.");
            }
            return new ConnectionTestResult(false, (int)response.StatusCode, $"Unexpected answer from Intastellar (HTTP {(int)response.StatusCode}).");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new ConnectionTestResult(false, null, $"Couldn't reach Intastellar: {ex.Message}");
        }
    }

    private static async Task<string?> ReadTokenAsync(HttpContext httpContext, CancellationToken cancellationToken)
    {
        var request = httpContext.Request;
        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(cancellationToken);
            return form[ResponseField].FirstOrDefault();
        }
        return request.Headers["X-Inta-Shield-Response"].FirstOrDefault();
    }

    private async Task<Raw> PostAsync(IntaShieldOptions settings, string token, Dictionary<string, object?> fields, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendAsync(settings, token, fields, cancellationToken);
            var raw = (int)response.StatusCode >= 500 ? null : await TryParseAsync(response, cancellationToken);
            if (raw is not null)
            {
                return raw;
            }
            logger.LogWarning("{Product}: siteverify answered HTTP {Status} without a usable body.", ProductName, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "{Product}: couldn't reach siteverify.", ProductName);
        }
        return new Raw(settings.FailOpen, settings.FailOpen ? Verdicts.Pass : Verdicts.Block, null, null, [], [ErrorCodes.ServiceUnavailable], null, null, null);
    }

    private Task<HttpResponseMessage> SendAsync(IntaShieldOptions settings, string token, Dictionary<string, object?> fields, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 1, 30));
        var request = new HttpRequestMessage(HttpMethod.Post, settings.VerifyUrl)
        {
            Content = JsonContent.Create(new { response = token, fields }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.SecretKey!.Trim());
        return client.SendAsync(request, cancellationToken);
    }

    private static async Task<Raw?> TryParseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }
            var success = root.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;
            return new Raw(
                success,
                Str(root, "verdict") ?? (success ? Verdicts.Pass : Verdicts.Block),
                Num(root, "score"),
                Num(root, "threshold"),
                Strings(root, "reasons"),
                Strings(root, "error-codes"),
                Str(root, "action"),
                Str(root, "hostname"),
                DateTimeOffset.TryParse(Str(root, "challenge_ts"), out var ts) ? ts : null);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IntaShieldResult Decide(Raw raw, IntaShieldOptions settings) => new()
    {
        Success = raw.Success,
        Verdict = raw.Verdict,
        Score = raw.Score,
        Threshold = raw.Threshold,
        Reasons = raw.Reasons,
        ErrorCodes = raw.ErrorCodes,
        Action = raw.Action,
        Hostname = raw.Hostname,
        ChallengeTimestamp = raw.ChallengeTimestamp,
        Accepted = raw.Verdict switch
        {
            Verdicts.Pass => raw.Success,
            Verdicts.Review => settings.UnsureHandling == UnsureHandling.Mark,
            _ => false,
        },
    };

    /// <summary>A token whose action differs from the form's is rejected (a token taken from another form).</summary>
    private static IntaShieldResult WithActionCheck(IntaShieldResult result, string? expectedAction)
    {
        if (string.IsNullOrEmpty(expectedAction) || result.Action is null || !result.Accepted || result.NotConfigured || result.ServiceUnavailable
            || string.Equals(result.Action, expectedAction, StringComparison.Ordinal))
        {
            return result;
        }
        return new IntaShieldResult
        {
            Success = false,
            Verdict = Verdicts.Block,
            Score = result.Score,
            Threshold = result.Threshold,
            Reasons = result.Reasons,
            ErrorCodes = [.. result.ErrorCodes, ErrorCodes.ActionMismatch],
            Action = result.Action,
            Hostname = result.Hostname,
            ChallengeTimestamp = result.ChallengeTimestamp,
            Accepted = false,
        };
    }

    private static string? Str(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Num(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static string[] Strings(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToArray()
            : [];

    private sealed record Raw(bool Success, string Verdict, double? Score, double? Threshold, string[] Reasons, string[] ErrorCodes, string? Action, string? Hostname, DateTimeOffset? ChallengeTimestamp);
}
