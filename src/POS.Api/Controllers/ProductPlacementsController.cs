using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using POS.Api.Extensions;
using POS.Api.Mappings;
using POS.Application.Abstractions.Excel;
using POS.Application.UseCases.StoreLayouts.Commands.Placements;
using POS.Application.UseCases.StoreLayouts.Queries.GetLayoutPlacements;
using POS.Application.UseCases.StoreLayouts.Queries.GetPlacementHistory;
using POS.Application.UseCases.StoreLayouts.Queries.GetProductLocations;
using POS.Application.UseCases.StoreLayouts.Queries.GetShelfContents;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.StoreLayouts;

namespace POS.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/product-placements")]
public class ProductPlacementsController(ISender mediator, IExcelExporter? excelExporter = null) : ControllerBase
{
    [HttpGet("by-sku/{skuId:guid}")]
    public async Task<ActionResult<ApiResponse<ProductLocationsResponse>>> GetLocationsBySku(
        Guid skuId,
        [FromQuery] Guid? storeId,
        [FromQuery] Guid? layoutId = null,
        CancellationToken cancellationToken = default)
    {
        var result = await mediator.Send(new GetProductLocationsQuery(skuId, storeId, layoutId), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        return Ok(ApiResponse<ProductLocationsResponse>.Ok(result.Value!.ToResponse()));
    }

    [HttpGet("shelves/{shelfId:guid}/contents")]
    public async Task<ActionResult<ApiResponse<ShelfContentsResponse>>> GetShelfContents(
        Guid shelfId,
        [FromQuery] Guid? storeId,
        CancellationToken cancellationToken = default)
    {
        var result = await mediator.Send(new GetShelfContentsQuery(shelfId, storeId), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        return Ok(ApiResponse<ShelfContentsResponse>.Ok(result.Value!.ToResponse()));
    }

    [HttpGet("layouts/{layoutId:guid}")]
    public async Task<ActionResult<ApiResponse<LayoutPlacementsSummaryResponse>>> GetPlacementsByLayout(
        Guid layoutId,
        [FromQuery] Guid? storeId,
        CancellationToken cancellationToken = default)
    {
        var result = await mediator.Send(new GetLayoutPlacementsQuery(layoutId, storeId), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        return Ok(ApiResponse<LayoutPlacementsSummaryResponse>.Ok(result.Value!.ToResponse()));
    }

    [HttpGet("history/{skuId:guid}")]
    public async Task<ActionResult<ApiResponse<PagedResponse<PlacementHistoryResponse>>>> GetPlacementHistory(
        Guid skuId,
        [FromQuery] Guid? storeId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await mediator.Send(new GetPlacementHistoryQuery(skuId, storeId, pageNumber, pageSize), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        var paged = result.Value!;
        var response = new PagedResponse<PlacementHistoryResponse>(
            paged.Items.Select(i => i.ToResponse()).ToList(),
            paged.PageNumber,
            paged.PageSize,
            paged.TotalCount);

        return Ok(ApiResponse<PagedResponse<PlacementHistoryResponse>>.Ok(response));
    }

    [HttpPost]
    public async Task<ActionResult<ApiResponse<ProductPlacementResponse>>> Assign(
        [FromBody] AssignProductPlacementRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await mediator.Send(new AssignProductPlacementCommand(request.LayoutId, request.ShelfLevelId, request.SkuId, request.IsPrimary, request.Note, request.ExpectedRevision), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        return StatusCode(StatusCodes.Status201Created, ApiResponse<ProductPlacementResponse>.Ok(result.Value!.ToResponse()));
    }

    [HttpPost("{id:guid}/move")]
    public async Task<ActionResult<ApiResponse<ProductPlacementResponse>>> Move(
        Guid id,
        [FromBody] MoveProductPlacementRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await mediator.Send(new MoveProductPlacementCommand(request.LayoutId, id, request.TargetShelfLevelId, request.Note, request.ExpectedRevision), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        return Ok(ApiResponse<ProductPlacementResponse>.Ok(result.Value!.ToResponse()));
    }

    [HttpPut("{id:guid}/primary")]
    public async Task<ActionResult<ApiResponse<ProductPlacementResponse>>> SetPrimary(
        Guid id,
        [FromBody] SetPrimaryPlacementRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await mediator.Send(new SetPrimaryPlacementCommand(request.LayoutId, id, request.ExpectedRevision), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        return Ok(ApiResponse<ProductPlacementResponse>.Ok(result.Value!.ToResponse()));
    }

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult<ApiResponse<LayoutMutationResponse>>> Remove(
        Guid id,
        [FromQuery] Guid layoutId,
        [FromQuery] int expectedRevision,
        [FromQuery] string? note,
        CancellationToken cancellationToken = default)
    {
        var result = await mediator.Send(new RemoveProductPlacementCommand(layoutId, id, note, expectedRevision), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        return Ok(ApiResponse<LayoutMutationResponse>.Ok(new LayoutMutationResponse(result.Value!.LayoutId, result.Value!.NewRevision)));
    }

    [HttpPost("bulk-assign")]
    public async Task<ActionResult<ApiResponse<BulkAssignProductPlacementsResponse>>> BulkAssign(
        [FromBody] BulkAssignProductPlacementsRequest request,
        CancellationToken cancellationToken = default)
    {
        var items = (request.Items ?? [])
            .Select(i => new BulkAssignPlacementItem(i.ShelfLevelId, i.SkuId, i.IsPrimary, i.Note))
            .ToList();

        var result = await mediator.Send(new BulkAssignProductPlacementsCommand(request.LayoutId, request.ExpectedRevision, items), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        return Ok(ApiResponse<BulkAssignProductPlacementsResponse>.Ok(result.Value!.ToResponse()));
    }

    [HttpPost("import/preview")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<PlacementImportPreviewResponse>>> PreviewImport(
        IFormFile file,
        [FromForm] Guid layoutId,
        CancellationToken cancellationToken = default)
    {
        var validationError = ValidateImportFile(file);
        if (validationError != null) return BadRequest(ApiResponse<PlacementImportPreviewResponse>.Fail(validationError));

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, cancellationToken);

        var result = await mediator.Send(new PreviewPlacementImportCommand(layoutId, file.FileName, ms.ToArray()), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        return Ok(ApiResponse<PlacementImportPreviewResponse>.Ok(result.Value!.ToResponse()));
    }

    [HttpPost("import")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<PlacementImportResultResponse>>> Import(
        IFormFile file,
        [FromForm] Guid layoutId,
        [FromForm] int expectedRevision,
        CancellationToken cancellationToken = default)
    {
        var validationError = ValidateImportFile(file);
        if (validationError != null) return BadRequest(ApiResponse<PlacementImportResultResponse>.Fail(validationError));

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, cancellationToken);

        var result = await mediator.Send(new ImportProductPlacementsCommand(layoutId, expectedRevision, file.FileName, ms.ToArray()), cancellationToken);
        if (result.IsFailure) return this.ToActionResult(result);

        return Ok(ApiResponse<PlacementImportResultResponse>.Ok(result.Value!.ToResponse()));
    }

    [HttpGet("import/template")]
    public IActionResult DownloadImportTemplate()
    {
        if (excelExporter != null)
        {
            var sample = new[]
            {
                new PlacementImportRowDto
                {
                    LookupCode = "8934588012345",
                    ShelfCode = "K01",
                    LevelNumber = 1,
                    IsPrimary = true,
                    Note = "Ngăn mặt trước"
                }
            };

            var bytes = excelExporter.Export(sample, opt =>
            {
                opt.SheetName = "ViTriSKU";
                opt.AddColumn("Barcode hoặc SKU", x => x.LookupCode ?? string.Empty);
                opt.AddColumn("Mã kệ", x => x.ShelfCode ?? string.Empty);
                opt.AddColumn("Số tầng", x => x.LevelNumber ?? 1);
                opt.AddColumn("Vị trí chính", x => x.IsPrimary ?? true);
                opt.AddColumn("Ghi chú", x => x.Note ?? string.Empty);
            });

            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "mau_nhap_vi_tri_sku.xlsx");
        }

        var csv = "Barcode hoặc SKU,Mã kệ,Số tầng,Vị trí chính,Ghi chú\n8934588012345,K01,1,true,Ngăn mặt trước\n";
        return File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray(), "text/csv", "mau_nhap_vi_tri_sku.csv");
    }

    private static ApiError? ValidateImportFile(IFormFile? file)
    {
        if (file == null || file.Length == 0)
        {
            return new ApiError
            {
                Code = "PlacementImport.EmptyFile",
                Message = "File tải lên không có dữ liệu hoặc rỗng.",
                Type = POS.Domain.Common.ErrorType.Validation
            };
        }

        var ext = Path.GetExtension(file.FileName);
        if (!ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".xls", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return new ApiError
            {
                Code = "PlacementImport.InvalidExtension",
                Message = "Chỉ chấp nhận file Excel (.xlsx, .xls) hoặc CSV (.csv).",
                Type = POS.Domain.Common.ErrorType.Validation
            };
        }

        return null;
    }
}
