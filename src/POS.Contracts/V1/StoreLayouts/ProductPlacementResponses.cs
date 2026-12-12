namespace POS.Contracts.V1.StoreLayouts;

public sealed record ProductPlacementResponse(
    Guid Id,
    Guid ShelfLevelId,
    Guid SkuId,
    bool IsPrimary,
    string? Note,
    Guid UpdatedBy,
    DateTime UpdatedAt,
    int LayoutRevision);

public sealed record ProductLocationItemResponse(
    Guid ZoneId,
    string ZoneName,
    Guid ShelfId,
    string ShelfCode,
    string ShelfName,
    Guid ShelfLevelId,
    int LevelNumber,
    bool IsPrimary,
    int PickCellX,
    int PickCellY,
    Guid? PlacementId = null);

public sealed record ProductLocationsResponse(
    Guid SkuId,
    Guid? LayoutId,
    int? LayoutVersion,
    bool HasPlacement,
    IReadOnlyList<ProductLocationItemResponse> Locations);

public sealed record ShelfSkuContentResponse(
    Guid PlacementId,
    Guid SkuId,
    string SkuCode,
    string ProductName,
    string? Barcode,
    bool IsPrimary,
    string? Note);

public sealed record ShelfLevelContentsResponse(
    Guid LevelId,
    int LevelNumber,
    string? Label,
    IReadOnlyList<ShelfSkuContentResponse> SkuPlacements);

public sealed record ShelfContentsResponse(
    Guid ShelfId,
    string ShelfCode,
    string ShelfName,
    IReadOnlyList<ShelfLevelContentsResponse> Levels);

public sealed record LayoutPlacementSummaryItemResponse(
    Guid PlacementId,
    Guid SkuId,
    string SkuCode,
    string ProductName,
    string? Barcode,
    Guid ShelfId,
    string ShelfCode,
    string ShelfName,
    Guid ShelfLevelId,
    int LevelNumber,
    bool IsPrimary);

public sealed record LayoutPlacementsSummaryResponse(
    Guid LayoutId,
    int TotalCount,
    IReadOnlyList<LayoutPlacementSummaryItemResponse> Items);

public sealed record PlacementHistoryResponse(
    Guid Id,
    Guid SkuId,
    string Action,
    Guid? FromShelfLevelId,
    Guid? ToShelfLevelId,
    Guid PerformedBy,
    string? Note,
    DateTime CreatedAt);

public sealed record BulkAssignPlacementItemResultResponse(
    int Index,
    Guid SkuId,
    Guid ShelfLevelId,
    bool Success,
    Guid? PlacementId,
    string? ErrorMessage);

public sealed record BulkAssignProductPlacementsResponse(
    Guid LayoutId,
    int NewRevision,
    int TotalCount,
    int SuccessCount,
    int FailureCount,
    IReadOnlyList<BulkAssignPlacementItemResultResponse> Results);

public sealed record PlacementImportPreviewRowResponse(
    int RowNumber,
    string? LookupCode,
    string? ShelfCode,
    int? LevelNumber,
    bool IsPrimary,
    string? Note,
    Guid? ResolvedSkuId,
    string? ResolvedSkuCode,
    string? ResolvedProductName,
    Guid? ResolvedShelfLevelId,
    bool IsValid,
    string? ErrorMessage);

public sealed record PlacementImportPreviewResponse(
    string FileName,
    long FileSizeBytes,
    int TotalRows,
    int ValidRowsCount,
    int ErrorRowsCount,
    IReadOnlyList<PlacementImportPreviewRowResponse> PreviewRows,
    IReadOnlyList<string> Errors);

public sealed record PlacementImportResultResponse(
    Guid LayoutId,
    int NewRevision,
    int TotalRows,
    int SuccessCount,
    int FailureCount,
    IReadOnlyList<PlacementImportPreviewRowResponse> RowResults,
    IReadOnlyList<string> Errors);
