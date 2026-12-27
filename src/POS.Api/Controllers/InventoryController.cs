using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using POS.Api.Extensions;
using POS.Api.Mappings;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Excel;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Inventory.Stock.Commands.DisposeStock;
using POS.Domain.Common;
using POS.Domain.Products;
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
  /// Xem trước dữ liệu file Excel bảng kê nhập kho trước khi chính thức tạo phiếu nhập.
  /// </summary>
  [HttpPost("stock-in/bulk-import/preview")]
  [Consumes("multipart/form-data")]
  [RequestSizeLimit(10 * 1024 * 1024)]
  [ProducesResponseType(typeof(ApiResponse<StockInImportPreviewResponse>), StatusCodes.Status200OK)]
  [ProducesResponseType(typeof(ApiResponse<StockInImportPreviewResponse>), StatusCodes.Status400BadRequest)]
  public async Task<ActionResult<ApiResponse<StockInImportPreviewResponse>>> PreviewBulkImportStockIn(
      IFormFile file,
      [FromForm] Guid supplierId,
      [FromServices] IExcelReader excelReader,
      [FromServices] ISkuRepository skuRepository,
      [FromServices] ISupplierRepository supplierRepository,
      [FromServices] IStoreAccessPolicy storeAccessPolicy,
      CancellationToken cancellationToken = default)
  {
    if (file is null || file.Length == 0)
    {
      return BadRequest(ApiResponse<StockInImportPreviewResponse>.Fail(new ApiError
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
      return BadRequest(ApiResponse<StockInImportPreviewResponse>.Fail(new ApiError
      {
        Code = "StockInImport.InvalidExtension",
        Message = "Chỉ chấp nhận file Excel (.xlsx, .xls).",
        Type = ErrorType.Validation
      }));
    }

    var storeResult = storeAccessPolicy.EnforceStoreAccess(null);
    if (storeResult.IsFailure)
      return this.ToActionResult(storeResult);
    var storeId = storeResult.Value;

    var supplier = await supplierRepository.GetByIdAsync(supplierId, cancellationToken);
    if (supplier is null || !supplier.IsActive)
    {
      return BadRequest(ApiResponse<StockInImportPreviewResponse>.Fail(new ApiError
      {
        Code = "StockInImport.SupplierNotFound",
        Message = "Không tìm thấy nhà cung cấp hoặc nhà cung cấp đã ngừng hoạt động.",
        Type = ErrorType.Validation
      }));
    }

    using var memoryStream = new MemoryStream();
    await file.CopyToAsync(memoryStream, cancellationToken);
    var fileBytes = memoryStream.ToArray();

    ExcelReadResult<StockInImportRowDto> readResult;
    try
    {
      readResult = excelReader.Read<StockInImportRowDto>(fileBytes);
    }
    catch (Exception ex)
    {
      return BadRequest(ApiResponse<StockInImportPreviewResponse>.Fail(new ApiError
      {
        Code = "StockInImport.ParseError",
        Message = $"Không thể đọc cấu trúc file Excel: {ex.Message}",
        Type = ErrorType.Validation
      }));
    }

    var allSkuCodes = readResult.Rows
        .Select(r => r.Item.SkuCode)
        .Where(c => !string.IsNullOrWhiteSpace(c))
        .Select(c => c!.Trim())
        .Distinct(StringComparer.OrdinalIgnoreCase);

    var skuMapByCode = await skuRepository.GetBySkuCodesAsync(allSkuCodes, storeId, cancellationToken);

    var allBarcodes = readResult.Rows
        .Select(r => r.Item.Barcode)
        .Where(b => !string.IsNullOrWhiteSpace(b))
        .Select(b => b!.Trim())
        .Distinct(StringComparer.OrdinalIgnoreCase);

    var skuMapByBarcode = await skuRepository.GetByBarcodesAsync(allBarcodes, storeId, cancellationToken);

    var errors = new List<string>(readResult.GlobalErrors);
    var previewItems = new List<StockInImportPreviewRowDto>(capacity: Math.Min(readResult.Rows.Count, 20));
    int validRowsCount = 0;
    int errorRowsCount = 0;
    decimal totalEstimatedAmount = 0m;

    foreach (var rowResult in readResult.Rows)
    {
      var row = rowResult.Item;
      var rowErrors = new List<string>(rowResult.Errors);

      Sku? sku = null;
      if (!string.IsNullOrWhiteSpace(row.SkuCode) && skuMapByCode.TryGetValue(row.SkuCode.Trim(), out var s1))
      {
        sku = s1;
      }
      else if (!string.IsNullOrWhiteSpace(row.Barcode) && skuMapByBarcode.TryGetValue(row.Barcode.Trim(), out var s2))
      {
        sku = s2;
      }

      if (sku is null)
      {
        var identifier = !string.IsNullOrWhiteSpace(row.SkuCode)
            ? $"Mã SKU '{row.SkuCode}'"
            : !string.IsNullOrWhiteSpace(row.Barcode)
                ? $"Mã vạch '{row.Barcode}'"
                : "thiếu Mã SKU / Mã vạch";
        rowErrors.Add($"Không tìm thấy sản phẩm ({identifier}) trong cửa hàng hiện tại.");
      }

      if (row.Qty is null || row.Qty <= 0)
        rowErrors.Add("Số lượng nhập phải lớn hơn 0.");

      if (row.UnitPrice is null || row.UnitPrice < 0)
        rowErrors.Add("Đơn giá nhập không được âm.");

      var isValid = rowErrors.Count == 0;
      decimal? lineTotal = (row.Qty is > 0 && row.UnitPrice is >= 0)
          ? row.Qty.Value * row.UnitPrice.Value
          : null;

      if (isValid)
      {
        validRowsCount++;
        totalEstimatedAmount += lineTotal ?? 0m;
      }
      else
      {
        errorRowsCount++;
        if (errors.Count < 30)
        {
          foreach (var err in rowErrors)
          {
            if (errors.Count >= 30) break;
            errors.Add($"Dòng {rowResult.RowNumber}: {err}");
          }
        }
      }

      if (previewItems.Count < 20)
      {
        previewItems.Add(new StockInImportPreviewRowDto(
            RowNumber: rowResult.RowNumber,
            Barcode: row.Barcode ?? sku?.Barcode,
            SkuCode: row.SkuCode ?? sku?.SkuCode,
            ProductName: sku?.Product?.Name,
            Qty: row.Qty,
            UnitPrice: row.UnitPrice,
            TotalAmount: lineTotal,
            BatchNo: row.BatchNo,
            ExpiryDate: row.ExpiryDate,
            IsValid: isValid,
            ErrorMessage: rowErrors.Count > 0 ? string.Join("; ", rowErrors) : null));
      }
    }

    var response = new StockInImportPreviewResponse(
        FileName: file.FileName,
        FileSizeBytes: file.Length,
        SupplierId: supplier.Id,
        SupplierName: supplier.Name,
        TotalRows: readResult.Rows.Count,
        ValidRowsCount: validRowsCount,
        ErrorRowsCount: errorRowsCount,
        TotalEstimatedAmount: totalEstimatedAmount,
        PreviewItems: previewItems.AsReadOnly(),
        Errors: errors.AsReadOnly());

    return Ok(ApiResponse<StockInImportPreviewResponse>.Ok(response));
  }

  /// <summary>
  /// Nhập kho hàng loạt từ file Excel bảng kê giao hàng của nhà cung cấp.
  /// </summary>
  [HttpPost("stock-in/bulk-import")]
  [Consumes("multipart/form-data")]
  [RequestSizeLimit(10 * 1024 * 1024)]
  [ProducesResponseType(typeof(ApiResponse<ImportStockInVoucherResponse>), StatusCodes.Status200OK)]
  [ProducesResponseType(typeof(ApiResponse<ImportStockInVoucherResponse>), StatusCodes.Status400BadRequest)]
  public async Task<ActionResult<ApiResponse<ImportStockInVoucherResponse>>> BulkImportStockIn(
      IFormFile file,
      [FromForm] Guid supplierId,
      [FromForm] string? note = null,
      [FromForm] bool autoComplete = true,
      CancellationToken cancellationToken = default)
  {
    if (file is null || file.Length == 0)
    {
      return BadRequest(ApiResponse<ImportStockInVoucherResponse>.Fail(new ApiError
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
      return BadRequest(ApiResponse<ImportStockInVoucherResponse>.Fail(new ApiError
      {
        Code = "StockInImport.InvalidExtension",
        Message = "Chỉ chấp nhận file Excel (.xlsx, .xls).",
        Type = ErrorType.Validation
      }));
    }

    using var memoryStream = new MemoryStream();
    await file.CopyToAsync(memoryStream, cancellationToken);
    var fileBytes = memoryStream.ToArray();

    var result = await mediator.Send(
        new ImportStockInVoucherCommand(
            StoreId: null,
            SupplierId: supplierId,
            FileContent: fileBytes,
            FileName: file.FileName,
            Note: note,
            AutoComplete: autoComplete),
        cancellationToken);

    if (result.IsFailure)
      return this.ToActionResult(result);

    var dto = result.Value!;
    var response = new ImportStockInVoucherResponse(
        VoucherId: dto.VoucherId,
        VoucherCode: dto.VoucherCode,
        TotalRows: dto.TotalRows,
        SuccessCount: dto.SuccessCount,
        FailureCount: dto.FailureCount,
        TotalAmount: dto.TotalAmount,
        Errors: dto.Errors);

    return Ok(ApiResponse<ImportStockInVoucherResponse>.Ok(response));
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
            request.StoreId),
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
      CancellationToken cancellationToken = default)
  {
    if (nearExpiryDays < 0 || nearExpiryDays > 3650)
      return this.ToActionResult(Result.Failure(new Error(ErrorType.Validation, "Inventory.InvalidExpiryDays", "Ngày hết hạn phải từ 0 đến 3650.")));

    pageNumber = Math.Max(1, pageNumber);
    pageSize = Math.Min(100, Math.Max(1, pageSize));

    var result = await mediator.Send(
        new GetStockAlertsQuery(nearExpiryDays, pageNumber, pageSize), cancellationToken);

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
        new GetStockBatchesQuery(request.SkuId, request.ExpiryBefore, pageNumber, pageSize),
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
      CancellationToken cancellationToken = default)
  {
    pageNumber = Math.Max(1, pageNumber);
    pageSize = Math.Min(100, Math.Max(1, pageSize));

    var result = await mediator.Send(
        new GetStockTransactionsQuery(skuId, type, pageNumber, pageSize),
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
