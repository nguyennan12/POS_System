using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using NpgsqlTypes;
using Microsoft.EntityFrameworkCore;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Products;

namespace POS.Infrastructure.Persistence.Repositories;

public class SkuRepository(AppDbContext dbContext) : ISkuRepository
{
    public async Task<Sku?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await dbContext.Skus
            .Include(s => s.Product)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Sku>> GetByStoreIdAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        return await dbContext.Skus
            .Include(s => s.Product)
            .Where(s => s.StoreId == storeId && s.IsActive)
            .ToListAsync(cancellationToken);
    }

    public async Task<Sku?> GetByIdWithProductAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await dbContext.Skus
            .Include(s => s.Product)
                .ThenInclude(p => p.Category)
            .Include(s => s.UnitConversions)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public async Task<Sku?> GetByBarcodeWithProductAsync(string barcode, Guid storeId, CancellationToken cancellationToken = default)
    {
        return await dbContext.Skus
            .Include(s => s.Product)
                .ThenInclude(p => p.Category)
            .Include(s => s.UnitConversions)
            .FirstOrDefaultAsync(s => s.Barcode == barcode && s.StoreId == storeId, cancellationToken);
    }

    public async Task<IReadOnlyList<Sku>> GetByIdsWithProductAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var idList = ids.Distinct().ToList();
        return await dbContext.Skus
            .Include(s => s.Product)
                .ThenInclude(p => p.Category)
            .Include(s => s.UnitConversions)
            .Where(s => idList.Contains(s.Id))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Dictionary<string, Sku>> GetBySkuCodesAsync(
        IEnumerable<string> skuCodes,
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var codes = skuCodes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (codes.Count == 0) return new Dictionary<string, Sku>(StringComparer.OrdinalIgnoreCase);

        var skus = await dbContext.Skus
            .Include(s => s.Product)
            .Where(s => s.StoreId == storeId && codes.Contains(s.SkuCode))
            .ToListAsync(cancellationToken);

        return skus.ToDictionary(s => s.SkuCode, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    public async Task<HashSet<string>> GetExistingBarcodesAsync(
        IEnumerable<string> barcodes,
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var bcList = barcodes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (bcList.Count == 0) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var existing = await dbContext.Skus
            .Where(s => s.StoreId == storeId && bcList.Contains(s.Barcode))
            .Select(s => s.Barcode)
            .ToListAsync(cancellationToken);

        return new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    public async Task<Dictionary<string, Sku>> GetByBarcodesAsync(
        IEnumerable<string> barcodes,
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var bcList = barcodes.Where(b => !string.IsNullOrWhiteSpace(b)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (bcList.Count == 0) return new Dictionary<string, Sku>(StringComparer.OrdinalIgnoreCase);

        var skus = await dbContext.Skus
            .Include(s => s.Product)
            .Where(s => s.StoreId == storeId && bcList.Contains(s.Barcode))
            .ToListAsync(cancellationToken);

        return skus
            .GroupBy(s => s.Barcode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    public async Task<bool> IsSkuCodeUniqueAsync(string skuCode, Guid storeId, Guid? excludeId = null, CancellationToken cancellationToken = default)
    {
        return !await dbContext.Skus.AnyAsync(s => s.StoreId == storeId && s.SkuCode == skuCode && (!excludeId.HasValue || s.Id != excludeId.Value), cancellationToken);
    }

    public async Task<bool> IsBarcodeUniqueAsync(string barcode, Guid storeId, Guid? excludeId = null, CancellationToken cancellationToken = default)
    {
        return !await dbContext.Skus.AnyAsync(s => s.StoreId == storeId && s.Barcode == barcode && (!excludeId.HasValue || s.Id != excludeId.Value), cancellationToken);
    }

    public async Task<bool> HasReferencesAsync(Guid skuId, CancellationToken cancellationToken = default)
    {
        return await dbContext.OrderItems.AnyAsync(o => o.SkuId == skuId, cancellationToken)
            || await dbContext.StockEntries.AnyAsync(e => e.SkuId == skuId, cancellationToken)
            || await dbContext.StockBatches.AnyAsync(b => b.SkuId == skuId, cancellationToken)
            || await dbContext.StockTransactions.AnyAsync(t => t.SkuId == skuId, cancellationToken)
            || await dbContext.StockInVoucherItems.AnyAsync(i => i.SkuId == skuId, cancellationToken)
            || await dbContext.StockTakeItems.AnyAsync(i => i.SkuId == skuId, cancellationToken);
    }

    public async Task AddAsync(Sku sku, CancellationToken cancellationToken = default)
    {
        await dbContext.Skus.AddAsync(sku, cancellationToken);
    }

    public void Remove(Sku sku)
    {
        dbContext.Skus.Remove(sku);
    }

    public async Task<(List<POS.Application.UseCases.Products.PosCatalogDto> Items, int TotalCount)> GetPosCatalogAsync(
        Guid storeId,
        Guid? categoryId,
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default,
        bool matchVietnameseWithoutAccents = false)
    {
        var query = from sku in dbContext.Skus.AsNoTracking()
                    join product in dbContext.Products.AsNoTracking() on sku.ProductId equals product.Id
                    join category in dbContext.Categories.AsNoTracking() on product.CategoryId equals category.Id into catGroup
                    from category in catGroup.DefaultIfEmpty()
                    join stock in dbContext.StockEntries.AsNoTracking().Where(s => s.StoreId == storeId) on sku.Id equals stock.SkuId into stockGroup
                    from stock in stockGroup.DefaultIfEmpty()
                    where sku.StoreId == storeId
                          && sku.IsActive
                          && product.Status == POS.Domain.Products.Enums.ProductStatus.Active
                          && (category == null || category.IsVisible)
                    select new
                    {
                        sku.Id,
                        sku.ProductId,
                        product.Name,
                        sku.SkuCode,
                        sku.Barcode,
                        sku.SellPrice,
                        sku.CostPrice,
                        sku.TaxRate,
                        QtyOnHand = stock != null ? stock.QtyOnHand : 0m,
                        product.BaseUnit,
                        product.CategoryId,
                        CategoryName = category != null ? category.Name : string.Empty,
                        product.ImageUrl,
                        product.Brand,
                        SearchVector = EF.Property<NpgsqlTsVector>(product, "SearchVector")
                    };

        if (categoryId.HasValue)
        {
            var storeCategories = await dbContext.Categories.AsNoTracking()
                .Where(c => c.StoreId == storeId)
                .Select(c => new { c.Id, c.ParentId })
                .ToListAsync(cancellationToken);

            var allCategoryIds = new HashSet<Guid> { categoryId.Value };
            var queue = new Queue<Guid>();
            queue.Enqueue(categoryId.Value);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var child in storeCategories.Where(c => c.ParentId == current))
                {
                    if (allCategoryIds.Add(child.Id))
                        queue.Enqueue(child.Id);
                }
            }

            query = query.Where(x => allCategoryIds.Contains(x.CategoryId));
        }

        string? fullTextQuery = null;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLowerInvariant();
            if (matchVietnameseWithoutAccents)
            {
                // AI queries describe a product using separate words ("Coca 330ml"),
                // while catalog names can include punctuation or words between them.
                // Keep every term, especially sizes, and match across name/brand/code.
                var normalized = new string(s.Normalize(NormalizationForm.FormD)
                    .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    .Select(c => c == 'đ' ? 'd' : c).ToArray());
                normalized = Regex.Replace(normalized, @"(?<=\d),(?=\d)", ".");
                normalized = Regex.Replace(normalized, @"(?<=\p{L})(?=\p{N})|(?<=\p{N})(?=\p{L})", " ");
                var terms = Regex.Split(normalized, @"[\s\p{Pd}]+")
                    .Where(term => term.Length > 0).Distinct().ToArray();
                if (terms.Length == 0) query = query.Where(x => false);
                if (terms.Length > 0 && terms.All(term => term.All(char.IsLetterOrDigit)))
                {
                    // Prefix words support partial names; size numbers remain exact.
                    // Only sanitized lexemes become tsquery syntax; input is parameterized.
                    fullTextQuery = string.Join(" & ", terms.Select(term => term.All(char.IsDigit) ? term : term + ":*"));
                    // Full-text is a ranking hint, not a mandatory filter: PostgreSQL tokenization
                    // differs for decimal sizes and punctuation. Literal terms remain authoritative.
                }
                foreach (var term in terms)
                {
                    var pattern = VietnameseLiteralPattern(term);
                    if (Regex.IsMatch(term, @"^\d+(?:\.\d+)?$"))
                        pattern = @"(^|[^0-9.,])" + pattern.Replace(@"\.", "[.,]") + @"([^0-9.,]|$)";
                    query = query.Where(x =>
                        Regex.IsMatch(x.SkuCode.ToLower(), pattern) || Regex.IsMatch(x.Barcode.ToLower(), pattern) ||
                        Regex.IsMatch(x.Name.ToLower(), pattern) ||
                        (x.Brand != null && Regex.IsMatch(x.Brand.ToLower(), pattern)));
                }
            }
            else
            {
                query = query.Where(x => x.Name.ToLower().Contains(s) ||
                                         x.SkuCode.ToLower().Contains(s) ||
                                         x.Barcode.ToLower().Contains(s) ||
                                         (x.Brand != null && x.Brand.ToLower().Contains(s)));
            }
        }

        var total = await query.CountAsync(cancellationToken);

        var ordered = fullTextQuery is not null
            ? query.OrderByDescending(x => x.SearchVector.Rank(EF.Functions.ToTsQuery("simple", fullTextQuery)))
                .ThenBy(x => x.Name).ThenBy(x => x.SkuCode)
            : query.OrderBy(x => x.Name).ThenBy(x => x.SkuCode);
        var rows = await ordered
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        // Áp dụng bảng giá (PriceList) đang hiệu lực cho khách lẻ (CustomerGroup == null)
        var nowUtc = DateTime.UtcNow;
        var skuIds = rows.Select(r => r.Id).Distinct().ToList();
        var activePriceLists = skuIds.Count > 0
            ? await dbContext.PriceLists.AsNoTracking()
                .Where(p => p.StoreId == storeId
                            && skuIds.Contains(p.SkuId)
                            && p.CustomerGroup == null
                            && p.ValidFrom <= nowUtc
                            && (p.ValidTo == null || p.ValidTo >= nowUtc))
                .ToListAsync(cancellationToken)
            : [];
        var priceOverrides = activePriceLists
            .GroupBy(p => p.SkuId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.ValidFrom).First().Price);

        var items = rows.Select(r => new POS.Application.UseCases.Products.PosCatalogDto(
            r.Id,
            r.ProductId,
            r.Name,
            r.SkuCode,
            r.Barcode,
            priceOverrides.TryGetValue(r.Id, out var overridePrice) ? overridePrice : r.SellPrice,
            r.CostPrice,
            r.TaxRate,
            r.QtyOnHand,
            r.BaseUnit,
            r.CategoryId,
            r.CategoryName,
            r.ImageUrl
        )).ToList();

        return (items, total);
    }

    private static string VietnameseLiteralPattern(string term)
    {
        var pattern = new StringBuilder();
        foreach (var character in term)
        {
            pattern.Append(character switch
            {
                'a' => "[aàáảãạăằắẳẵặâầấẩẫậ]",
                'd' => "[dđ]",
                'e' => "[eèéẻẽẹêềếểễệ]",
                'i' => "[iìíỉĩị]",
                'o' => "[oòóỏõọôồốổỗộơờớởỡợ]",
                'u' => "[uùúủũụưừứửữự]",
                'y' => "[yỳýỷỹỵ]",
                ' ' => " ",
                _ => Regex.Escape(character.ToString())
            });
        }

        return pattern.ToString();
    }
}
