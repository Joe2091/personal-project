using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace CleanTemplate.Tests;

/// <summary>
/// Runs the real app in memory and replaces only the network. Refit, the Polly pipeline and
/// the error mapping are all the production ones, so that is what the tests exercise.
/// </summary>
internal sealed class WeatherApiFactory(
    Func<int, CancellationToken, Task<HttpResponseMessage>> provider,
    params (string Key, string Value)[] settings) : WebApplicationFactory<Program>
{
    public StubProvider Provider { get; } = new(provider);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Short waits keep the tests quick. A test can override any of them.
        builder.UseSetting("OpenMeteo:RetryBaseDelay", "00:00:00.001");
        foreach (var (key, value) in settings)
        {
            builder.UseSetting($"OpenMeteo:{key}", value);
        }

        // The primary handler is the innermost one, the part that opens a connection. Refit sets its
        // own, so this has to run last; ConfigureTestServices runs after Program.cs.
        builder.ConfigureTestServices(services => services.ConfigureAll<HttpClientFactoryOptions>(
            options => options.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = Provider)));
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

/// <summary>Stands in for Open-Meteo. The callback receives the attempt number, starting at 1.</summary>
internal sealed class StubProvider(
    Func<int, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    private int _calls;

    public int Calls => _calls;
    public Uri? LastUri { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastUri = request.RequestUri;
        var response = await respond(Interlocked.Increment(ref _calls), cancellationToken);
        response.RequestMessage = request; // Real handlers set this, and Refit relies on it.
        return response;
    }
}
