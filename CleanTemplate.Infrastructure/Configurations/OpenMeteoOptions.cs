using System.ComponentModel.DataAnnotations;

namespace CleanTemplate.DataAccess.Configurations;

/// <summary>
/// Strongly typed view of the "OpenMeteo" section in appsettings.json. The values here are the
/// defaults; appsettings.json or an environment variable (OpenMeteo__MaxRetryAttempts=5)
/// overrides them. The attributes are checked at startup, so a typo stops the app straight
/// away rather than failing on the first request.
/// </summary>
internal sealed class OpenMeteoOptions
{
    public const string SectionName = "OpenMeteo";

    [Required]
    public Uri BaseUrl { get; init; } = new("https://api.open-meteo.com");

    /// <summary>The longest a caller can wait, across every attempt and the waits between them.</summary>
    [Range(typeof(TimeSpan), "00:00:00.010", "00:05:00")]
    public TimeSpan TotalTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>The longest a single attempt can take. Keep it well below TotalTimeout.</summary>
    [Range(typeof(TimeSpan), "00:00:00.010", "00:05:00")]
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(4);

    /// <summary>Retries AFTER the first attempt, so 3 means up to 4 requests.</summary>
    [Range(1, 10)]
    public int MaxRetryAttempts { get; init; } = 3;

    /// <summary>The wait before the first retry. It roughly doubles each time after that.</summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:01:00")]
    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>How many attempts the breaker must see before it is allowed to open.</summary>
    [Range(2, 1000)]
    public int CircuitMinimumThroughput { get; init; } = 10;

    /// <summary>How long the circuit stays open before a trial request is let through.</summary>
    [Range(typeof(TimeSpan), "00:00:00.500", "01:00:00")]
    public TimeSpan CircuitBreakDuration { get; init; } = TimeSpan.FromSeconds(15);
}
