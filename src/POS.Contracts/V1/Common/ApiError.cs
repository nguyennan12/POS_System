using POS.Domain.Common;

namespace POS.Contracts.V1.Common;

public class ApiError
{
    public string Code { get; set; } = "INTERNAL_ERROR";
    public string Message { get; set; } = "Đã có lỗi xảy ra.";
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public ErrorType Type { get; set; } = ErrorType.Unexpected;
    public Dictionary<string, string[]>? ValidationErrors { get; set; }
    public Guid? ProposalId { get; set; }
    public int? CurrentRevision { get; set; }
    public POS.Contracts.V1.AI.AiOrderProposalResponse? UpdatedProposal { get; set; }
}
