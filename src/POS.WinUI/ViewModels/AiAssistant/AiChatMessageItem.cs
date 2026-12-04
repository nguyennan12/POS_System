namespace POS.WinUI.ViewModels.AiAssistant;

public sealed record AiChatMessageItem(
    string Content,
    bool IsUser,
    string TimeLabel,
    bool IsError = false,
    Guid? ExchangeId = null,
    AiOrderProposalViewModel? OrderProposal = null);
