using POS.Application.Abstractions.AI;
using POS.Application.Abstractions.Messaging;

namespace POS.Application.UseCases.AI.Queries.AskAi;

public sealed record AskAiQuery(
    string Message,
    IReadOnlyList<AiConversationTurn> History,
    string? Summary = null,
    int HistoryMessageLimit = 6) : IQuery<AskAiResult>;

public sealed record AskAiResult(string Reply, string? Summary, int SummarizedHistoryCount,
    POS.Contracts.V1.AI.AiOrderProposalResponse? OrderProposal = null);
