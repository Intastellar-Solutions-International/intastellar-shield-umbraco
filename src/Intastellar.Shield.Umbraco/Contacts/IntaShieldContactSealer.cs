using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Intastellar.Shield.Umbraco.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Intastellar.Shield.Umbraco.Contacts;

/// <summary>Gets addresses sealed by Intastellar (api/shield-seal), once each.</summary>
public interface IIntaShieldContactSealer
{
    /// <summary>The sealed form of each address that could be sealed; the others are left out.</summary>
    Task<IReadOnlyDictionary<string, IntaShieldSealedContact>> SealAsync(IReadOnlyList<string> values, CancellationToken cancellationToken);
}

/// <summary>
/// Sealed values never expire, so they're kept for the life of the app (up to
/// <see cref="MaxCached"/>). After a failed request it waits <see cref="RetryAfter"/> before asking
/// again, so an outage never holds up page views: pages go out as they are meanwhile.
/// </summary>
public sealed class IntaShieldContactSealer(IHttpClientFactory httpClientFactory, IOptionsMonitor<IntaShieldOptions> options,
    ILogger<IntaShieldContactSealer> logger) : IIntaShieldContactSealer
{
    public const int MaxCached = 5000;
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);

    // Keyed by site key + address, so new keys start fresh. Null: not an address (don't ask again).
    private readonly ConcurrentDictionary<string, IntaShieldSealedContact?> _cache = new(StringComparer.Ordinal);
    private DateTimeOffset _failedAt = DateTimeOffset.MinValue;

    public async Task<IReadOnlyDictionary<string, IntaShieldSealedContact>> SealAsync(IReadOnlyList<string> values, CancellationToken cancellationToken)
    {
        var o = options.CurrentValue;
        var prefix = o.SiteKey + "|";
        var missing = values.Where(v => !_cache.ContainsKey(prefix + v)).Take(200).ToList();
        if (missing.Count > 0 && DateTimeOffset.UtcNow - _failedAt > RetryAfter)
        {
            try
            {
                var client = httpClientFactory.CreateClient(IntaShieldConstants.HttpClientName);
                client.Timeout = TimeSpan.FromSeconds(Math.Clamp(o.TimeoutSeconds, 1, 30));
                using var request = new HttpRequestMessage(HttpMethod.Post, o.SealUrl)
                {
                    Content = JsonContent.Create(new { contacts = missing }),
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.SecretKey);
                using var response = await client.SendAsync(request, cancellationToken);
                var body = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<SealResponse>(cancellationToken) : null;
                if (body?.Contacts is null || body.Contacts.Count != missing.Count)
                {
                    logger.LogWarning("{Product}: couldn't seal contacts (HTTP {Status}); pages show them unprotected for now.",
                        IntaShieldConstants.ProductName, (int)response.StatusCode);
                    _failedAt = DateTimeOffset.UtcNow;
                }
                else
                {
                    if (_cache.Count > MaxCached) _cache.Clear();
                    for (var i = 0; i < missing.Count; i++)
                    {
                        var c = body.Contacts[i];
                        _cache[prefix + missing[i]] = string.IsNullOrEmpty(c.Sealed) ? null
                            : new IntaShieldSealedContact(c.Type == "email" ? "email" : "phone", c.Sealed);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                if (cancellationToken.IsCancellationRequested) throw;
                logger.LogWarning(ex, "{Product}: couldn't reach Intastellar to seal contacts.", IntaShieldConstants.ProductName);
                _failedAt = DateTimeOffset.UtcNow;
            }
        }

        var result = new Dictionary<string, IntaShieldSealedContact>(StringComparer.Ordinal);
        foreach (var v in values)
        {
            if (_cache.TryGetValue(prefix + v, out var c) && c is not null) result[v] = c;
        }
        return result;
    }

    private sealed class SealResponse
    {
        [JsonPropertyName("contacts")]
        public List<SealedItem>? Contacts { get; set; }
    }

    private sealed class SealedItem
    {
        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("sealed")]
        public string? Sealed { get; set; }
    }
}
