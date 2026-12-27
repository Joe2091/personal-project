using System.Net;
using CleanTemplate.Application.DTOs;
using CleanTemplate.Application.Exceptions;
using CleanTemplate.Application.Interfaces;
using Polly.CircuitBreaker;
using Polly.Timeout;
using Refit;

namespace CleanTemplate.DataAccess.ExternalApis.OpenMeteo;

/// <summary>
/// The adapter between our application and Open-Meteo. It calls the Refit client, maps the
/// provider's shape to our DTO, and translates library exceptions into our own.
/// There is no retry code here: Polly already ran inside the HttpClient by the time an
/// exception reaches this class.
/// </summary>
internal sealed class OpenMeteoWeatherService(IOpenMeteoApi api) : IWeatherForecastService
{
    public async Task<WeatherForecastDto> GetForecastAsync(
        double latitude, double longitude, int days, CancellationToken cancellationToken)
    {
        try
        {
            var response = await api.GetDailyForecastAsync(latitude, longitude, days, cancellationToken);
            return Map(response);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // Our own caller hung up. That is not a provider failure, so report it as a cancellation.
            throw new OperationCanceledException(cancellationToken);
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
        {
            // Open-Meteo limits free use per IP address, per day.
            throw new ExternalServiceException(
                ExternalServiceFailure.Unavailable, "The weather provider's request limit has been reached.", ex);
        }
        catch (ApiException ex)
        {
            throw new ExternalServiceException(
                ExternalServiceFailure.BadResponse,
                $"The weather provider returned an unusable response (HTTP {(int)ex.StatusCode}).", ex);
        }
        catch (ApiRequestException ex)
        {
            // Refit wraps whatever the HttpClient threw, including Polly's exceptions.
            throw ex.InnerException switch
            {
                // Polly gave up waiting.
                TimeoutRejectedException => new ExternalServiceException(
                    ExternalServiceFailure.Timeout, "The weather provider took too long to respond.", ex),

                // Polly refused to send the request, because recent calls kept failing.
                BrokenCircuitException => new ExternalServiceException(
                    ExternalServiceFailure.Unavailable, "The weather provider is failing; calls are paused.", ex),

                // DNS failure, refused connection, TLS error and so on.
                _ => new ExternalServiceException(
                    ExternalServiceFailure.Unavailable, "The weather provider could not be reached.", ex)
            };
        }
    }

    private static WeatherForecastDto Map(OpenMeteoForecastResponse response)
    {
        var daily = response.Daily;

        // The arrays are only meaningful if they line up, so check before indexing into them.
        if (daily.WeatherCode.Length != daily.Time.Length
            || daily.TemperatureMin.Length != daily.Time.Length
            || daily.TemperatureMax.Length != daily.Time.Length)
        {
            throw new ExternalServiceException(
                ExternalServiceFailure.BadResponse, "The weather provider returned incomplete daily data.");
        }

        var days = daily.Time
            .Select((date, i) => new DailyForecastDto(
                date, daily.TemperatureMin[i], daily.TemperatureMax[i], Describe(daily.WeatherCode[i])))
            .ToList();

        return new WeatherForecastDto(response.Latitude, response.Longitude, response.Timezone, days);
    }

    // WMO weather codes, grouped. The full table is at https://open-meteo.com/en/docs
    private static string Describe(int? code) => code switch
    {
        0 => "Clear",
        1 or 2 => "Partly cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        >= 51 and <= 57 => "Drizzle",
        (>= 61 and <= 67) or (>= 80 and <= 82) => "Rain",
        (>= 71 and <= 77) or 85 or 86 => "Snow",
        >= 95 and <= 99 => "Thunderstorm",
        _ => "Unknown"
    };
}
