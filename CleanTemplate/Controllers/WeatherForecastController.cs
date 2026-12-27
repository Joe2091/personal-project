using System.ComponentModel.DataAnnotations;
using CleanTemplate.Application.DTOs;
using CleanTemplate.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CleanTemplate.Controllers;

/// <summary>
/// Our local API. The controller only handles HTTP concerns: read and validate the input,
/// call the service, return the result. It does not know the data comes from Open-Meteo.
/// </summary>
[ApiController] // Returns 400 with details automatically when the validation attributes below fail.
[Route("[controller]")] // [controller] becomes the class name without "Controller": /weatherforecast
public class WeatherForecastController(IWeatherForecastService weather) : ControllerBase
{
    /// <summary>Daily forecast for a location. Example: /weatherforecast?latitude=53.35&amp;longitude=-6.26&amp;days=3</summary>
    [HttpGet(Name = "GetWeatherForecast")]
    [ProducesResponseType<WeatherForecastDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<WeatherForecastDto>> Get(
        // [BindRequired] rejects a missing value; without it, a missing double would become 0.
        [BindRequired, FromQuery, Range(-90.0, 90.0)] double latitude,
        [BindRequired, FromQuery, Range(-180.0, 180.0)] double longitude,
        [FromQuery, Range(1, 16)] int days = 5, // 16 is the provider's maximum.
        // ASP.NET Core cancels this if the caller disconnects, which stops the outgoing call too.
        CancellationToken cancellationToken = default)
        => Ok(await weather.GetForecastAsync(latitude, longitude, days, cancellationToken));
}
