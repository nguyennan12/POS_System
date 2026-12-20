using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Excel;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Inventory.StockIn.Commands.ImportStockInVoucher;
using POS.Domain.Common;
using POS.Domain.Products;
using POS.Domain.Products.Enums;

namespace POS.Application.UseCases.Inventory.StockIn.Queries.PreviewStockInVoucher;

public class PreviewStockInVoucherQueryHandler(
    IExcelReader excelReader,
    ISkuRepository skuRepository,
    ISupplierRepository supplierRepository,
    IEmployeeRepository employeeRepository,
    IStoreAccessPolicy storeAccessPolicy,
    ICurrentUser currentUser) : IQueryHandler<PreviewStockInVoucherQuery, StockInImportPreviewResultDto>
{
    public async Task<Result<StockInImportPreviewResultDto>> Handle(
        PreviewStockInVoucherQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.EmployeeId is null)
            return StockInErrors.Unauthorized;

        var employee = await employeeRepository.GetByIdAsync(currentUser.EmployeeId.Value, cancellationToken);
        if (employee is null || !employee.IsActive)
            return StockInErrors.Unauthorized;

        var storeContext = storeAccessPolicy.EnforceStoreAccess(request.StoreId);
        if (storeContext.IsFailure) return storeContext.Error;
        var storeId = storeContext.Value;

        var supplier = await supplierRepository.GetByIdAsync(request.SupplierId, cancellationToken);
        if (supplier is null || !supplier.IsActive)
            return StockInErrors.SupplierNotFound;

        ExcelReadResult<StockInImportRowDto> readResult;
        try
        {
            readResult = excelReader.Read<StockInImportRowDto>(request.FileContent);
        }
        catch (Exception ex)
        {
            return Result<StockInImportPreviewResultDto>.Failure(
                new Error(ErrorType.Validation, "StockInImport.ParseError",
                    $"Không thể đọc file Excel: {ex.Message}"));
        }

        var errors = new List<string>(readResult.GlobalErrors);

        var parsedOkRows = readResult.Rows.Where(r => r.Errors.Count == 0).ToList();
        var skuCodes = parsedOkRows
            .Select(r => r.Item.SkuCode)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase);

        var barcodes = parsedOkRows
            .Select(r => r.Item.Barcode)
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Select(b => b!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase);

        var skuMapByCode = await skuRepository.GetBySkuCodesAsync(skuCodes, storeId, cancellationToken);
        var skuMapByBarcode = await skuRepository.GetByBarcodesAsync(barcodes, storeId, cancellationToken);

        var previewItems = new List<StockInImportPreviewRowResultDto>(readResult.Rows.Count);
        int validCount = 0;
        int errorCount = 0;
        decimal estimatedTotal = 0m;

        foreach (var rowResult in readResult.Rows)
        {
            var row = rowResult.Item;
            var prefix = $"Dòng {rowResult.RowNumber}:";

            if (rowResult.Errors.Count > 0)
            {
                var rowErr = string.Join("; ", rowResult.Errors);
                errors.Add($"{prefix} {rowErr}");
                errorCount++;
                previewItems.Add(new StockInImportPreviewRowResultDto(
                    rowResult.RowNumber, row.Barcode, row.SkuCode, null,
                    row.Qty, row.UnitPrice, null, row.BatchNo, row.ExpiryDate,
                    false, rowErr));
                continue;
            }

            Sku? sku = null;
            if (!string.IsNullOrWhiteSpace(row.SkuCode) && skuMapByCode.TryGetValue(row.SkuCode.Trim(), out var s1))
                sku = s1;
            else if (!string.IsNullOrWhiteSpace(row.Barcode) && skuMapByBarcode.TryGetValue(row.Barcode.Trim(), out var s2))
                sku = s2;

            string? validationError = null;
            if (sku is null || !sku.IsActive || sku.Product?.Status != ProductStatus.Active)
            {
                var identifier = !string.IsNullOrWhiteSpace(row.SkuCode)
                    ? $"Mã SKU '{row.SkuCode}'"
                    : $"Mã vạch '{row.Barcode}'";
                validationError = $"Không tìm thấy sản phẩm đang hoạt động với {identifier} trong cửa hàng.";
            }
            else if (row.Qty is null || row.Qty <= 0)
            {
                validationError = "Số lượng nhập phải lớn hơn 0.";
            }
            else if (row.UnitPrice is null || row.UnitPrice < 0)
            {
                validationError = "Đơn giá nhập không được âm.";
            }

            if (validationError is not null)
            {
                errors.Add($"{prefix} {validationError}");
                errorCount++;
                previewItems.Add(new StockInImportPreviewRowResultDto(
                    rowResult.RowNumber,
                    row.Barcode ?? sku?.Barcode,
                    row.SkuCode ?? sku?.SkuCode,
                    sku?.Product?.Name,
                    row.Qty,
                    row.UnitPrice,
                    null,
                    row.BatchNo,
                    row.ExpiryDate,
                    false,
                    validationError));
                continue;
            }

            var lineTotal = Math.Round(row.Qty!.Value * row.UnitPrice!.Value, 2);
            estimatedTotal += lineTotal;
            validCount++;

            previewItems.Add(new StockInImportPreviewRowResultDto(
                rowResult.RowNumber,
                sku!.Barcode,
                sku.SkuCode,
                sku.Product?.Name,
                row.Qty,
                row.UnitPrice,
                lineTotal,
                row.BatchNo?.Trim(),
                row.ExpiryDate,
                true,
                null));
        }

        return new StockInImportPreviewResultDto(
            FileName: request.FileName,
            FileSizeBytes: request.FileSizeBytes,
            SupplierId: supplier.Id,
            SupplierName: supplier.Name,
            TotalRows: readResult.Rows.Count,
            ValidRowsCount: validCount,
            ErrorRowsCount: errorCount,
            TotalEstimatedAmount: estimatedTotal,
            PreviewItems: previewItems.AsReadOnly(),
            Errors: errors.AsReadOnly());
    }
}
