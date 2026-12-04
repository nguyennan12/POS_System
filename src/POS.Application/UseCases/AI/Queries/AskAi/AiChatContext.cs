using System.Text;
using POS.Application.Abstractions.AI;

namespace POS.Application.UseCases.AI.Queries.AskAi;

internal static class AiChatContext
{
    // Legacy request validation only; summaries are no longer generated or sent to the model.
    internal const int MaxSummaryLength = 2400;
    private const int MaxHistoryMessages = 6;
    private const int HistoryByteBudget = 12000;

    internal static int GetWindowStart(IReadOnlyList<AiConversationTurn> history, int messageLimit)
    {
        var limit = Math.Clamp(messageLimit, 2, MaxHistoryMessages);
        var start = history.Count;
        var available = history.Count;
        var bytes = 0;
        for (var index = history.Count - 1; index >= 0; index--)
        {
            bytes += MessageBytes(history[index]);
            if (bytes > HistoryByteBudget || history.Count - index > limit)
                break;

            available = index;
            if (history[index].Role == "user")
                start = index;
        }

        // Prefer a window that begins with a complete exchange.
        return start == history.Count ? available : start;
    }

    private static int MessageBytes(AiConversationTurn turn) =>
        Encoding.UTF8.GetByteCount(turn.Content ?? "") + 32;
}
