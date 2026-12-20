using FluentAssertions;
using NSubstitute;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Caching;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Categories.Commands.UpdateCategory;
using POS.Application.UseCases.Categories.Errors;
using POS.Application.UseCases.Inventory;
using POS.Application.UseCases.Inventory.Stock.Commands.DisposeStock;
using POS.Application.UseCases.Inventory.StockIn;
using POS.Application.UseCases.Inventory.StockIn.Commands.CreateStockInVoucher;
using POS.Application.UseCases.Products;
using POS.Application.UseCases.Products.Commands.UpdateProduct;
using POS.Domain.Common;
using POS.Domain.Employees;
using POS.Domain.Inventory.Stock;
using POS.Domain.Inventory.Suppliers;
using POS.Domain.Products;
using POS.Domain.Products.Enums;
using POS.Domain.Stores;
using Xunit;

namespace POS.Application.Tests;

public class CatalogAndInventoryFixTests
{
    [Fact]
    public async Task UpdateCategory_WhenOtherStore_ShouldReturnAccessDenied()
    {
        var storeA = Guid.NewGuid();
        var cat = Category.Create(storeA, "Beverages");
        var catRepo = Substitute.For<ICategoryRepository>();
        var uow = Substitute.For<IUnitOfWork>();
        var policy = Substitute.For<IStoreAccessPolicy>();

        catRepo.GetByIdAsync(cat.Id, Arg.Any<CancellationToken>()).Returns(cat);
        policy.EnforceStoreAccess(storeA).Returns(Result<Guid>.Failure(new Error(ErrorType.Forbidden, "Store.AccessDenied", "Denied")));

        var handler = new UpdateCategoryCommandHandler(catRepo, uow, policy);
        var result = await handler.Handle(new UpdateCategoryCommand(cat.Id, "Updated", null, 1, null, true), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Type.Should().Be(ErrorType.Forbidden);
        await uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateCategory_WhenCycleDetected_ShouldReturnInvalidParent()
    {
        var storeId = Guid.NewGuid();
        var parent = Category.Create(storeId, "Parent");
        var child = Category.Create(storeId, "Child", parentId: parent.Id);

        var catRepo = Substitute.For<ICategoryRepository>();
        var uow = Substitute.For<IUnitOfWork>();
        var policy = Substitute.For<IStoreAccessPolicy>();

        policy.EnforceStoreAccess(storeId).Returns(Result<Guid>.Success(storeId));
        catRepo.GetByIdAsync(parent.Id, Arg.Any<CancellationToken>()).Returns(parent);
        catRepo.GetByIdAsync(child.Id, Arg.Any<CancellationToken>()).Returns(child);
        catRepo.GetAllByStoreIdAsync(storeId, Arg.Any<CancellationToken>()).Returns([parent, child]);

        var handler = new UpdateCategoryCommandHandler(catRepo, uow, policy);
        var result = await handler.Handle(new UpdateCategoryCommand(parent.Id, "Parent", child.Id, 1, null, true), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Category.CircularParent");
    }

    [Fact]
    public async Task UpdateProduct_ShouldEnforceStoreAccess_AndEvictBarcodeCache()
    {
        var storeId = Guid.NewGuid();
        var catId = Guid.NewGuid();
        var product = new Product(storeId, catId, "Nước suối", "Chai");
        var sku = new Sku(product.Id, storeId, "NS-01", "893000000001", 5000, 3000);
        typeof(Product).GetProperty(nameof(Product.Skus))!.SetValue(product, new List<Sku> { sku });

        var cat = Category.Create(storeId, "Drinks");
        var prodRepo = Substitute.For<IProductRepository>();
        var catRepo = Substitute.For<ICategoryRepository>();
        var cache = Substitute.For<ICacheService>();
        var uow = Substitute.For<IUnitOfWork>();
        var policy = Substitute.For<IStoreAccessPolicy>();

        prodRepo.GetByIdWithSkusByIdAsync(product.Id, Arg.Any<CancellationToken>()).Returns(product);
        policy.EnforceStoreAccess(storeId).Returns(Result<Guid>.Success(storeId));
        catRepo.GetByIdAsync(catId, Arg.Any<CancellationToken>()).Returns(cat);

        var handler = new UpdateProductCommandHandler(prodRepo, catRepo, cache, uow, policy);
        var result = await handler.Handle(
            new UpdateProductCommand(product.Id, "Nước suối", catId, "Chai", null, null, null, "Inactive"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        product.Status.Should().Be(ProductStatus.Inactive);
        await cache.Received(1).RemoveRangeAsync(
            Arg.Is<IEnumerable<string>>(keys => keys.Contains($"sku:barcode:{storeId}:{sku.Barcode}")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DisposeStock_WhenBatchIdIsNull_ShouldDeductBatchesOnlyAndStockEntry()
    {
        var storeId = Guid.NewGuid();
        var empId = Guid.NewGuid();
        var skuId = Guid.NewGuid();
        var employee = new Employee("Manager", "mgr", "h", "p", Guid.NewGuid(), isChainOwner: false, storeId: storeId, isActive: true, id: empId);
        var stockEntry = new StockEntry(storeId, skuId, qtyOnHand: 0m, minStock: 5m, averageCost: 10_000m);
        stockEntry.IncreaseStock(10m, 10_000m);

        var entryRepo = Substitute.For<IStockEntryRepository>();
        var batchRepo = Substitute.For<IStockBatchRepository>();
        var txRepo = Substitute.For<IStockTransactionRepository>();
        var empRepo = Substitute.For<IEmployeeRepository>();
        var storeRepo = Substitute.For<IStoreRepository>();
        var uow = Substitute.For<IUnitOfWork>();
        var currentUser = Substitute.For<ICurrentUser>();

        currentUser.EmployeeId.Returns(empId);
        currentUser.StoreId.Returns(storeId);
        empRepo.GetByIdAsync(empId, Arg.Any<CancellationToken>()).Returns(employee);
        storeRepo.GetByIdAsync(storeId, Arg.Any<CancellationToken>()).Returns(new Store("Main Store", id: storeId));
        entryRepo.GetBySkuAndStoreAsync(skuId, storeId, Arg.Any<CancellationToken>()).Returns(stockEntry);
        uow.ExecuteSerializableAsync(Arg.Any<Func<CancellationToken, Task<Result<StockTransactionDto>>>>(), Arg.Any<CancellationToken>())
            .Returns(ci => ci.Arg<Func<CancellationToken, Task<Result<StockTransactionDto>>>>()(CancellationToken.None));

        var handler = new DisposeStockCommandHandler(entryRepo, batchRepo, txRepo, empRepo, storeRepo, uow, currentUser);
        var result = await handler.Handle(new DisposeStockCommand(skuId, 3m, "Hết hạn", BatchId: null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await entryRepo.Received(1).DeductBatchesOnlyAsync(skuId, storeId, 3m, Arg.Any<CancellationToken>());
        await entryRepo.Received(1).DeductStockAsync(skuId, storeId, 3m, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateStockInVoucher_WhenSupplierInactiveOrSkuWrongStore_ShouldReturnFailure()
    {
        var storeId = Guid.NewGuid();
        var otherStoreId = Guid.NewGuid();
        var empId = Guid.NewGuid();
        var employee = new Employee("Manager", "mgr", "h", "p", Guid.NewGuid(), storeId: storeId, isActive: true, id: empId);
        var store = new Store("Main Store", id: storeId);
        var supplier = new Supplier("NCC A");
        supplier.Deactivate();

        var skuId = Guid.NewGuid();
        var product = new Product(otherStoreId, Guid.NewGuid(), "SP", "Cái");
        var wrongStoreSku = new Sku(product.Id, otherStoreId, "SP-01", "8931", 10_000, 5_000, id: skuId);

        var voucherRepo = Substitute.For<IStockInVoucherRepository>();
        var skuRepo = Substitute.For<ISkuRepository>();
        var supplierRepo = Substitute.For<ISupplierRepository>();
        var storeRepo = Substitute.For<IStoreRepository>();
        var empRepo = Substitute.For<IEmployeeRepository>();
        var uow = Substitute.For<IUnitOfWork>();
        var currentUser = Substitute.For<ICurrentUser>();

        currentUser.EmployeeId.Returns(empId);
        currentUser.StoreId.Returns(storeId);
        empRepo.GetByIdAsync(empId, Arg.Any<CancellationToken>()).Returns(employee);
        storeRepo.GetByIdAsync(storeId, Arg.Any<CancellationToken>()).Returns(store);
        supplierRepo.GetByIdAsync(supplier.Id, Arg.Any<CancellationToken>()).Returns(supplier);

        var handler = new CreateStockInVoucherCommandHandler(voucherRepo, skuRepo, supplierRepo, storeRepo, empRepo, uow, currentUser);
        var cmd = new CreateStockInVoucherCommand(supplier.Id, [new StockInItemInput(skuId, 5, 5000)], "Test");

        // Inactive supplier rejected
        var r1 = await handler.Handle(cmd, CancellationToken.None);
        r1.IsFailure.Should().BeTrue();
        r1.Error.Should().Be(StockInErrors.SupplierNotFound);

        // Reactivate supplier -> cross-store SKU rejected
        supplier.Activate();
        skuRepo.GetByIdsWithProductAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns([wrongStoreSku]);
        var r2 = await handler.Handle(cmd, CancellationToken.None);
        r2.IsFailure.Should().BeTrue();
        r2.Error.Code.Should().Be("StockIn.SkuNotFound");
    }
}
