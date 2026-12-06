using POS.Domain.AI.Orders;
namespace POS.Application.Abstractions.Persistence;
public interface IAiOrderProposalRepository
{
    Task<AiOrderProposal?> GetAsync(Guid id, CancellationToken ct);
    void Add(AiOrderProposal proposal);
}
