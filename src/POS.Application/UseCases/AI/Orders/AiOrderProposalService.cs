using Microsoft.Extensions.Logging;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Orders.Mappings;
using POS.Application.UseCases.Orders.Services;
using POS.Application.UseCases.Promotions;
using POS.Application.UseCases.Promotions.Services;
using POS.Contracts.V1.AI;
using POS.Domain.AI.Orders;
using POS.Domain.Auditing;
using POS.Domain.Common;
using POS.Domain.Employees;
using POS.Domain.Employees.Enums;
using POS.Domain.Orders;
using POS.Domain.Products;
using POS.Domain.Products.Enums;

namespace POS.Application.UseCases.AI.Orders;

public sealed class AiOrderProposalService(
    IAiOrderProposalRepository proposals, ISkuRepository skus, IStockEntryRepository stocks,
    IShiftRepository shifts, IEmployeeRepository employees, ICustomerRepository customers,
    IOrderRepository orders, IPromotionPreviewService preview, ICartCalculationService calculation,
    IStoreAccessPolicy storeAccess, ICurrentUser user, IUnitOfWork uow, IAuditLogRepository audit,
    ILogger<AiOrderProposalService> logger, IPermissionRepository permissions, IProductPlacementRepository? placements = null)
{
    public async Task<Result<IReadOnlyList<AiOrderCandidate>>> SearchAsync(Guid id, string search, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(search) || search.Length > 100)
            return Invalid("AI_ORDER_INVALID_SEARCH", "Nhập tên, mã SKU hoặc barcode tối đa 100 ký tự.");
        var context = await ContextAsync(ct);
        if (context.IsFailure) return context.Error;
        var p = await proposals.GetAsync(id, ct);
        if (p is null || p.EmployeeId != user.EmployeeId || p.StoreId != context.Value!.StoreId)
            return new Error(ErrorType.NotFound, "AI_ORDER_NOT_FOUND", "Không tìm thấy đề xuất.");
        if (!p.Editable || p.ExpiresAt <= DateTime.UtcNow)
            return Invalid("AI_ORDER_INVALID_STATE", "Đề xuất không còn sửa được.");
        return Result<IReadOnlyList<AiOrderCandidate>>.Success(await CandidatesAsync(p.StoreId, search.Trim(), ct));
    }
    public async Task<Result<AiOrderOutcome>> PrepareAsync(PrepareAiOrderRequest request, CancellationToken ct)
    {
        if (request.Items is null || request.Items.Count is < 1 or > 50 || request.Note?.Length > 500 ||
            request.Items.Any(i => i is null || string.IsNullOrWhiteSpace(i.Query) || i.Query.Length > 100 ||
                i.Quantity <= 0 || i.Quantity > 1000000 || decimal.Round(i.Quantity, 3) != i.Quantity))
            return Invalid("AI_ORDER_INVALID_INPUT", "Cần 1–50 mặt hàng, số lượng hợp lệ tối đa 3 chữ số thập phân.");
        var context = await ContextAsync(ct);
        if (context.IsFailure) return context.Error;
        var shift = context.Value!;
        if (request.CustomerId.HasValue)
        {
            var customer = await customers.GetByIdAsync(request.CustomerId.Value, ct);
            if (customer is null || !customer.Customer.IsActive || !await customers.HasOrdersAtStoreAsync(customer.Customer.Id, shift.StoreId, ct))
                return Invalid("AI_ORDER_CUSTOMER_INVALID", "Khách hàng không thuộc chi nhánh hiện tại.");
        }
        var proposal = new AiOrderProposal(user.EmployeeId!.Value, shift.StoreId, shift.Id,
            request.CustomerId, request.Note, DateTime.UtcNow.AddMinutes(10));
        foreach (var input in request.Items)
        {
            var item = new AiOrderProposalItem(proposal.Id, input.Query.Trim(), input.Quantity);
            var candidates = await CandidatesAsync(shift.StoreId, item.OriginalQuery, ct);
            var sku = candidates.Count == 1 ? await skus.GetByIdWithProductAsync(candidates[0].SkuId, ct) : null;
            item.Resolve(sku, 0, candidates.Count > 1 ? AiOrderResolution.Ambiguous : AiOrderResolution.NotFound);
            proposal.Items.Add(item);
        }
        var refreshed = await RefreshAsync(proposal, ct);
        if (refreshed.IsFailure) return refreshed.Error;
        proposals.Add(proposal);
        await AuditAsync(proposal, "AiOrderPrepared", null, ct);
        await uow.SaveChangesAsync(ct);
        return await EnrichAsync(new AiOrderOutcome(await MapAsync(proposal, ct)), proposal.StoreId, ct);
    }

    public async Task<Result<AiOrderOutcome>> ExecuteAsync(Guid id, int? revision, string operation,
        Guid? itemId, Guid? skuId, CancellationToken ct)
    {
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                var result = await ExecuteCoreAsync(id, revision, operation, itemId, skuId, ct);
                // Only retry a rolled-back serialization decision. Every attempt reloads owner,
                // live permissions, proposal and shift; a committed proposal returns the same order.
                if (operation == "confirm" && attempt < 2 && result.IsFailure &&
                    result.Error.Code == "Persistence.ConcurrentModification") continue;
                return result;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) when (operation == "confirm")
        {
            // ExecuteSerializableAsync has already disposed/rolled back and cleared tracked writes.
            try
            {
                await audit.AddAsync(AuditLog.AiOrderOperation(id, user.StoreId, user.EmployeeId,
                    "AiOrderConfirmFailed", "AI_ORDER_CONFIRM_FAILED"), ct);
                await uow.SaveChangesAsync(ct);
            }
            catch (Exception ex) { logger.LogError("Cannot audit AI order failure: {ErrorType}", ex.GetType().Name); }
            throw;
        }
    }

    private async Task<Result<AiOrderOutcome>> ExecuteCoreAsync(Guid id, int? revision, string operation,
        Guid? itemId, Guid? skuId, CancellationToken ct)
    {
        var result = await uow.ExecuteSerializableAsync<AiOrderOutcome>(async token =>
        {
            var store = storeAccess.EnforceStoreAccess();
            if (store.IsFailure) return store.Error;
            var p = await proposals.GetAsync(id, token);
            if (p is null || p.EmployeeId != user.EmployeeId || p.StoreId != store.Value)
                return new Error(ErrorType.NotFound, "AI_ORDER_NOT_FOUND", "Không tìm thấy đề xuất.");
            var identity = await ValidateIdentityAsync(token);
            if (identity.IsFailure) return identity.Error;
            if (operation == "confirm" && p.Status == AiOrderProposalStatus.Committed)
            {
                var existing = await orders.GetByIdWithDetailsAsync(p.CommittedOrderId!.Value, token);
                if (existing is null) return Invalid("AI_ORDER_NOT_FOUND", "Không tìm thấy đơn đã tạo.");
                return new AiOrderOutcome(await MapAsync(p, token), existing.ToDetailDto());
            }
            if (p.Expire(DateTime.UtcNow)) await AuditAsync(p, "AiOrderExpired", null, token);
            if (operation == "get")
            {
                await uow.SaveChangesAsync(token);
                return new AiOrderOutcome(await MapAsync(p, token));
            }
            if (p.Status == AiOrderProposalStatus.Expired)
                return await ConflictAsync(p, "AI_ORDER_EXPIRED", "Đề xuất đã hết hạn. Hãy tạo đề xuất mới.", token);
            if (revision != p.Revision)
                return await ConflictAsync(p, "AI_ORDER_REVISION_CONFLICT", "Đề xuất đã thay đổi. Kiểm tra lại trước khi xác nhận.", token);
            if (!p.Editable)
                return await ConflictAsync(p, "AI_ORDER_INVALID_STATE", "Đề xuất không còn sửa được.", token);
            if (operation == "reject")
            {
                p.Reject(); await AuditAsync(p, "AiOrderRejected", null, token);
                await uow.SaveChangesAsync(token); return new AiOrderOutcome(await MapAsync(p, token));
            }
            var context = await ContextAsync(token);
            if (context.IsFailure) return context.Error;
            if (context.Value!.Id != p.ShiftId)
                return Invalid("AI_ORDER_SHIFT_CHANGED", "Ca bán hàng đã thay đổi. Hãy tạo đề xuất mới.");
            if (operation == "select")
            {
                var item = p.Items.FirstOrDefault(i => i.Id == itemId);
                var sku = skuId.HasValue ? await skus.GetByIdWithProductAsync(skuId.Value, token) : null;
                // An explicit SKU selection from the authenticated catalog is allowed; Gemini has no selection tool.
                if (item is null || !ValidSku(sku, p.StoreId))
                    return Invalid("AI_ORDER_INVALID_SELECTION", "SKU không hợp lệ tại chi nhánh.");
                item.Resolve(sku, 0, AiOrderResolution.Resolved, selected: true);
                var refreshed = await RefreshAsync(p, token);
                if (refreshed.IsFailure) return refreshed.Error;
                await AuditAsync(p, "AiOrderItemSelected", null, token);
                await uow.SaveChangesAsync(token); return new AiOrderOutcome(await MapAsync(p, token));
            }
            if (p.Status != AiOrderProposalStatus.Pending)
                return await ConflictAsync(p, "AI_ORDER_NEEDS_SELECTION", "Chọn đủ sản phẩm và kiểm tra tồn trước khi xác nhận.", token);
            var oldPrices = p.Items.ToDictionary(i => i.Id, i => i.UnitPriceSnapshot);
            var oldTotal = p.PreviewTotal;
            var validation = await RefreshAsync(p, token);
            if (validation.IsFailure) return validation.Error;
            if (p.Status != AiOrderProposalStatus.Pending)
                return await ConflictAsync(p, "AI_ORDER_STOCK_CHANGED", "Tồn kho hoặc trạng thái sản phẩm đã thay đổi.", token);
            if (p.Items.Any(i => oldPrices[i.Id] != i.UnitPriceSnapshot))
                return await ConflictAsync(p, "AI_ORDER_PRICE_CHANGED", "Giá đã thay đổi. Hãy xác nhận lại giá mới.", token);
            if (oldTotal != p.PreviewTotal)
                return await ConflictAsync(p, "AI_ORDER_TOTAL_CHANGED", "Ưu đãi hoặc thuế đã thay đổi. Hãy xác nhận lại tổng mới.", token);
            if (p.CustomerId.HasValue)
            {
                var customer = await customers.GetByIdAsync(p.CustomerId.Value, token);
                if (customer is null || !customer.Customer.IsActive || !await customers.HasOrdersAtStoreAsync(customer.Customer.Id, p.StoreId, token))
                    return Invalid("AI_ORDER_CUSTOMER_INVALID", "Khách hàng không còn hợp lệ.");
            }
            var order = Order.CreateDraft(p.StoreId, p.ShiftId, p.EmployeeId, p.CustomerId, note: p.Note);
            var resolved = await skus.GetByIdsWithProductAsync(p.Items.Select(i => i.ResolvedSkuId!.Value), token);
            foreach (var group in p.Items.GroupBy(i => i.ResolvedSkuId!.Value))
                order.AddOrUpdateItem(resolved.Single(s => s.Id == group.Key), group.Sum(i => i.RequestedQty));
            var calculated = await calculation.RecalculateAsync(order, null, token);
            if (calculated.IsFailure) return calculated.Error;
            if (order.GrandTotal != p.PreviewTotal)
            {
                p.Refresh(order.Subtotal, order.DiscountTotal, order.TaxTotal, order.GrandTotal);
                return await ConflictAsync(p, "AI_ORDER_TOTAL_CHANGED", "Tổng tiền đã thay đổi. Hãy xác nhận lại.", token);
            }
            await orders.AddAsync(order, token);
            p.Commit(order.Id, DateTime.UtcNow);
            await AuditAsync(p, "AiOrderConfirmed", null, token);
            await uow.SaveChangesAsync(token);
            var saved = await orders.GetByIdWithDetailsAsync(order.Id, token);
            return new AiOrderOutcome(await MapAsync(p, token), saved!.ToDetailDto());
        }, ct);
        if (result.IsFailure && operation == "confirm")
        {
            // The failed transaction was rolled back; audit separately, without prompt or payload.
            await audit.AddAsync(AuditLog.AiOrderOperation(id, user.StoreId, user.EmployeeId,
                "AiOrderConfirmFailed", result.Error.Code), ct);
            await uow.SaveChangesAsync(ct);
        }
        if (result.IsSuccess)
            return await EnrichAsync(result.Value!, user.StoreId ?? Guid.Empty, ct);
        return result;
    }

    private async Task<Result<Shift>> ContextAsync(CancellationToken ct)
    {
        if (user.EmployeeId is null) return new Error(ErrorType.Unauthorized, "AI_ORDER_UNAUTHORIZED", "Cần đăng nhập.");
        var identity = await ValidateIdentityAsync(ct);
        if (identity.IsFailure) return identity.Error;
        var employee = identity.Value!;
        var store = storeAccess.EnforceStoreAccess();
        if (store.IsFailure) return store.Error;
        if (!employee.IsChainOwner && employee.StoreId != store.Value)
            return new Error(ErrorType.Forbidden, "AI_ORDER_STORE_DENIED", "Không có quyền tại chi nhánh.");
        var shiftCount = await shifts.CountOpenShiftsForEmployeeAsync(store.Value, employee.Id, ct);
        if (shiftCount > 1)
            return Invalid("AI_ORDER_SHIFT_AMBIGUOUS", "Bạn có nhiều ca đang mở. Hãy đóng ca dư trước khi tạo đề xuất AI.");
        var shift = await shifts.GetOpenShiftAsync(store.Value, cancellationToken: ct, employeeId: employee.Id);
        if (shift is null || shift.Status != ShiftStatus.Open || shift.StoreId != store.Value || shift.EmployeeId != employee.Id)
            return Invalid("AI_ORDER_SHIFT_REQUIRED", "Cần mở ca bán hàng của bạn tại chi nhánh hiện tại.");
        return shift;
    }

    private async Task<Result<Employee>> ValidateIdentityAsync(CancellationToken ct)
    {
        var employee = user.EmployeeId.HasValue ? await employees.GetByIdAsync(user.EmployeeId.Value, ct) : null;
        if (employee is null || !employee.IsActive || employee.IsLocked(DateTime.UtcNow))
            return new Error(ErrorType.Unauthorized, "AI_ORDER_UNAUTHORIZED", "Tài khoản không còn hoạt động.");
        if (!employee.IsChainOwner && employee.StoreId != user.StoreId)
            return new Error(ErrorType.Forbidden, "AI_ORDER_STORE_DENIED", "Nhân viên không còn thuộc chi nhánh này.");
        // A write confirmation must see permission revocation immediately, independently of the pipeline cache.
        var codes = await permissions.GetPermissionCodesAsync(employee.RoleId, ct);
        if (!codes.Contains("orders:create_own", StringComparer.OrdinalIgnoreCase))
            return new Error(ErrorType.Forbidden, "AI_ORDER_FORBIDDEN", "Không còn quyền tạo đơn hàng.");
        return employee;
    }

    private static bool ValidSku(Sku? sku, Guid store) => sku is { IsActive: true, Product.Status: ProductStatus.Active }
        && sku.StoreId == store && sku.Product.StoreId == store;

    private async Task<IReadOnlyList<AiOrderCandidate>> CandidatesAsync(Guid store, string query, CancellationToken ct)
    {
        // Exact barcode/code take precedence. Search is store-scoped and bounded by the catalog query.
        var exact = await skus.GetByBarcodeWithProductAsync(query, store, ct);
        if (ValidSku(exact, store)) return [Candidate(exact!)];
        var codes = await skus.GetBySkuCodesAsync([query], store, ct);
        var matches = codes.Values.Where(s => ValidSku(s, store)).ToArray();
        if (matches.Length > 0) return matches.Select(Candidate).ToArray();
        var catalog = await skus.GetPosCatalogAsync(store, null, query, 1, 20, ct, matchVietnameseWithoutAccents: true);
        var normalized = Retrieval.AiRetrievalText.Normalize(query);
        var exactNames = catalog.Items.Where(s => Retrieval.AiRetrievalText.Normalize(s.ProductName) == normalized).ToArray();
        if (exactNames.Length > 0)
            return exactNames.Select(s => new AiOrderCandidate(s.SkuId, s.ProductName, s.SkuCode, s.Barcode, s.SellPrice)).ToArray();
        return catalog.Items.Select(s => new AiOrderCandidate(s.SkuId, s.ProductName, s.SkuCode, s.Barcode, s.SellPrice)).ToArray();
    }
    private static AiOrderCandidate Candidate(Sku s) => new(s.Id, s.Product.Name, s.SkuCode, s.Barcode, s.SellPrice);

    private async Task<Result> RefreshAsync(AiOrderProposal p, CancellationToken ct)
    {
        var ids = p.Items.Where(i => i.ResolvedSkuId.HasValue).Select(i => i.ResolvedSkuId!.Value).Distinct().ToArray();
        var found = (await skus.GetByIdsWithProductAsync(ids, ct)).ToDictionary(s => s.Id);
        var stock = await stocks.GetBySkuIdsAsync(ids, p.StoreId, ct);
        foreach (var item in p.Items.Where(i => i.ResolvedSkuId.HasValue))
        {
            var id = item.ResolvedSkuId!.Value;
            found.TryGetValue(id, out var sku);
            var qty = stock.TryGetValue(id, out var entry) ? entry.QtyOnHand : 0;
            var required = p.Items.Where(i => i.ResolvedSkuId == id).Sum(i => i.RequestedQty);
            item.Resolve(sku, qty, !ValidSku(sku, p.StoreId) ? AiOrderResolution.Inactive :
                qty < required ? AiOrderResolution.InsufficientStock : AiOrderResolution.Resolved);
        }
        var items = p.Items.Where(i => i.Resolution == AiOrderResolution.Resolved)
            .GroupBy(i => i.ResolvedSkuId!.Value).Select(g => new PromotionPreviewCartItem(g.Key, g.Sum(i => i.RequestedQty))).ToArray();
        if (items.Length == 0) { p.Refresh(0, 0, 0, 0); return Result.Success(); }
        var result = await preview.PreviewCartAsync(new PromotionPreviewCart(items, p.CustomerId, null), ct);
        if (result.IsFailure) return result.Error;
        var v = result.Value!; p.Refresh(v.Subtotal, v.TotalDiscount, v.TaxTotal, v.GrandTotal);
        return Result.Success();
    }

    private async Task<AiOrderProposalResponse> MapAsync(AiOrderProposal p, CancellationToken ct)
    {
        var items = new List<AiOrderProposalItemResponse>();
        foreach (var i in p.Items)
            items.Add(new(i.Id, i.OriginalQuery, i.RequestedQty, i.ResolvedSkuId, i.ProductNameSnapshot,
                i.SkuCodeSnapshot, i.Resolution.ToString(), i.UnitPriceSnapshot, i.QtyOnHandSnapshot,
                p.Editable && i.Resolution != AiOrderResolution.Resolved ? await CandidatesAsync(p.StoreId, i.OriginalQuery, ct) : []));
        return new(p.Id, p.Status.ToString(), p.Revision, p.ExpiresAt, items, p.PreviewSubtotal,
            p.PreviewDiscount, p.PreviewTax, p.PreviewTotal, p.CommittedOrderId);
    }
    private async Task<Result<AiOrderOutcome>> ConflictAsync(AiOrderProposal p, string code, string message, CancellationToken ct)
    {
        await AuditAsync(p, "AiOrderConfirmFailed", code, ct);
        await uow.SaveChangesAsync(ct);
        return new AiOrderOutcome(await MapAsync(p, ct), ErrorCode: code, Message: message);
    }
    private Task AuditAsync(AiOrderProposal p, string action, string? code, CancellationToken ct) =>
        audit.AddAsync(AuditLog.AiOrderOperation(p.Id, p.StoreId, p.EmployeeId, action, code, p.CommittedOrderId), ct);
    private static Error Invalid(string code, string message) => new(ErrorType.Validation, code, message);

    private async Task<AiOrderOutcome> EnrichAsync(AiOrderOutcome outcome, Guid storeId, CancellationToken ct)
    {
        // Optional layout work runs after the order transaction; a layout failure cannot abort a draft.
        if (placements is null || storeId == Guid.Empty) return outcome;
        var items = outcome.Proposal.Items.ToArray();
        try
        {
            for (var index = 0; index < items.Length; index++)
            {
                if (items[index].SkuId is not { } sku) continue;
                var locations = await placements.GetActiveLocationsAsync(storeId, sku, ct);
                var location = locations.Locations.OrderByDescending(l => l.IsPrimary).FirstOrDefault();
                if (location is not null) items[index] = items[index] with { Location = $"{location.ZoneName} / {location.ShelfCode} / Tầng {location.LevelNumber}" };
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { logger.LogWarning("AI order location enrichment unavailable: {ErrorType}", ex.GetType().Name); }
        return outcome with { Proposal = outcome.Proposal with { Items = items } };
    }
}

