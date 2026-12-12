using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.UseCases.StoreLayouts.Commands.Zones;

namespace POS.Application.UseCases.StoreLayouts.Commands.Placements;

public sealed record AssignProductPlacementCommand(
    Guid LayoutId,
    Guid ShelfLevelId,
    Guid SkuId,
    bool IsPrimary,
    string? Note,
    int ExpectedRevision) : ICommand<ProductPlacementDto>, IRequirePermission
{
    public string RequiredPermission => "product_placements:manage";
}

public sealed record MoveProductPlacementCommand(
    Guid LayoutId,
    Guid PlacementId,
    Guid TargetShelfLevelId,
    string? Note,
    int ExpectedRevision) : ICommand<ProductPlacementDto>, IRequirePermission
{
    public string RequiredPermission => "product_placements:manage";
}

public sealed record SetPrimaryPlacementCommand(
    Guid LayoutId,
    Guid PlacementId,
    int ExpectedRevision) : ICommand<ProductPlacementDto>, IRequirePermission
{
    public string RequiredPermission => "product_placements:manage";
}

public sealed record RemoveProductPlacementCommand(
    Guid LayoutId,
    Guid PlacementId,
    string? Note,
    int ExpectedRevision) : ICommand<LayoutMutationResponseDto>, IRequirePermission
{
    public string RequiredPermission => "product_placements:manage";
}

public sealed record BulkAssignPlacementItem(
    Guid ShelfLevelId,
    Guid SkuId,
    bool IsPrimary,
    string? Note);

public sealed record BulkAssignProductPlacementsCommand(
    Guid LayoutId,
    int ExpectedRevision,
    IReadOnlyList<BulkAssignPlacementItem> Items) : ICommand<BulkAssignProductPlacementsDto>, IRequirePermission
{
    public string RequiredPermission => "product_placements:manage";
}

public sealed record PreviewPlacementImportCommand(
    Guid LayoutId,
    string FileName,
    byte[] FileContent) : ICommand<PlacementImportPreviewDto>, IRequirePermission
{
    public string RequiredPermission => "product_placements:read";
}

public sealed record ImportProductPlacementsCommand(
    Guid LayoutId,
    int ExpectedRevision,
    string FileName,
    byte[] FileContent) : ICommand<PlacementImportResultDto>, IRequirePermission
{
    public string RequiredPermission => "product_placements:manage";
}
