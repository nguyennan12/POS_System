using System.Globalization;
using System.Text;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Excel;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;
using POS.Domain.Products;
using POS.Domain.Products.Enums;
using POS.Domain.StoreLayouts;
using POS.Domain.StoreLayouts.Enums;

namespace POS.Application.UseCases.StoreLayouts.Commands.Placements;

public class PlacementImportRowDto
{
    [ExcelColumn("LookupCode", "Barcode hoặc SKU", "Barcode/SKU", "Barcode", "SKU", "Mã vạch", "Mã", Order = 1)]
    public string? LookupCode { get; set; }

    [ExcelColumn("ShelfCode", "Mã kệ", "Shelf", "Kệ", Order = 2)]
    public string? ShelfCode { get; set; }

    [ExcelColumn("LevelNumber", "Số tầng", "Tầng", "Level", Order = 3)]
    public int? LevelNumber { get; set; }

    [ExcelColumn("IsPrimary", "Vị trí chính", "Primary", "Chính", Order = 4)]
    public bool? IsPrimary { get; set; }

    [ExcelColumn("Note", "Ghi chú", "Ghi chú vị trí", Order = 5)]
    public string? Note { get; set; }

    [ExcelColumn("SkuCode", "Mã SKU", Order = 6)]
    public string? SkuCodeFallback { get; set; }
}

internal static class PlacementImportHelper
{
    public sealed record ParsedPlacementRow(
        int RowNumber,
        string? LookupCode,
        string? ShelfCode,
        int? LevelNumber,
        bool IsPrimary,
        string? Note,
        List<string> ParseErrors);

    public sealed record EvaluatedPlacementRow(
        PlacementImportPreviewRowDto Preview,
        Guid? SkuId,
        Guid? ShelfLevelId);

    public static (List<ParsedPlacementRow> Rows, List<string> GlobalErrors) ParseFile(
        string fileName,
        byte[] fileBytes,
        IExcelReader excelReader)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext == ".csv")
        {
            return ParseCsv(fileBytes);
        }

        var readResult = excelReader.Read<PlacementImportRowDto>(fileBytes);
        var rows = readResult.Rows.Select(r =>
        {
            var code = !string.IsNullOrWhiteSpace(r.Item.LookupCode)
                ? r.Item.LookupCode.Trim()
                : r.Item.SkuCodeFallback?.Trim();
            return new ParsedPlacementRow(
                r.RowNumber,
                code,
                r.Item.ShelfCode?.Trim(),
                r.Item.LevelNumber,
                r.Item.IsPrimary ?? false,
                string.IsNullOrWhiteSpace(r.Item.Note) ? null : r.Item.Note.Trim(),
                r.Errors.ToList());
        }).ToList();

        return (rows, readResult.GlobalErrors.ToList());
    }

    private static (List<ParsedPlacementRow> Rows, List<string> GlobalErrors) ParseCsv(byte[] fileBytes)
    {
        var rows = new List<ParsedPlacementRow>();
        var globalErrors = new List<string>();
        var text = Encoding.UTF8.GetString(fileBytes).TrimStart('\uFEFF');
        var lines = text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None)
            .Select(l => l.TrimEnd())
            .ToList();

        if (lines.All(string.IsNullOrWhiteSpace))
        {
            globalErrors.Add("File CSV không có dữ liệu.");
            return (rows, globalErrors);
        }

        // Detect delimiter from first non-empty line
        var firstNonEmpty = lines.First(l => !string.IsNullOrWhiteSpace(l));
        char delimiter = firstNonEmpty.Contains(';') && !firstNonEmpty.Contains(',') ? ';' : ',';

        int headerLineIdx = lines.FindIndex(l => !string.IsNullOrWhiteSpace(l));
        var headerFields = SplitCsvLine(lines[headerLineIdx], delimiter);

        int codeIdx = -1, shelfIdx = -1, levelIdx = -1, primaryIdx = -1, noteIdx = -1;
        bool hasHeader = false;

        for (int i = 0; i < headerFields.Count; i++)
        {
            var h = headerFields[i].Trim().ToLowerInvariant();
            if (h is "lookupcode" or "barcode hoặc sku" or "barcode/sku" or "barcode" or "sku" or "skucode" or "mã vạch" or "mã sku" or "mã")
            {
                codeIdx = i;
                hasHeader = true;
            }
            else if (h is "shelfcode" or "mã kệ" or "shelf" or "kệ")
            {
                shelfIdx = i;
                hasHeader = true;
            }
            else if (h is "levelnumber" or "số tầng" or "tầng" or "level")
            {
                levelIdx = i;
                hasHeader = true;
            }
            else if (h is "isprimary" or "vị trí chính" or "primary" or "chính")
            {
                primaryIdx = i;
                hasHeader = true;
            }
            else if (h is "note" or "ghi chú" or "ghi chú vị trí")
            {
                noteIdx = i;
                hasHeader = true;
            }
        }

        int startRow = hasHeader ? headerLineIdx + 1 : headerLineIdx;
        if (!hasHeader)
        {
            codeIdx = 0;
            shelfIdx = 1;
            levelIdx = 2;
            primaryIdx = 3;
            noteIdx = 4;
        }

        for (int r = startRow; r < lines.Count; r++)
        {
            if (string.IsNullOrWhiteSpace(lines[r])) continue;

            var fields = SplitCsvLine(lines[r], delimiter);
            var parseErrors = new List<string>();

            string? code = GetField(fields, codeIdx);
            string? shelf = GetField(fields, shelfIdx);
            string? levelStr = GetField(fields, levelIdx);
            string? primaryStr = GetField(fields, primaryIdx);
            string? note = GetField(fields, noteIdx);

            int? levelNum = null;
            if (!string.IsNullOrWhiteSpace(levelStr))
            {
                if (int.TryParse(levelStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedLevel))
                {
                    levelNum = parsedLevel;
                }
                else
                {
                    parseErrors.Add($"Số tầng '{levelStr}' không phải số nguyên hợp lệ.");
                }
            }

            bool isPrimary = false;
            if (!string.IsNullOrWhiteSpace(primaryStr))
            {
                var norm = primaryStr.Trim().ToLowerInvariant();
                if (norm is "1" or "true" or "yes" or "y" or "x" or "có" or "chính")
                {
                    isPrimary = true;
                }
                else if (norm is "0" or "false" or "no" or "n" or "không")
                {
                    isPrimary = false;
                }
                else
                {
                    parseErrors.Add($"Giá trị vị trí chính '{primaryStr}' không hợp lệ (dùng true/false hoặc 1/0).");
                }
            }

            rows.Add(new ParsedPlacementRow(
                r + 1,
                string.IsNullOrWhiteSpace(code) ? null : code.Trim(),
                string.IsNullOrWhiteSpace(shelf) ? null : shelf.Trim(),
                levelNum,
                isPrimary,
                string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
                parseErrors));
        }

        return (rows, globalErrors);
    }

    private static string? GetField(List<string> fields, int index)
        => index >= 0 && index < fields.Count ? fields[index].Trim() : null;

    private static List<string> SplitCsvLine(string line, char delimiter)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == delimiter && !inQuotes)
            {
                result.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }

        result.Add(sb.ToString());
        return result;
    }

    public static List<EvaluatedPlacementRow> EvaluateRows(
        StoreLayout layout,
        IReadOnlyList<Sku> storeSkus,
        IReadOnlyList<ParsedPlacementRow> parsedRows)
    {
        var activeSkus = storeSkus
            .Where(s => s.IsActive && (s.Product == null || s.Product.Status == ProductStatus.Active))
            .ToList();

        var skuByBarcode = new Dictionary<string, Sku>(StringComparer.OrdinalIgnoreCase);
        var skuByCode = new Dictionary<string, Sku>(StringComparer.OrdinalIgnoreCase);

        foreach (var sku in activeSkus)
        {
            if (!string.IsNullOrWhiteSpace(sku.Barcode))
                skuByBarcode.TryAdd(sku.Barcode.Trim(), sku);
            if (!string.IsNullOrWhiteSpace(sku.SkuCode))
                skuByCode.TryAdd(sku.SkuCode.Trim(), sku);
        }

        var shelfByCode = layout.Shelves
            .ToDictionary(s => s.Code.Trim(), s => s, StringComparer.OrdinalIgnoreCase);

        var seenPairs = new HashSet<(Guid SkuId, Guid LevelId)>();
        var evaluated = new List<EvaluatedPlacementRow>(parsedRows.Count);

        foreach (var row in parsedRows)
        {
            var errors = new List<string>(row.ParseErrors);
            Sku? resolvedSku = null;
            ShelfLevel? resolvedLevel = null;

            if (string.IsNullOrWhiteSpace(row.LookupCode))
            {
                errors.Add("Thiếu mã vạch hoặc mã SKU.");
            }
            else
            {
                var key = row.LookupCode.Trim();
                if (!skuByBarcode.TryGetValue(key, out resolvedSku))
                {
                    skuByCode.TryGetValue(key, out resolvedSku);
                }

                if (resolvedSku == null)
                {
                    errors.Add($"Không tìm thấy SKU hoạt động với mã '{key}'.");
                }
            }

            if (string.IsNullOrWhiteSpace(row.ShelfCode))
            {
                errors.Add("Thiếu mã kệ.");
            }
            else if (!shelfByCode.TryGetValue(row.ShelfCode.Trim(), out var shelf))
            {
                errors.Add($"Mã kệ '{row.ShelfCode}' không tồn tại trên sơ đồ.");
            }
            else
            {
                if (!row.LevelNumber.HasValue || row.LevelNumber.Value < 1)
                {
                    errors.Add("Thiếu số tầng hoặc số tầng phải >= 1.");
                }
                else
                {
                    resolvedLevel = shelf.Levels.FirstOrDefault(l => l.LevelNumber == row.LevelNumber.Value);
                    if (resolvedLevel == null)
                    {
                        errors.Add($"Kệ '{shelf.Code}' không có Tầng {row.LevelNumber.Value}.");
                    }
                }
            }

            if (resolvedSku != null && resolvedLevel != null)
            {
                if (!seenPairs.Add((resolvedSku.Id, resolvedLevel.Id)))
                {
                    errors.Add($"Trùng lặp SKU '{resolvedSku.SkuCode}' trên {row.ShelfCode} - Tầng {row.LevelNumber} trong file.");
                }
                else if (resolvedLevel.Placements.Any(p => p.SkuId == resolvedSku.Id))
                {
                    errors.Add($"SKU '{resolvedSku.SkuCode}' đã được gán tại {row.ShelfCode} - Tầng {row.LevelNumber}.");
                }
            }

            bool isValid = errors.Count == 0;
            var preview = new PlacementImportPreviewRowDto(
                row.RowNumber,
                row.LookupCode,
                row.ShelfCode,
                row.LevelNumber,
                row.IsPrimary,
                row.Note,
                resolvedSku?.Id,
                resolvedSku?.SkuCode,
                resolvedSku?.Product?.Name ?? resolvedSku?.SkuCode,
                resolvedLevel?.Id,
                isValid,
                isValid ? null : string.Join("; ", errors));

            evaluated.Add(new EvaluatedPlacementRow(preview, resolvedSku?.Id, resolvedLevel?.Id));
        }

        return evaluated;
    }
}

public class PreviewPlacementImportCommandHandler : ICommandHandler<PreviewPlacementImportCommand, PlacementImportPreviewDto>
{
    private readonly IStoreLayoutRepository _storeLayoutRepository;
    private readonly ISkuRepository _skuRepository;
    private readonly IStoreAccessPolicy _storeAccessPolicy;
    private readonly IExcelReader _excelReader;

    public PreviewPlacementImportCommandHandler(
        IStoreLayoutRepository storeLayoutRepository,
        ISkuRepository skuRepository,
        IStoreAccessPolicy storeAccessPolicy,
        IExcelReader excelReader)
    {
        _storeLayoutRepository = storeLayoutRepository;
        _skuRepository = skuRepository;
        _storeAccessPolicy = storeAccessPolicy;
        _excelReader = excelReader;
    }

    public async Task<Result<PlacementImportPreviewDto>> Handle(PreviewPlacementImportCommand request, CancellationToken cancellationToken)
    {
        var layout = await _storeLayoutRepository.GetByIdAsync(request.LayoutId, includeGraph: true, cancellationToken);
        if (layout == null)
            return Result<PlacementImportPreviewDto>.Failure(StoreLayoutErrors.NotFound);

        if (!_storeAccessPolicy.CanAccessStore(layout.StoreId))
            return Result<PlacementImportPreviewDto>.Failure(StoreLayoutErrors.StoreMismatch);

        var (parsedRows, globalErrors) = PlacementImportHelper.ParseFile(request.FileName, request.FileContent, _excelReader);
        if (globalErrors.Count > 0 && parsedRows.Count == 0)
        {
            return Result<PlacementImportPreviewDto>.Success(new PlacementImportPreviewDto(
                request.FileName,
                request.FileContent.LongLength,
                0,
                0,
                0,
                [],
                globalErrors));
        }

        var storeSkus = await _skuRepository.GetByStoreIdAsync(layout.StoreId, cancellationToken);
        var evaluated = PlacementImportHelper.EvaluateRows(layout, storeSkus, parsedRows);

        var previews = evaluated.Select(e => e.Preview).ToList();
        var validCount = previews.Count(r => r.IsValid);
        var errorCount = previews.Count - validCount;
        var errors = new List<string>(globalErrors);
        foreach (var err in previews.Where(r => !r.IsValid).Take(30))
        {
            errors.Add($"Dòng {err.RowNumber}: {err.ErrorMessage}");
        }

        return Result<PlacementImportPreviewDto>.Success(new PlacementImportPreviewDto(
            request.FileName,
            request.FileContent.LongLength,
            previews.Count,
            validCount,
            errorCount,
            previews,
            errors));
    }
}

public class ImportProductPlacementsCommandHandler : ICommandHandler<ImportProductPlacementsCommand, PlacementImportResultDto>
{
    private readonly IStoreLayoutRepository _storeLayoutRepository;
    private readonly IProductPlacementRepository _productPlacementRepository;
    private readonly ISkuRepository _skuRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreAccessPolicy _storeAccessPolicy;
    private readonly ICurrentUser _currentUser;
    private readonly IExcelReader _excelReader;

    public ImportProductPlacementsCommandHandler(
        IStoreLayoutRepository storeLayoutRepository,
        IProductPlacementRepository productPlacementRepository,
        ISkuRepository skuRepository,
        IUnitOfWork unitOfWork,
        IStoreAccessPolicy storeAccessPolicy,
        ICurrentUser currentUser,
        IExcelReader excelReader)
    {
        _storeLayoutRepository = storeLayoutRepository;
        _productPlacementRepository = productPlacementRepository;
        _skuRepository = skuRepository;
        _unitOfWork = unitOfWork;
        _storeAccessPolicy = storeAccessPolicy;
        _currentUser = currentUser;
        _excelReader = excelReader;
    }

    public async Task<Result<PlacementImportResultDto>> Handle(ImportProductPlacementsCommand request, CancellationToken cancellationToken)
    {
        var layout = await _storeLayoutRepository.GetByIdAsync(request.LayoutId, includeGraph: true, cancellationToken);
        if (layout == null)
            return Result<PlacementImportResultDto>.Failure(StoreLayoutErrors.NotFound);

        if (!_storeAccessPolicy.CanAccessStore(layout.StoreId))
            return Result<PlacementImportResultDto>.Failure(StoreLayoutErrors.StoreMismatch);

        if (layout.Status == StoreLayoutStatus.Archived)
            return Result<PlacementImportResultDto>.Failure(StoreLayoutErrors.LayoutArchived);

        if (layout.Revision != request.ExpectedRevision)
            return Result<PlacementImportResultDto>.Failure(StoreLayoutErrors.RevisionConflict);

        var (parsedRows, globalErrors) = PlacementImportHelper.ParseFile(request.FileName, request.FileContent, _excelReader);
        if (globalErrors.Count > 0 && parsedRows.Count == 0)
        {
            return Result<PlacementImportResultDto>.Failure(new Error(
                ErrorType.Validation,
                "PLACEMENT_IMPORT_PARSE_ERROR",
                string.Join("; ", globalErrors)));
        }

        var storeSkus = await _skuRepository.GetByStoreIdAsync(layout.StoreId, cancellationToken);
        var evaluated = PlacementImportHelper.EvaluateRows(layout, storeSkus, parsedRows);

        var levelMap = layout.Shelves
            .SelectMany(s => s.Levels)
            .ToDictionary(l => l.Id);

        var actorId = _currentUser.EmployeeId ?? Guid.Empty;
        var now = DateTime.UtcNow;
        int successCount = 0;

        foreach (var item in evaluated)
        {
            if (!item.Preview.IsValid || !item.SkuId.HasValue || !item.ShelfLevelId.HasValue)
                continue;

            var targetLevel = levelMap[item.ShelfLevelId.Value];
            var skuId = item.SkuId.Value;

            if (item.Preview.IsPrimary)
            {
                var otherPrimaries = layout.Shelves
                    .SelectMany(s => s.Levels)
                    .SelectMany(l => l.Placements)
                    .Where(p => p.SkuId == skuId && p.IsPrimary)
                    .ToList();
                foreach (var op in otherPrimaries)
                {
                    op.SetPrimary(false, actorId, now);
                }
            }

            var placement = new ProductPlacement(
                targetLevel.Id,
                skuId,
                item.Preview.IsPrimary,
                item.Preview.Note,
                actorId,
                now);

            targetLevel.AddPlacement(placement);
            _productPlacementRepository.Add(placement);
            _productPlacementRepository.AddHistory(new ProductPlacementHistory(
                layout.Id,
                skuId,
                PlacementHistoryAction.Assigned,
                null,
                targetLevel.Id,
                actorId,
                item.Preview.Note,
                now));

            successCount++;
        }

        if (successCount > 0)
        {
            var revResult = layout.RecordPlacementChange(request.ExpectedRevision, now);
            if (revResult.IsFailure)
                return Result<PlacementImportResultDto>.Failure(revResult.Error);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var rowResults = evaluated.Select(e => e.Preview).ToList();
        var errors = new List<string>(globalErrors);
        foreach (var err in rowResults.Where(r => !r.IsValid))
        {
            errors.Add($"Dòng {err.RowNumber}: {err.ErrorMessage}");
        }

        return Result<PlacementImportResultDto>.Success(new PlacementImportResultDto(
            layout.Id,
            layout.Revision,
            rowResults.Count,
            successCount,
            rowResults.Count - successCount,
            rowResults,
            errors));
    }
}
