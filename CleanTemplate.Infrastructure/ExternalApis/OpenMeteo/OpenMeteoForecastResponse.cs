using System.Text.Json.Serialization;

namespace CleanTemplate.DataAccess.ExternalApis.OpenMeteo;

// These records mirror the provider's JSON. Refit deserialises with System.Text.Json.
// "required" makes a missing field fail loudly instead of arriving as a silent null or 0.

internal sealed record OpenMeteoForecastResponse
{
    [JsonPropertyName("latitude")]
    public required double Latitude { get; init; }

    [JsonPropertyName("longitude")]
    public required double Longitude { get; init; }

    [JsonPropertyName("timezone")]
    public required string Timezone { get; init; }

    [JsonPropertyName("daily")]
    public required OpenMeteoDaily Daily { get; init; }
}

/// <summary>
/// Open-Meteo returns columns, not rows: index 0 of every array is the first day,
/// index 1 the second, and so on. OpenMeteoWeatherService turns them into one object per day.
/// </summary>
internal sealed record OpenMeteoDaily
{
    [JsonPropertyName("time")]
    public required DateOnly[] Time { get; init; }

    [JsonPropertyName("weather_code")]
    public required int?[] WeatherCode { get; init; }

    [JsonPropertyName("temperature_2m_max")]
    public required double?[] TemperatureMax { get; init; }

    [JsonPropertyName("temperature_2m_min")]
    public required double?[] TemperatureMin { get; init; }
}
