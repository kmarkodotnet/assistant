namespace FamilyOs.Application.Common.Errors;

public sealed class TooManyRequestsException : DomainException
{
    public int RetryAfterSeconds { get; }

    public TooManyRequestsException(string userMessage, int retryAfterSeconds)
        : base($"TooManyRequests: {userMessage}", userMessage)
    {
        RetryAfterSeconds = retryAfterSeconds;
    }
}
