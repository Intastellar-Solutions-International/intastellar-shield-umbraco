using System.Text.Json.Serialization;

namespace Intastellar.Shield.Umbraco.Verification;

/// <summary>The siteverify response, plus the decision this site's settings make from it.</summary>
public sealed class IntaShieldResult
{
    /// <summary>siteverify's own pass/fail (score at or above the pass mark).</summary>
    public bool Success { get; init; }

    /// <summary>"pass", "review" (unsure) or "block".</summary>
    public string Verdict { get; init; } = IntaShieldConstants.Verdicts.Block;

    /// <summary>0–1, null when the service wasn't reached.</summary>
    public double? Score { get; init; }

    /// <summary>The pass mark used for this form.</summary>
    public double? Threshold { get; init; }

    /// <summary>Why the score was lowered, e.g. "honeypot", "too-fast", "sales-pitch".</summary>
    public IReadOnlyList<string> Reasons { get; init; } = [];

    [JsonPropertyName("error-codes")]
    public IReadOnlyList<string> ErrorCodes { get; init; } = [];

    /// <summary>The widget's data-action, when set.</summary>
    public string? Action { get; init; }

    public string? Hostname { get; init; }

    [JsonPropertyName("challenge_ts")]
    public DateTimeOffset? ChallengeTimestamp { get; init; }

    /// <summary>
    /// Whether to accept the submission, after this site's settings: verdict pass, or review with
    /// UnsureHandling = Mark, or the service was unreachable with FailOpen on.
    /// </summary>
    public bool Accepted { get; init; }

    /// <summary>Accepted, but the checks weren't sure: deliver it marked, e.g. "[Unsure]" in the mail subject.</summary>
    public bool IsUnsure => Accepted && Verdict == IntaShieldConstants.Verdicts.Review;

    /// <summary>Intastellar wasn't reached; <see cref="Accepted"/> follows FailOpen.</summary>
    public bool ServiceUnavailable => ErrorCodes.Contains(IntaShieldConstants.ErrorCodes.ServiceUnavailable);

    /// <summary>The keys aren't set yet, so nothing was checked.</summary>
    public bool NotConfigured => ErrorCodes.Contains(IntaShieldConstants.ErrorCodes.NotConfigured);
}
