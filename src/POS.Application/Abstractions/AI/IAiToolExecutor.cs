namespace POS.Application.Abstractions.AI;

public interface IAiToolExecutor
{
    Task<AiToolResult> ExecuteAsync(AiToolCall call, CancellationToken cancellationToken);

    Task<AiToolResult> RejectAsync(AiToolCall call, CancellationToken cancellationToken);
}
