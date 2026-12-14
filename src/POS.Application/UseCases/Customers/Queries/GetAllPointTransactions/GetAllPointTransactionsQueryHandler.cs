using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;
using POS.Domain.Customers.Enums;

namespace POS.Application.UseCases.Customers.Queries.GetAllPointTransactions;

internal sealed class GetAllPointTransactionsQueryHandler(ICustomerRepository customerRepository)
    : IQueryHandler<GetAllPointTransactionsQuery, PagedPointTransactionList>
{
    public async Task<Result<PagedPointTransactionList>> Handle(
        GetAllPointTransactionsQuery request,
        CancellationToken cancellationToken)
    {
        PointTransactionType? transactionType = null;
        if (!string.IsNullOrWhiteSpace(request.Type) && Enum.TryParse<PointTransactionType>(request.Type, true, out var parsedType))
        {
            transactionType = parsedType;
        }

        var (items, totalCount) = await customerRepository.GetAllPointTransactionsPagedAsync(
            request.CustomerId,
            request.From,
            request.To,
            transactionType,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        var dtos = items.Select(t => new PointTransactionDto(
            t.Id,
            t.CustomerId,
            t.Points,
            t.Type.ToString(),
            t.OrderId,
            t.Note,
            t.CreatedAt,
            t.Customer?.Name,
            t.Customer?.Phone
        )).ToList();

        return Result<PagedPointTransactionList>.Success(new PagedPointTransactionList(
            dtos,
            totalCount,
            request.PageNumber,
            request.PageSize));
    }
}
