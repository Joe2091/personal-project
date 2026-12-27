namespace CleanTemplate.Application.DTOs;

// DTOs are the shapes OUR API returns. They are deliberately separate from the
// provider's JSON shape (see OpenMeteoForecastResponse in the DataAccess project),
// so a change at the provider does not silently change our public contract.

/// <summary>A multi-day forecast for one location.</summary>
public sealed record WeatherForecastDto(
    double Latitude,
    double Longitude,
    string Timezone,
    IReadOnlyList<DailyForecastDto> Days);

/// <summary>One day. Temperatures are null when the provider has no value for that day.</summary>
public sealed record DailyForecastDto(
    DateOnly Date,
    double? MinTemperatureC,
    double? MaxTemperatureC,
    string Summary);
