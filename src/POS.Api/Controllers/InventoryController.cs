using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using POS.Api.Extensions;
using POS.Api.Mappings;
using POS.Application.UseCases.Inventory.Stock.Commands.DisposeStock;
using POS.Domain.Common;
using POS.Application.UseCases.Inventory.Stock.Queries.GetInventorySummary;
using POS.Application.UseCases.Inventory.Stock.Queries.GetStockAlerts;
using POS.Application.UseCases.Inventory.Stock.Queries.GetStockBatches;
using POS.Application.UseCases.Inventory.Stock.Queries.GetStockTransactions;
using POS.Application.UseCases.Inventory.StockIn.Commands.CancelStockInVoucher;
using POS.Application.UseCases.Inventory.StockIn.Commands.CompleteStockInVoucher;
using POS.Application.UseCases.Inventory.StockIn.Commands.CreateStockInVoucher;
using POS.Application.UseCases.Inventory.StockIn.Commands.ImportStockInVoucher;
using POS.Application.UseCases.Inventory.StockIn.Queries.GetStockInVoucherById;
using POS.Application.UseCases.Inventory.StockIn.Queries.GetStockInVouchers;
using POS.Application.UseCases.Inventory.StockIn.Queries.PreviewStockInVoucher;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Inventory;

namespace POS.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/inventory")]
public class InventoryController(ISender mediator) : ControllerBase
{
  // ── Stock-In Vouchers ─────────────────────────────────────────────────────


  /// [T30] Lấy danh sách phiếu nhập kho phân trang.
  /// </summary>
  [HttpGet("stock-in")]
  public async Task<ActionResult<ApiResponse<PagedResponse<StockInVoucherSummaryResponse>>>> GetStockInVouchers(
      [FromQuery] StockInVoucherFilterRequest request,
      CancellationToken cancellationToken)
  {
    var result = await mediator.Send(
        new GetStockInVouchersQuery(
            request.SupplierId,
            request.Status,
            request.From,
            request.To,
            request.PageNumber,
            request.PageSize,
            request.StoreId),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);

    var paged = result.Value!;
    return Ok(ApiResponse<PagedResponse<StockInVoucherSummaryResponse>>.Ok(
        new PagedResponse<StockInVoucherSummaryResponse>(
            paged.Items.Select(v => v.ToResponse()).ToList().AsReadOnly(),
            paged.PageNumber,
            paged.PageSize,
            paged.TotalCount)));
  }


  /// [T30] Lấy chi tiết phiếu nhập kho theo ID.
  /// </summary>
  [HttpGet("stock-in/{id:guid}")]
  public async Task<ActionResult<ApiResponse<StockInVoucherDetailResponse>>> GetStockInVoucherById(
      Guid id,
      CancellationToken cancellationToken)
  {
    var result = await mediator.Send(new GetStockInVoucherByIdQuery(id), cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return Ok(ApiResponse<StockInVoucherDetailResponse>.Ok(result.Value!.ToResponse()));
  }


  /// [T30] Tạo phiếu nhập kho mới (trạng thái Draft).
  /// </summary>
  [HttpPost("stock-in")]
  public async Task<ActionResult<ApiResponse<StockInVoucherDetailResponse>>> CreateStockInVoucher(
      [FromBody] CreateStockInVoucherRequest request,
      CancellationToken cancellationToken)
  {
    var items = request.Items
        .Select(i => new StockInItemInput(i.SkuId, i.Qty, i.UnitPrice, i.BatchNo, i.ExpiryDate))
        .ToList()
        .AsReadOnly();

    var result = await mediator.Send(
        new CreateStockInVoucherCommand(request.SupplierId, items, request.Note),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);

    return CreatedAtAction(
        nameof(GetStockInVoucherById),
        new { id = result.Value!.Id },
        ApiResponse<StockInVoucherDetailResponse>.Ok(result.Value!.ToResponse()));
  }


  /// [T30] Hoàn thành phiếu nhập: tăng tồn kho + tạo StockTransaction StockIn + tính giá vốn bình quân.
  /// </summary>
  [HttpPost("stock-in/{id:guid}/complete")]
  public async Task<ActionResult<ApiResponse<StockInVoucherDetailResponse>>> CompleteStockInVoucher(
      Guid id,
      CancellationToken cancellationToken)
  {
    var result = await mediator.Send(new CompleteStockInVoucherCommand(id), cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return Ok(ApiResponse<StockInVoucherDetailResponse>.Ok(result.Value!.ToResponse()));
  }


  /// [FIX-01] Hủy phiếu nhập kho ở trạng thái Draft sang Cancelled.
  /// </summary>
  [HttpPost("stock-in/{id:guid}/cancel")]
  public async Task<ActionResult<ApiResponse<StockInVoucherDetailResponse>>> CancelStockInVoucher(
      Guid id,
      CancellationToken cancellationToken)
  {
    var result = await mediator.Send(new CancelStockInVoucherCommand(id), cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return Ok(ApiResponse<StockInVoucherDetailResponse>.Ok(result.Value!.ToResponse()));
  }

  /// <summary>
  /// Xem trước bảng kê phiếu nhập kho từ file Excel trước khi nhập chính thức.
  /// </summary>
  [HttpPost("stock-in/bulk-import/preview")]
  [Consumes("multipart/form-data")]
  [RequestSizeLimit(10 * 1024 * 1024)]
  public async Task<ActionResult<ApiResponse<StockInImportPreviewResponse>>> PreviewBulkImportStockIn(
      IFormFile file,
      [FromForm] Guid supplierId,
      [FromForm] Guid? storeId = null,
      CancellationToken cancellationToken = default)
  {
    var fileValidation = ValidateExcelFile<StockInImportPreviewResponse>(file);
    if (fileValidation is not null) return fileValidation;

    if (supplierId == Guid.Empty)
    {
      return BadRequest(ApiResponse<StockInImportPreviewResponse>.Fail(new ApiError
      {
        Code = "StockInImport.SupplierRequired",
        Message = "Vui lòng chọn nhà cung cấp.",
        Type = ErrorType.Validation
      }));
    }

    using var memoryStream = new MemoryStream();
    await file.CopyToAsync(memoryStream, cancellationToken);

    var result = await mediator.Send(
        new PreviewStockInVoucherQuery(
            storeId,
            supplierId,
            memoryStream.ToArray(),
            file.FileName,
            file.Length),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return Ok(ApiResponse<StockInImportPreviewResponse>.Ok(result.Value!.ToResponse()));
  }

  /// <summary>
  /// Nhập kho hàng loạt từ file Excel bảng kê giao hàng của Nhà Cung Cấp.
  /// </summary>
  [HttpPost("stock-in/bulk-import")]
  [Consumes("multipart/form-data")]
  [RequestSizeLimit(10 * 1024 * 1024)]
  public async Task<ActionResult<ApiResponse<ImportStockInVoucherResponse>>> BulkImportStockIn(
      IFormFile file,
      [FromForm] Guid supplierId,
      [FromForm] string? note = null,
      [FromForm] bool autoComplete = true,
      [FromForm] Guid? storeId = null,
      CancellationToken cancellationToken = default)
  {
    var fileValidation = ValidateExcelFile<ImportStockInVoucherResponse>(file);
    if (fileValidation is not null) return fileValidation;

    if (supplierId == Guid.Empty)
    {
      return BadRequest(ApiResponse<ImportStockInVoucherResponse>.Fail(new ApiError
      {
        Code = "StockInImport.SupplierRequired",
        Message = "Vui lòng chọn nhà cung cấp.",
        Type = ErrorType.Validation
      }));
    }

    using var memoryStream = new MemoryStream();
    await file.CopyToAsync(memoryStream, cancellationToken);

    var result = await mediator.Send(
        new ImportStockInVoucherCommand(
            storeId,
            supplierId,
            memoryStream.ToArray(),
            file.FileName,
            note,
            autoComplete),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return Ok(ApiResponse<ImportStockInVoucherResponse>.Ok(result.Value!.ToResponse()));
  }

  private BadRequestObjectResult? ValidateExcelFile<T>(IFormFile? file)
  {
    if (file is null || file.Length == 0)
    {
      return BadRequest(ApiResponse<T>.Fail(new ApiError
      {
        Code = "StockInImport.EmptyFile",
        Message = "File tải lên không có dữ liệu hoặc rỗng.",
        Type = ErrorType.Validation
      }));
    }

    var ext = Path.GetExtension(file.FileName);
    if (!ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase) &&
        !ext.Equals(".xls", StringComparison.OrdinalIgnoreCase))
    {
      return BadRequest(ApiResponse<T>.Fail(new ApiError
      {
        Code = "StockInImport.InvalidExtension",
        Message = "Chỉ chấp nhận file Excel (.xlsx, .xls).",
        Type = ErrorType.Validation
      }));
    }

    const long maxSizeBytes = 10L * 1024 * 1024;
    if (file.Length > maxSizeBytes)
    {
      return BadRequest(ApiResponse<T>.Fail(new ApiError
      {
        Code = "StockInImport.FileTooLarge",
        Message = "Kích thước file vượt quá giới hạn 10 MB.",
        Type = ErrorType.Validation
      }));
    }

    return null;
  }

  // ── Inventory Summary (T31) ───────────────────────────────────────────────


  /// [T31] Lấy tồn kho hiện tại phân trang với bộ lọc SKU/Category/Search.
  /// </summary>
  [HttpGet("")]
  [HttpGet("stock")]
  public async Task<ActionResult<ApiResponse<PagedResponse<StockEntryResponse>>>> GetInventorySummary(
      [FromQuery] InventoryFilterRequest request,
      CancellationToken cancellationToken)
  {
    var result = await mediator.Send(
        new GetInventorySummaryQuery(
            request.SkuId,
            request.CategoryId,
            request.Search,
            request.PageNumber,
            request.PageSize,
            request.StoreId,
            request.OnlyAlerts),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);

    var paged = result.Value!;
    return Ok(ApiResponse<PagedResponse<StockEntryResponse>>.Ok(
        new PagedResponse<StockEntryResponse>(
            paged.Items.Select(e => e.ToResponse()).ToList().AsReadOnly(),
            paged.PageNumber,
            paged.PageSize,
            paged.TotalCount)));
  }


  /// [T31] Lấy danh sách cảnh báo tồn kho: min-stock và hàng cận ngày hết hạn.
  /// </summary>
  [HttpGet("alerts")]
  [HttpGet("stock/alerts")]
  public async Task<ActionResult<ApiResponse<PagedResponse<StockAlertResponse>>>> GetStockAlerts(
      [FromQuery] int nearExpiryDays = 30,
      [FromQuery] int pageNumber = 1,
      [FromQuery] int pageSize = 20,
      [FromQuery] Guid? storeId = null,
      CancellationToken cancellationToken = default)
  {
    if (nearExpiryDays < 0 || nearExpiryDays > 3650)
      return this.ToActionResult(Result.Failure(new Error(ErrorType.Validation, "Inventory.InvalidExpiryDays", "Ngày hết hạn phải từ 0 đến 3650.")));

    pageNumber = Math.Max(1, pageNumber);
    pageSize = Math.Min(100, Math.Max(1, pageSize));

    var result = await mediator.Send(
        new GetStockAlertsQuery(nearExpiryDays, pageNumber, pageSize, storeId), cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);

    var paged = result.Value!;
    return Ok(ApiResponse<PagedResponse<StockAlertResponse>>.Ok(
        new PagedResponse<StockAlertResponse>(
            paged.Items.Select(a => a.ToResponse()).ToList().AsReadOnly(),
            paged.PageNumber,
            paged.PageSize,
            paged.TotalCount)));
  }


  /// [T31] Lấy danh sách lô hàng (StockBatch) với bộ lọc theo SKU và hạn dùng.
  /// </summary>
  [HttpGet("batches")]
  [HttpGet("stock/batches")]
  public async Task<ActionResult<ApiResponse<PagedResponse<StockBatchResponse>>>> GetStockBatches(
      [FromQuery] BatchFilterRequest request,
      CancellationToken cancellationToken)
  {
    var pageNumber = Math.Max(1, request.PageNumber);
    var pageSize = Math.Min(100, Math.Max(1, request.PageSize));

    var result = await mediator.Send(
        new GetStockBatchesQuery(request.SkuId, request.ExpiryBefore, pageNumber, pageSize, request.StoreId),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);

    var paged = result.Value!;
    return Ok(ApiResponse<PagedResponse<StockBatchResponse>>.Ok(
        new PagedResponse<StockBatchResponse>(
            paged.Items.Select(b => b.ToResponse()).ToList().AsReadOnly(),
            paged.PageNumber,
            paged.PageSize,
            paged.TotalCount)));
  }


  /// [T31] Lấy lịch sử giao dịch kho phân trang.
  /// </summary>
  [HttpGet("transactions")]
  [HttpGet("stock/transactions")]
  public async Task<ActionResult<ApiResponse<PagedResponse<StockTransactionResponse>>>> GetStockTransactions(
      [FromQuery] Guid? skuId,
      [FromQuery] string? type,
      [FromQuery] int pageNumber = 1,
      [FromQuery] int pageSize = 20,
      [FromQuery] Guid? storeId = null,
      CancellationToken cancellationToken = default)
  {
    pageNumber = Math.Max(1, pageNumber);
    pageSize = Math.Min(100, Math.Max(1, pageSize));

    var result = await mediator.Send(
        new GetStockTransactionsQuery(skuId, type, pageNumber, pageSize, storeId),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);

    var paged = result.Value!;
    return Ok(ApiResponse<PagedResponse<StockTransactionResponse>>.Ok(
        new PagedResponse<StockTransactionResponse>(
            paged.Items.Select(t => t.ToResponse()).ToList().AsReadOnly(),
            paged.PageNumber,
            paged.PageSize,
            paged.TotalCount)));
  }


  /// [T31] Xuất hủy hàng hóa (Dispose), trừ kho và ghi StockTransaction Dispose.
  /// </summary>
  [HttpPost("dispose")]
  [HttpPost("stock/dispose")]
  public async Task<ActionResult<ApiResponse<StockTransactionResponse>>> DisposeStock(
      [FromBody] DisposeStockRequest request,
      CancellationToken cancellationToken)
  {
    var result = await mediator.Send(
        new DisposeStockCommand(request.SkuId, request.Qty, request.Note, request.BatchId),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return Ok(ApiResponse<StockTransactionResponse>.Ok(result.Value!.ToResponse()));
  }
}
