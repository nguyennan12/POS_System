using Microsoft.EntityFrameworkCore;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Products;
using POS.Domain.Products.Enums;
using POS.Infrastructure.Persistence;

namespace POS.Infrastructure.Persistence.Repositories;

internal sealed class ProductRepository(AppDbContext dbContext) : IProductRepository
{
    public async Task<(List<ProductSummaryRow> Items, int TotalCount)> GetPagedAsync(
        Guid storeId,
        string? search,
        Guid? categoryId,
        string? status,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Products.AsNoTracking()
            .Where(p => p.StoreId == storeId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(s) || (p.Brand != null && p.Brand.ToLower().Contains(s)));
        }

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

            query = query.Where(p => allCategoryIds.Contains(p.CategoryId));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (Enum.TryParse<ProductStatus>(status, true, out var parsedStatus))
                query = query.Where(p => p.Status == parsedStatus);
        }

        var total = await query.CountAsync(cancellationToken);

        // Use a SQL-level anonymous projection that includes Category.Name directly,
        // avoiding the EF Core behaviour where .Select() silently discards .Include() navigations.
        var rawItems = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new
            {
                p.Id,
                p.StoreId,
                p.CategoryId,
                CategoryName = p.Category != null ? p.Category.Name : string.Empty,
                p.Name,
                p.Description,
                p.Brand,
                p.BaseUnit,
                p.ImageUrl,
                p.Status,
                p.CreatedAt,
                p.UpdatedAt,
                SkuCount = dbContext.Skus.Count(s => s.ProductId == p.Id)
            })
            .ToListAsync(cancellationToken);

        // Attach a tracked Product entity so callers that need navigation still work.
        // For paged list we only need scalars — so attach AsNoTracking entities for the Product wrapper.
        var items = rawItems
            .Select(r =>
            {
                var product = dbContext.Products.Local.FirstOrDefault(p => p.Id == r.Id)
                    ?? new ProductPlaceholder(r.Id, r.StoreId, r.CategoryId, r.Name, r.BaseUnit,
                        r.Description, r.Brand, r.ImageUrl, r.Status, r.CreatedAt, r.UpdatedAt);
                return new ProductSummaryRow(product, r.SkuCount, r.CategoryName);
            })
            .ToList();

        return (items, total);
    }

    public Task<Product?> GetByIdWithSkusAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default)
    {
        return dbContext.Products
            .Include(p => p.Category)
            .Include(p => p.Skus)
            .FirstOrDefaultAsync(p => p.Id == id && p.StoreId == storeId, cancellationToken);
    }

    public Task<Product?> GetByIdWithSkusByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return dbContext.Products
            .Include(p => p.Category)
            .Include(p => p.Skus)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    public async Task AddAsync(Product product, CancellationToken cancellationToken = default)
    {
        await dbContext.Products.AddAsync(product, cancellationToken);
    }

    public void Update(Product product)
    {
        dbContext.Products.Update(product);
    }

    public void Remove(Product product)
    {
        dbContext.Products.Remove(product);
    }

    /// <inheritdoc/>
    public async Task<Dictionary<string, Product>> GetByNamesAsync(
        IEnumerable<string> names,
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var nameList = names
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (nameList.Count == 0)
            return new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);

        // Convert to upper for server-side comparison via EF
        var upperNames = nameList.Select(n => n.ToUpperInvariant()).ToList();

        var products = await dbContext.Products
            .Where(p => p.StoreId == storeId && upperNames.Contains(p.Name.ToUpper()))
            .ToListAsync(cancellationToken);

        // Build case-insensitive dictionary — last-writer wins if two products have same Name
        var result = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in products)
            result[p.Name] = p;

        return result;
    }

    public async Task<(int TotalProducts, int ActiveProducts, int TotalSkus, int TotalCategories)> GetProductKpiSummaryAsync(
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var totalProducts = await dbContext.Products.AsNoTracking()
            .CountAsync(p => p.StoreId == storeId, cancellationToken);

        var activeProducts = await dbContext.Products.AsNoTracking()
            .CountAsync(p => p.StoreId == storeId && p.Status == ProductStatus.Active, cancellationToken);

        var totalSkus = await dbContext.Skus.AsNoTracking()
            .CountAsync(s => s.StoreId == storeId && s.IsActive, cancellationToken);

        var totalCategories = await dbContext.Categories.AsNoTracking()
            .CountAsync(c => c.StoreId == storeId, cancellationToken);

        return (totalProducts, activeProducts, totalSkus, totalCategories);
    }
}

/// <summary>
/// In-memory Product placeholder used when projecting paged results.
/// Carries scalar values from the SQL projection without EF navigation tracking.
/// </summary>
internal sealed class ProductPlaceholder : Product
{
    public ProductPlaceholder(
        Guid id, Guid storeId, Guid categoryId, string name, string baseUnit,
        string? description, string? brand, string? imageUrl,
        ProductStatus status, DateTime createdAt, DateTime updatedAt)
        : base(storeId, categoryId, name, baseUnit, description, brand, imageUrl, status, id)
    {
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }
}
