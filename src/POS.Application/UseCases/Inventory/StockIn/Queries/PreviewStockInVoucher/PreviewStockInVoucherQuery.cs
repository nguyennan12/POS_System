using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;

namespace POS.Application.UseCases.Inventory.StockIn.Queries.PreviewStockInVoucher;

public record PreviewStockInVoucherQuery(
    Guid? StoreId,
    Guid SupplierId,
    byte[] FileContent,
    string FileName,
    long FileSizeBytes
) : IQuery<StockInImportPreviewResultDto>, IRequirePermission
{
    public string RequiredPermission => "stock_in_vouchers:manage";
}

public record StockInImportPreviewRowResultDto(
    int RowNumber,
    string? Barcode,
    string? SkuCode,
    string? ProductName,
    decimal? Qty,
    decimal? UnitPrice,
    decimal? TotalAmount,
    string? BatchNo,
    DateOnly? ExpiryDate,
    bool IsValid,
    string? ErrorMessage
);

public record StockInImportPreviewResultDto(
    string FileName,
    long FileSizeBytes,
    Guid SupplierId,
    string SupplierName,
    int TotalRows,
    int ValidRowsCount,
    int ErrorRowsCount,
    decimal TotalEstimatedAmount,
    IReadOnlyList<StockInImportPreviewRowResultDto> PreviewItems,
    IReadOnlyList<string> Errors
);
