using System.Text.Json;
using MediatR;
using POS.Application.Abstractions.AI;
using POS.Application.Abstractions.Auth;
using POS.Application.UseCases.AI.Tools.Common;
using POS.Application.UseCases.Customers.Queries.GetCustomers;
using static POS.Application.UseCases.AI.Tools.Common.AiToolArgumentReader;

namespace POS.Application.UseCases.AI.Tools.Customers;

public sealed record CustomerSearchToolItem(Guid CustomerId, string FullName, string? PhoneSuffix);

public sealed class SearchCustomersToolHandler(ISender sender, IStoreAccessPolicy storeAccess) : IAiToolHandler
{
    private static readonly HashSet<string> AllowedProperties = ["phone", "name", "barcode", "limit", "phoneSuffix"];

    public string Name => AiToolNames.SearchCustomers;

    public async Task<AiToolExecutionResult> ExecuteAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        if (!EnsureAllowedProperties(arguments, AllowedProperties, out var error) ||
            !TryReadOptionalString(arguments, "phone", 30, out var phone, out error) ||
            !TryReadOptionalString(arguments, "name", 100, out var name, out error) ||
            !TryReadOptionalString(arguments, "phoneSuffix", 4, out var phoneSuffix, out error) ||
            !TryReadOptionalString(arguments, "barcode", 100, out var barcode, out error) ||
            !TryReadOptionalInt(arguments, "limit", 10, 1, 20, out var limit, out error))
            return error!;

        if (phone is null && name is null && barcode is null)
            return AiToolErrors.InvalidArgument("Cần cung cấp số điện thoại, tên hoặc mã vạch của khách hàng.");
        if (phoneSuffix is not null && (name is null || phoneSuffix.Length != 4 || !phoneSuffix.All(char.IsAsciiDigit)))
            return AiToolErrors.InvalidArgument("Cần tên khách hàng và đúng bốn chữ số cuối.");

        var store = storeAccess.EnforceStoreAccess();
        if (store.IsFailure)
            return AiToolErrors.FromDomainError(store.Error);

        var result = await sender.Send(new GetCustomersQuery(phone, name, barcode, PageSize: limit)
        {
            ScopedStoreId = store.Value,
            PhoneSuffix = phoneSuffix
        }, cancellationToken);
        if (result.IsFailure)
            return AiToolErrors.FromDomainError(result.Error);

        var page = result.Value!;
        var customers = page.Items.Select(customer => new CustomerSearchToolItem(
            customer.Id,
            customer.Name,
            page.TotalCount > 1 && customer.Phone is { Length: > 4 } number ? number[^4..] : null)).ToArray();
        return AiToolExecutionResult.Ok(customers, customers.Length) with { TotalCount = page.TotalCount };
    }
}
