using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CleanTemplate.Application.DTOs;
using Microsoft.AspNetCore.Mvc;
using static CleanTemplate.Tests.WeatherApiFactory;

namespace CleanTemplate.Tests;

public class WeatherForecastTests
{
    private const string Url = "/weatherforecast?latitude=53.35&longitude=-6.26&days=2";

    private const string TwoDays = """
        {
          "latitude": 53.35, "longitude": -6.26, "timezone": "Europe/Dublin",
          "daily": {
            "time": ["2026-12-27", "2026-12-28"],
            "weather_code": [0, 61],
            "temperature_2m_max": [9.5, 11],
            "temperature_2m_min": [2.1, null]
          }
        }
        """;

    private static Task<HttpResponseMessage> Ok() => Task.FromResult(Json(HttpStatusCode.OK, TwoDays));

    private static Task<HttpResponseMessage> Fail(HttpStatusCode status) =>
        Task.FromResult(Json(status, """{"error":true,"reason":"stub"}"""));

    [Fact]
    public async Task Maps_the_provider_response_to_our_contract()
    {
        await using var app = new WeatherApiFactory((_, _) => Ok());

        var forecast = await app.CreateClient().GetFromJsonAsync<WeatherForecastDto>(Url);

        Assert.NotNull(forecast);
        Assert.Equal("Europe/Dublin", forecast.Timezone);
        Assert.Equal(
            [
                new DailyForecastDto(new DateOnly(2026, 12, 27), 2.1, 9.5, "Clear"),
                new DailyForecastDto(new DateOnly(2026, 12, 28), null, 11, "Rain")
            ],
            forecast.Days);
    }

    [Fact]
    public async Task Sends_the_expected_request_whatever_the_server_culture()
    {
        // German writes 53,35. The provider needs 53.35.
        var original = CultureInfo.DefaultThreadCurrentCulture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            await using var app = new WeatherApiFactory((_, _) => Ok());
            await app.CreateClient().GetAsync(Url);

            var uri = app.Provider.LastUri!;
            var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
            Assert.Equal("https://api.open-meteo.com/v1/forecast", uri.GetLeftPart(UriPartial.Path));
            Assert.Equal("53.35", query["latitude"]);
            Assert.Equal("-6.26", query["longitude"]);
            Assert.Equal("2", query["forecast_days"]);
            Assert.Equal("weather_code,temperature_2m_max,temperature_2m_min", query["daily"]);
            Assert.Equal("auto", query["timezone"]);
        }
        finally
        {
            CultureInfo.DefaultThreadCurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("latitude=91&longitude=0")]
    [InlineData("latitude=0&longitude=-181")]
    [InlineData("latitude=0&longitude=0&days=17")]
    [InlineData("longitude=0")]
    public async Task Rejects_bad_input_without_calling_the_provider(string query)
    {
        await using var app = new WeatherApiFactory((_, _) => Ok());

        var response = await app.CreateClient().GetAsync($"/weatherforecast?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, app.Provider.Calls);
    }

    [Fact]
    public async Task Retries_temporary_failures_until_one_succeeds()
    {
        await using var app = new WeatherApiFactory((attempt, _) => attempt switch
        {
            1 => Fail(HttpStatusCode.ServiceUnavailable),
            2 => throw new HttpRequestException("connection reset"),
            _ => Ok()
        });

        var response = await app.CreateClient().GetAsync(Url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, app.Provider.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, 4)] // the first try plus three retries
    [InlineData(HttpStatusCode.BadRequest, 1)] // our fault, so repeating it is pointless
    public async Task Provider_errors_become_502(HttpStatusCode upstream, int expectedCalls)
    {
        await using var app = new WeatherApiFactory((_, _) => Fail(upstream));

        await AssertProblem(app, HttpStatusCode.BadGateway);
        Assert.Equal(expectedCalls, app.Provider.Calls);
    }

    [Theory]
    [InlineData(3600, 1)] // longer than the total timeout, so waiting is pointless
    [InlineData(0, 4)] // short enough to wait for
    public async Task Rate_limiting_becomes_503_and_long_waits_are_not_attempted(int retryAfterSeconds, int expectedCalls)
    {
        await using var app = new WeatherApiFactory(async (_, _) =>
        {
            var response = await Fail(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSeconds));
            return response;
        }, ("TotalTimeout", "00:00:03"));

        await AssertProblem(app, HttpStatusCode.ServiceUnavailable);
        Assert.Equal(expectedCalls, app.Provider.Calls);
    }

    [Theory]
    [InlineData("<html>not json</html>")]
    [InlineData("{}")]
    [InlineData("""{"latitude":1,"longitude":1,"timezone":"GMT","daily":{"time":["2026-12-27"],"weather_code":[],"temperature_2m_max":[],"temperature_2m_min":[]}}""")]
    public async Task Unusable_bodies_become_502(string body)
    {
        await using var app = new WeatherApiFactory((_, _) => Task.FromResult(Json(HttpStatusCode.OK, body)));

        await AssertProblem(app, HttpStatusCode.BadGateway);
    }

    [Fact]
    public async Task An_unreachable_provider_becomes_503()
    {
        await using var app = new WeatherApiFactory((_, _) => throw new HttpRequestException("no route"));

        await AssertProblem(app, HttpStatusCode.ServiceUnavailable);
        Assert.Equal(4, app.Provider.Calls);
    }

    [Fact]
    public async Task Slow_attempts_are_cut_off_and_retried_then_become_504()
    {
        await using var app = new WeatherApiFactory(
            async (_, ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return await Ok();
            },
            ("AttemptTimeout", "00:00:00.050"), ("MaxRetryAttempts", "1"));

        await AssertProblem(app, HttpStatusCode.GatewayTimeout);
        Assert.Equal(2, app.Provider.Calls);
    }

    [Fact]
    public async Task A_body_that_stalls_after_the_headers_is_also_retried()
    {
        await using var app = new WeatherApiFactory(
            (attempt, _) => attempt == 1
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StalledContent() })
                : Ok(),
            ("AttemptTimeout", "00:00:00.200"));

        var response = await app.CreateClient().GetAsync(Url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, app.Provider.Calls);
    }

    [Fact]
    public async Task The_total_timeout_limits_all_attempts_together()
    {
        await using var app = new WeatherApiFactory(
            (_, _) => Fail(HttpStatusCode.ServiceUnavailable),
            ("RetryBaseDelay", "00:00:30"), ("TotalTimeout", "00:00:00.300"));

        await AssertProblem(app, HttpStatusCode.GatewayTimeout);
        Assert.Equal(1, app.Provider.Calls);
    }

    [Fact]
    public async Task The_circuit_opens_after_repeated_failures_and_stops_calling_the_provider()
    {
        await using var app = new WeatherApiFactory(
            (_, _) => Fail(HttpStatusCode.InternalServerError),
            ("CircuitMinimumThroughput", "4"));

        await AssertProblem(app, HttpStatusCode.BadGateway); // four failed attempts open the circuit
        await AssertProblem(app, HttpStatusCode.ServiceUnavailable); // refused by Polly

        Assert.Equal(4, app.Provider.Calls);
    }

    [Fact]
    public void Invalid_settings_stop_the_app_at_startup()
    {
        using var app = new WeatherApiFactory((_, _) => Ok(), ("MaxRetryAttempts", "0"));

        Assert.ThrowsAny<Exception>(() => app.CreateClient());
    }

    private static async Task AssertProblem(WeatherApiFactory app, HttpStatusCode expected)
    {
        var response = await app.CreateClient().GetAsync(Url);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Contains("weather provider", problem!.Detail);
    }

    /// <summary>Headers arrive, the body never does.</summary>
    private sealed class StalledContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override Task SerializeToStreamAsync(
            Stream stream, TransportContext? context, CancellationToken cancellationToken) =>
            Task.Delay(Timeout.Infinite, cancellationToken);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
