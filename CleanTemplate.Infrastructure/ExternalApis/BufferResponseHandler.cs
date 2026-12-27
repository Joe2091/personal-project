namespace CleanTemplate.DataAccess.ExternalApis;

/// <summary>
/// Downloads the whole response body before handing the response back.
/// </summary>
/// <remarks>
/// Why it exists: Refit asks HttpClient to return as soon as the HEADERS arrive and reads the
/// body afterwards. By then the Polly pipeline has finished, so a body that stalls halfway
/// would not be timed out or retried. Registered inside the pipeline, this handler makes the
/// body part of the attempt. That suits small JSON payloads; don't use it for large downloads.
/// </remarks>
internal sealed class BufferResponseHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        try
        {
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }
}
