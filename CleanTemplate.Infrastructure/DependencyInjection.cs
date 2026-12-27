using CleanTemplate.Application.Interfaces;
using CleanTemplate.DataAccess.Configurations;
using CleanTemplate.DataAccess.ExternalApis;
using CleanTemplate.DataAccess.ExternalApis.OpenMeteo;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using Refit;

namespace CleanTemplate.DataAccess;

/// <summary>
/// Everything needed to talk to the outside world is wired up here, so Program.cs only has to
/// call AddDataAccess(). START HERE to see how Refit and Polly fit together.
/// </summary>
/// <remarks>
/// The path of one request:
/// <code>
/// WeatherForecastController
///   -> IWeatherForecastService (OpenMeteoWeatherService)
///     -> IOpenMeteoApi          Refit turns the method call into an HttpRequestMessage
///       -> Polly pipeline       total timeout > retry > circuit breaker > attempt timeout
///         -> BufferResponseHandler
///           -> network          https://api.open-meteo.com
/// </code>
/// </remarks>
public static class DependencyInjection
{
    public static IServiceCollection AddDataAccess(this IServiceCollection services)
    {
        // STEP 1 - SETTINGS. Bind the "OpenMeteo" config section and validate it at startup.
        services.AddOptions<OpenMeteoOptions>()
            .BindConfiguration(OpenMeteoOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddTransient<BufferResponseHandler>();

        // STEP 2 - REFIT. Registers IOpenMeteoApi so it can be injected anywhere.
        // Underneath it is a normal IHttpClientFactory client, which pools connections and
        // refreshes DNS for us. Avoid "new HttpClient()" per request: it can exhaust sockets.
        //
        // Most tutorials show AddRefitClient<T>(). Since Refit 17 that lives in a separate package
        // (Refit.HttpClientFactory.Reflection); AddRefitGeneratedClient is the reflection-free version.
        var openMeteoClient = services.AddRefitGeneratedClient<IOpenMeteoApi>(OpenMeteoJsonContext.Default)
            .ConfigureHttpClient((provider, client) =>
            {
                client.BaseAddress = provider.GetRequiredService<IOptions<OpenMeteoOptions>>().Value.BaseUrl;

                // HttpClient has its own 100 second timeout. Turn it off so that Polly is the
                // only thing deciding when to give up.
                client.Timeout = Timeout.InfiniteTimeSpan;
            });

        // STEP 3 - POLLY. AddResilienceHandler comes from Microsoft.Extensions.Http.Resilience,
        // the official bridge between Polly v8 and HttpClient. It replaces the older
        // Microsoft.Extensions.Http.Polly package and its AddPolicyHandler method.
        //
        // For real projects, AddStandardResilienceHandler() gives you a similar pipeline in
        // one line. It is spelled out here so that you can see each part.
        openMeteoClient.AddResilienceHandler("open-meteo", (pipeline, context) =>
        {
            var options = context.ServiceProvider.GetRequiredService<IOptions<OpenMeteoOptions>>().Value;

            // ORDER MATTERS. The first strategy added is the outermost, wrapping all the rest.
            pipeline
                // 3a. Total timeout: a hard limit on the whole operation, retries included.
                .AddTimeout(options.TotalTimeout)

                // 3b. Retry: try again after failures that are likely to be temporary. The
                // Http* options already know which ones: network errors, attempt timeouts,
                // HTTP 5xx, 408 and 429. Other 4xx responses are not retried, because
                // sending the same bad request again cannot help.
                //
                // A Retry-After header from the provider sets the wait. If it asks for longer than
                // our total timeout (a used-up daily quota can mean hours), ShouldHandle skips the
                // retry, so the caller hears straight away instead of waiting for nothing.
                //
                // This client only sends GETs, which are safe to repeat. Before adding a
                // POST, call DisableForUnsafeHttpMethods() on these options, or a retry
                // could create something twice.
                .AddRetry(new HttpRetryStrategyOptions
                {
                    ShouldHandle = args => ValueTask.FromResult(
                        HttpClientResiliencePredicates.IsTransient(args.Outcome)
                        && RetryAfter(args.Outcome.Result) < options.TotalTimeout),
                    MaxRetryAttempts = options.MaxRetryAttempts,
                    Delay = options.RetryBaseDelay,
                    // 0.5s, 1s, 2s... gives a struggling server more room each time.
                    BackoffType = DelayBackoffType.Exponential,
                    // Randomises the waits so that many clients don't all retry in step.
                    UseJitter = true
                })

                // 3c. Circuit breaker: if at least half of the attempts in the last 30 seconds
                // failed, stop calling for a while and fail immediately. That protects our
                // threads and gives the provider time to recover. It sits inside the retry, so
                // it counts every attempt. Retry ignores the "circuit is open" error.
                //
                // Its state is shared by all requests, which is why it can see a pattern.
                .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                {
                    FailureRatio = 0.5,
                    SamplingDuration = TimeSpan.FromSeconds(30),
                    MinimumThroughput = options.CircuitMinimumThroughput,
                    BreakDuration = options.CircuitBreakDuration
                })

                // 3d. Attempt timeout: gives up on ONE slow attempt, so that retry can start
                // another while there is still time left in the total timeout.
                .AddTimeout(options.AttemptTimeout);
        });

        // Added after the resilience handler, so it runs INSIDE it, once per attempt.
        openMeteoClient.AddHttpMessageHandler<BufferResponseHandler>();

        // STEP 4 - OUR SERVICE. Controllers ask for the interface and get this implementation.
        services.AddTransient<IWeatherForecastService, OpenMeteoWeatherService>();

        return services;
    }

    // The header holds either a number of seconds or a date.
    private static TimeSpan RetryAfter(HttpResponseMessage? response) => response?.Headers.RetryAfter switch
    {
        { Delta: { } delta } => delta,
        { Date: { } date } => date - DateTimeOffset.UtcNow,
        _ => TimeSpan.Zero
    };
}
