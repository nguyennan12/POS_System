using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;

namespace POS.Application.UseCases.Customers.Queries.GetAllPointTransactions;

public record GetAllPointTransactionsQuery(
    Guid? CustomerId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Type = null,
    int PageNumber = 1,
    int PageSize = 20
) : IQuery<PagedPointTransactionList>, IRequirePermission
{
    public string RequiredPermission => "customers:read";
}
