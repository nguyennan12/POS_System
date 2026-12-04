using Microsoft.EntityFrameworkCore;
using POS.Application.Abstractions.Persistence;
using POS.Domain.AI.Orders;
namespace POS.Infrastructure.Persistence.Repositories;
public sealed class AiOrderProposalRepository(AppDbContext db) : IAiOrderProposalRepository
{
    public Task<AiOrderProposal?> GetAsync(Guid id, CancellationToken ct) =>
        db.Set<AiOrderProposal>().Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == id, ct);
    public void Add(AiOrderProposal proposal) => db.Set<AiOrderProposal>().Add(proposal);
}
