# CleanTemplate: a .NET 10 API using Refit and Polly

A small local Web API that gets real forecasts from [Open-Meteo](https://open-meteo.com/en/docs), a public
weather API that needs no key for non-commercial use.

- **Refit** turns a C# interface into the HTTP client for the public API.
- **Polly** handles that API being slow or down: timeouts, retries and a circuit breaker.

## Run it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
dotnet run --project CleanTemplate --launch-profile http
curl "http://localhost:5077/weatherforecast?latitude=53.35&longitude=-6.26&days=3"
```

You can also send the requests in `CleanTemplate/CleanTemplate.http` from Visual Studio, Rider or VS Code.
The OpenAPI description is at `http://localhost:5077/openapi/v1.json`.

Run the tests with `dotnet test`. They replace the network with a stub, so they work offline.

## Where to read

The code comments explain the setup. This order follows one request:

1. `CleanTemplate/Program.cs`: starts the app.
2. `CleanTemplate/Controllers/WeatherForecastController.cs`: the local endpoint.
3. `CleanTemplate.Infrastructure/DependencyInjection.cs`: **the main file**, where Refit and Polly are set up step by step.
4. `CleanTemplate.Infrastructure/ExternalApis/OpenMeteo/IOpenMeteoApi.cs`: the Refit interface.
5. `CleanTemplate.Infrastructure/ExternalApis/OpenMeteo/OpenMeteoWeatherService.cs`: mapping and error translation.
6. `CleanTemplate/Middleware/ExternalServiceExceptionHandler.cs`: failures become HTTP responses.

## When the public API fails

| What happens | What Polly does | What the caller gets |
| --- | --- | --- |
| 5xx or 408 | Retries up to 3 times, waiting longer each time | 502 if it never recovers |
| 429 (request limit reached) | Retries, unless told to wait longer than the total timeout | 503 |
| Another 4xx, or an unreadable body | Nothing, as a retry would not help | 502 |
| Cannot connect | Retries | 503 if it never recovers |
| Too slow | Cuts the attempt off at 4 seconds and retries, 15 seconds in total | 504 |
| Most recent calls failed | Opens the circuit: no calls for 15 seconds | 503 immediately |

**Try it:** point the app at a port where nothing is listening, then call the endpoint a few times. The first
calls are slow because of the retries. Then the circuit opens and they fail at once.

```bash
OpenMeteo__BaseUrl=http://localhost:9 dotnet run --project CleanTemplate --launch-profile http
```

The limits are in the `OpenMeteo` section of `CleanTemplate/appsettings.json`.
