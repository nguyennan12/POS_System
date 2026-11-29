namespace POS.Application.Abstractions.AI;

public sealed class AiModelException(
    string code,
    string safeMessage,
    int statusCode,
    TimeSpan? retryAfter = null) : Exception(safeMessage)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}
