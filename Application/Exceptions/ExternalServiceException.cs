namespace CleanTemplate.Application.Exceptions;

public enum ExternalServiceFailure
{
    /// <summary>The provider answered, but with an error or an unreadable body.</summary>
    BadResponse,

    /// <summary>We could not reach the provider, it is rate limiting us, or the circuit breaker is open.</summary>
    Unavailable,

    /// <summary>The provider was too slow.</summary>
    Timeout
}

/// <summary>
/// Library-neutral failure. The DataAccess project translates Refit and Polly exceptions
/// into this one, so the API project never needs to reference either library.
/// </summary>
public sealed class ExternalServiceException(
    ExternalServiceFailure failure, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public ExternalServiceFailure Failure { get; } = failure;
}
