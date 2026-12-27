using Refit;

namespace CleanTemplate.DataAccess.ExternalApis.OpenMeteo;

/// <summary>
/// REFIT: you describe the remote API as an interface, and Refit's source generator writes
/// the HttpClient code (building the URL, sending, deserialising) at compile time.
/// There is no hand-written class implementing this interface.
/// </summary>
/// <remarks>
/// Open-Meteo is a free public weather API that needs no API key for non-commercial use.
/// Docs: https://open-meteo.com/en/docs
/// </remarks>
internal interface IOpenMeteoApi
{
    // The path is relative to the BaseAddress set in DependencyInjection.cs.
    // Query values that never change are written straight into the path. The method
    // parameters are added to them, with [AliasAs] mapping C# names to the provider's names.
    //
    // Returning Task<T> means Refit throws when a call fails:
    //   ApiException        - a response arrived, but it was not a 2xx or could not be parsed
    //   ApiRequestException - no response arrived; the real cause is in InnerException
    // (Return Task<IApiResponse<T>> instead if you would rather inspect failures than catch them.)
    [Get("/v1/forecast?daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto")]
    Task<OpenMeteoForecastResponse> GetDailyForecastAsync(
        [AliasAs("latitude")] double latitude,
        [AliasAs("longitude")] double longitude,
        [AliasAs("forecast_days")] int days,
        CancellationToken cancellationToken); // Not sent to the API; Refit uses it to cancel the call.
}
