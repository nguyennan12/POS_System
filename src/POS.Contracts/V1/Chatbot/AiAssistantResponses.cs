namespace POS.Contracts.V1.Chatbot;

public sealed record AskAiResponse(
    string Reply,
    DateTimeOffset CreatedAt,
    string? Summary = null,
    int SummarizedHistoryCount = 0,
    POS.Contracts.V1.AI.AiOrderProposalResponse? OrderProposal = null);
