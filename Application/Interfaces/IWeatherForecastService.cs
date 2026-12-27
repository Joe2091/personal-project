using CleanTemplate.Application.DTOs;

namespace CleanTemplate.Application.Interfaces;

/// <summary>
/// The "port" the controller depends on. Nothing here mentions HTTP, Refit or Polly:
/// the implementation lives in the DataAccess project and could be swapped for another
/// provider, or a cache, without touching the controller.
/// </summary>
public interface IWeatherForecastService
{
    /// <exception cref="Exceptions.ExternalServiceException">The provider could not give a usable answer.</exception>
    Task<WeatherForecastDto> GetForecastAsync(
        double latitude, double longitude, int days, CancellationToken cancellationToken);
}
