using System.Text.Json;
using Intastellar.Shield.Umbraco.Verification;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Services;

namespace Intastellar.Shield.Umbraco.Logging;

/// <summary>One check, as shown in the backoffice. Holds no form content, IPs or emails.</summary>
public sealed record IntaShieldCheck(
    DateTimeOffset Time,
    string Form,
    bool Accepted,
    string Verdict,
    double? Score,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> ErrorCodes)
{
    public static IntaShieldCheck From(IntaShieldResult result, string form) => new(
        DateTimeOffset.UtcNow,
        form.Length > 100 ? form[..100] : form,
        result.Accepted,
        result.Verdict,
        result.Score,
        result.Reasons,
        result.ErrorCodes);
}

/// <summary>The last 50 checks, kept in Umbraco's key-value table so they survive restarts.</summary>
public interface IIntaShieldCheckLog
{
    void Add(IntaShieldCheck check);

    IReadOnlyList<IntaShieldCheck> Recent();

    void Clear();
}

internal sealed class IntaShieldCheckLog(IKeyValueService keyValueService, ILogger<IntaShieldCheckLog> logger) : IIntaShieldCheckLog
{
    internal const int Capacity = 50;
    private const string Key = "Intastellar.Shield.RecentChecks";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Lock _lock = new();
    private List<IntaShieldCheck>? _checks;

    public void Add(IntaShieldCheck check)
    {
        lock (_lock)
        {
            var checks = Load();
            checks.Insert(0, check);
            if (checks.Count > Capacity)
            {
                checks.RemoveRange(Capacity, checks.Count - Capacity);
            }
            Save(checks);
        }
    }

    public IReadOnlyList<IntaShieldCheck> Recent()
    {
        lock (_lock)
        {
            return [.. Load()];
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _checks = [];
            Save(_checks);
        }
    }

    private List<IntaShieldCheck> Load()
    {
        if (_checks is not null)
        {
            return _checks;
        }
        try
        {
            var stored = keyValueService.GetValue(Key);
            _checks = string.IsNullOrEmpty(stored) ? [] : JsonSerializer.Deserialize<List<IntaShieldCheck>>(stored, Json) ?? [];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't read the recent Shield checks; starting a new list.");
            _checks = [];
        }
        return _checks;
    }

    private void Save(List<IntaShieldCheck> checks)
    {
        try
        {
            keyValueService.SetValue(Key, JsonSerializer.Serialize(checks, Json));
        }
        catch (Exception ex)
        {
            // The log is a convenience: never fail a form submission over it.
            logger.LogWarning(ex, "Couldn't save the recent Shield checks.");
        }
    }
}
