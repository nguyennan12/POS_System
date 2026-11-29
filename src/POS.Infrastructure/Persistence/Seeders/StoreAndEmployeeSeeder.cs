using Microsoft.EntityFrameworkCore;
using POS.Application.Abstractions.Auth;
using POS.Domain.Employees;
using POS.Domain.Rbac.Constants;
using POS.Domain.Stores;

namespace POS.Infrastructure.Persistence.Seeders;

public class StoreAndEmployeeSeeder : ISeeder
{
  private readonly IPinLookupHasher _pinLookupHasher;

  public StoreAndEmployeeSeeder(IPinLookupHasher pinLookupHasher)
  {
    _pinLookupHasher = pinLookupHasher;
  }
  public async Task SeedAsync(AppDbContext context, CancellationToken cancellationToken)
  {


    var ownerRoleId = await context.Roles
        .Where(r => r.StoreId == null && r.Name == RoleNames.Owner)
        .Select(r => r.Id)
        .FirstAsync(cancellationToken);

    var storeManagerRoleId = await context.Roles
        .Where(r => r.StoreId == null && r.Name == RoleNames.StoreManager)
        .Select(r => r.Id)
        .FirstAsync(cancellationToken);

    var cashierRoleId = await context.Roles
        .Where(r => r.StoreId == null && r.Name == RoleNames.Cashier)
        .Select(r => r.Id)
        .FirstAsync(cancellationToken);

    // 1. Seed Default Store (Cửa Hàng Trung Tâm)
    var defaultStore = await context.Stores.FirstOrDefaultAsync(s => s.Name == "Cửa Hàng Trung Tâm", cancellationToken);
    if (defaultStore == null)
    {
      var defaultStoreId = Guid.NewGuid();
      defaultStore = new Store(
          "Cửa Hàng Trung Tâm",
          "123 Đường Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh",
          "0901234567",
          "Asia/Ho_Chi_Minh",
          "VND",
          "0101234567",
          "Chào mừng quý khách đến với POS System!",
          "Cảm ơn và hẹn gặp lại quý khách!",
          true,
          defaultStoreId,
          "CH01");

      await context.Stores.AddAsync(defaultStore, cancellationToken);
      await context.SaveChangesAsync(cancellationToken);
    }
    else if (defaultStore.Code.Length >= 32 || defaultStore.Code.StartsWith("POS-DEMO-"))
    {
      defaultStore.UpdateCode("CH01");
      await context.SaveChangesAsync(cancellationToken);
    }

    // 2. Seed Second Store (Chi Nhánh Quận 3)
    var secondStore = await context.Stores.FirstOrDefaultAsync(s => s.Name == "Chi Nhánh Quận 3", cancellationToken);
    if (secondStore == null)
    {
      secondStore = new Store(
          "Chi Nhánh Quận 3",
          "456 Đường Lê Văn Sỹ, Quận 3, TP. Hồ Chí Minh",
          "0909876543",
          "Asia/Ho_Chi_Minh",
          "VND",
          "0109876543",
          "Chào mừng quý khách đến với OraPOS!",
          "Cảm ơn và hẹn gặp lại quý khách!",
          true,
          Guid.NewGuid(),
          "CH02");

      await context.Stores.AddAsync(secondStore, cancellationToken);
      await context.SaveChangesAsync(cancellationToken);
    }
    else if (secondStore.Code.Length >= 32 || secondStore.Code.StartsWith("POS-DEMO-"))
    {
      secondStore.UpdateCode("CH02");
      await context.SaveChangesAsync(cancellationToken);
    }

    // 2.1 Chuẩn hóa lại các mã hóa đơn cũ trong DB nếu bị dài do dính UUID 32 ký tự
    var longInvoices = await context.Invoices.Where(i => i.InvoiceNo.Length > 35).ToListAsync(cancellationToken);
    if (longInvoices.Count != 0)
    {
      foreach (var inv in longInvoices)
      {
        var parts = inv.InvoiceNo.Split('-');
        if (parts.Length >= 4)
        {
          inv.UpdateInvoiceNo($"HD-CH01-{parts[^2]}-{parts[^1]}");
        }
      }
      await context.SaveChangesAsync(cancellationToken);
    }

    // 3. Seed Default Registers for Stores
    if (!await context.PosRegisters.AnyAsync(r => r.StoreId == defaultStore.Id && r.Code == "POS-01", cancellationToken))
    {
      await context.PosRegisters.AddAsync(new PosRegister(defaultStore.Id, "Quầy 01", "POS-01", true), cancellationToken);
    }
    if (!await context.PosRegisters.AnyAsync(r => r.StoreId == defaultStore.Id && r.Code == "POS-02", cancellationToken))
    {
      await context.PosRegisters.AddAsync(new PosRegister(defaultStore.Id, "Quầy 02", "POS-02", true), cancellationToken);
    }
    if (!await context.PosRegisters.AnyAsync(r => r.StoreId == secondStore.Id && r.Code == "POS-01", cancellationToken))
    {
      await context.PosRegisters.AddAsync(new PosRegister(secondStore.Id, "Quầy 01", "POS-01", true), cancellationToken);
    }
    await context.SaveChangesAsync(cancellationToken);

    var employeesToAdd = new List<Employee>();

    // 2. Seed Owner Employee
    if (!await context.Employees.AnyAsync(e => e.Username == "owner", cancellationToken))
    {
      var ownerUser = new Employee(
          "Chủ Hệ Thống (Owner)",
          "owner",
          BCrypt.Net.BCrypt.HashPassword("Owner@123"),
          BCrypt.Net.BCrypt.HashPassword("888888"),
          ownerRoleId,
          isChainOwner: true,
          storeId: defaultStore.Id,
          isActive: true,
          id: Guid.NewGuid());

      ownerUser.setPinLookUpHash(_pinLookupHasher.ComputeHash("888888"));
      employeesToAdd.Add(ownerUser);
    }

    // 3. Seed Store Manager Employee
    if (!await context.Employees.AnyAsync(e => e.Username == "store_manager", cancellationToken))
    {
      var managerUser = new Employee(
          "Cửa Hàng Trưởng",
          "store_manager",
          BCrypt.Net.BCrypt.HashPassword("Manager@123"),
          BCrypt.Net.BCrypt.HashPassword("123456"),
          storeManagerRoleId,
          isChainOwner: false,
          storeId: defaultStore.Id,
          isActive: true,
          id: Guid.NewGuid());

      managerUser.setPinLookUpHash(_pinLookupHasher.ComputeHash("123456"));
      employeesToAdd.Add(managerUser);
    }

    // 4. Seed Cashier Employee
    if (!await context.Employees.AnyAsync(e => e.Username == "cashier01", cancellationToken))
    {
      var cashierUser = new Employee(
          "Thu Ngân 01",
          "cashier01",
          BCrypt.Net.BCrypt.HashPassword("Cashier@123"),
          BCrypt.Net.BCrypt.HashPassword("654321"),
          cashierRoleId,
          isChainOwner: false,
          storeId: defaultStore.Id,
          isActive: true,
          id: Guid.NewGuid());

      cashierUser.setPinLookUpHash(_pinLookupHasher.ComputeHash("654321"));
      employeesToAdd.Add(cashierUser);
    }

    if (employeesToAdd.Count > 0)
    {
      await context.Employees.AddRangeAsync(employeesToAdd, cancellationToken);
      await context.SaveChangesAsync(cancellationToken);
    }
  }
}