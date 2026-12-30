using System;

namespace POS.WinUI.Core.Constants;

/// <summary>
/// Tập trung tất cả URL endpoint của POS API.
/// Khi base path thay đổi chỉ cần sửa tại đây.
/// </summary>
public static class ApiRoutes
{
  public const string Health = "health";

  public static class Auth
  {
    public const string Login = "api/v1/auth/login";
    public const string PinLogin = "api/v1/auth/pin";
    public const string Refresh = "api/v1/auth/refresh";
    public const string Logout = "api/v1/auth/logout";
  }

  public static class Stores
  {
    public const string Public = "api/v1/stores/public";
    public const string All = "api/v1/stores";
    public static string Registers(Guid storeId) => $"api/v1/stores/{storeId}/registers";
    public static string GetById(Guid id) => $"api/v1/stores/{id}";
  }

  public static class Shifts
  {
    public const string Base = "api/v1/shifts";
    public const string Open = "api/v1/shifts/open";
    public const string Current = "api/v1/shifts/current";
    public static string GetById(Guid id) => $"api/v1/shifts/{id}";
    public static string Close(Guid id) => $"api/v1/shifts/{id}/close";
  }

  public static class Categories
  {
    public const string Tree = "api/v1/categories";
    public static string GetById(Guid id) => $"api/v1/categories/{id}";
  }

  public static class Inventory
  {
    public const string Stock = "api/v1/inventory/stock";
    public const string Alerts = "api/v1/inventory/alerts";
    public const string Batches = "api/v1/inventory/batches";
    public const string Transactions = "api/v1/inventory/transactions";
    public const string Dispose = "api/v1/inventory/dispose";
    public const string StockIn = "api/v1/inventory/stock-in";
    public static string StockInById(Guid id) => $"api/v1/inventory/stock-in/{id}";
    public static string StockInComplete(Guid id) => $"api/v1/inventory/stock-in/{id}/complete";
    public static string StockInCancel(Guid id) => $"api/v1/inventory/stock-in/{id}/cancel";
    public const string StockInBulkImport = "api/v1/inventory/stock-in/bulk-import";
    public const string StockInBulkImportPreview = "api/v1/inventory/stock-in/bulk-import/preview";
    public const string StockTakes = "api/v1/inventory/stock-takes";
    public static string StockTakeById(Guid id) => $"api/v1/inventory/stock-takes/{id}";
    public static string StockTakeItems(Guid id) => $"api/v1/inventory/stock-takes/{id}/items";
    public static string StockTakeSubmit(Guid id) => $"api/v1/inventory/stock-takes/{id}/submit";
    public static string StockTakeApprove(Guid id) => $"api/v1/inventory/stock-takes/{id}/approve";
  }

  public static class StoreLayouts
  {
    public const string Base = "api/v1/store-layouts";
    public const string Active = "api/v1/store-layouts/active";
    public static string ById(Guid id) => $"api/v1/store-layouts/{id}";
    public static string Clone(Guid id) => $"api/v1/store-layouts/{id}/clone";
    public static string Publish(Guid id) => $"api/v1/store-layouts/{id}/publish";
    public static string Archive(Guid id) => $"api/v1/store-layouts/{id}/archive";
    public static string Cells(Guid id) => $"api/v1/store-layouts/{id}/cells";
    public static string Zones(Guid id) => $"api/v1/store-layouts/{id}/zones";
    public static string ZoneById(Guid id, Guid zoneId) => $"api/v1/store-layouts/{id}/zones/{zoneId}";
    public static string Shelves(Guid id) => $"api/v1/store-layouts/{id}/shelves";
    public static string ShelfById(Guid id, Guid shelfId) => $"api/v1/store-layouts/{id}/shelves/{shelfId}";
    public static string ShelfLevels(Guid id, Guid shelfId) => $"api/v1/store-layouts/{id}/shelves/{shelfId}/levels";
    public static string ShelfLevelById(Guid id, Guid shelfId, Guid levelId) => $"api/v1/store-layouts/{id}/shelves/{shelfId}/levels/{levelId}";
    public const string RoutePreview = "api/v1/store-layouts/active/route-preview";
  }

  public static class ProductPlacements
  {
    public const string Base = "api/v1/product-placements";
    public static string BySku(Guid skuId) => $"api/v1/product-placements/by-sku/{skuId}";
    public static string ByLayout(Guid layoutId) => $"api/v1/product-placements/layouts/{layoutId}";
    public static string ShelfContents(Guid shelfId) => $"api/v1/product-placements/shelves/{shelfId}/contents";
    public static string History(Guid skuId) => $"api/v1/product-placements/history/{skuId}";
    public static string Move(Guid id) => $"api/v1/product-placements/{id}/move";
    public static string Primary(Guid id) => $"api/v1/product-placements/{id}/primary";
    public static string Delete(Guid id) => $"api/v1/product-placements/{id}";
    public const string BulkAssign = "api/v1/product-placements/bulk-assign";
    public const string ImportPreview = "api/v1/product-placements/import/preview";
    public const string Import = "api/v1/product-placements/import";
    public const string ImportTemplate = "api/v1/product-placements/import/template";
  }

  public static class Suppliers
  {
    public const string Base = "api/v1/suppliers";
    public static string GetById(Guid id) => $"api/v1/suppliers/{id}";
  }

  public static class Customers
  {
    public const string Base = "api/v1/customers";
    public static string GetById(Guid id) => $"api/v1/customers/{id}";
    public static string Loyalty(Guid id) => $"api/v1/customers/{id}/loyalty";
  }

  public static class MemberTiers
  {
    public const string Base = "api/v1/member-tiers";
    public static string GetById(Guid id) => $"api/v1/member-tiers/{id}";
  }

  public static class Promotions
  {
    public const string Base = "api/v1/promotions";
    public static string GetById(Guid id) => $"api/v1/promotions/{id}";
    public static string Vouchers(Guid id) => $"api/v1/promotions/{id}/vouchers";
  }

  public static class Vouchers
  {
    public const string Base = "api/v1/vouchers";
    public static string Validate(string code) => $"api/v1/vouchers/{Uri.EscapeDataString(code)}/validate";
  }

  public static class Products
  {
    public const string Base = "api/v1/products";
    public const string PosCatalog = "api/v1/products/pos-catalog";
    public const string KpiSummary = "api/v1/products/kpi-summary";
    public static string GetById(Guid id) => $"api/v1/products/{id}";
    public const string BulkImport = "api/v1/products/bulk-import";
    public const string BulkImportPreview = "api/v1/products/bulk-import/preview";
  }

  public static class Skus
  {
    public const string Base = "api/v1/skus";
    public static string GetById(Guid id) => $"api/v1/skus/{id}";
    public static string GetByBarcode(string code) => $"api/v1/skus/barcode/{Uri.EscapeDataString(code)}";
  }

  public static class Orders
  {
    public const string Base = "api/v1/orders";
    public static string GetById(Guid id) => $"api/v1/orders/{id}";
    public static string Items(Guid id) => $"api/v1/orders/{id}/items";
    public static string Vouchers(Guid id) => $"api/v1/orders/{id}/vouchers";
    public static string Checkout(Guid id) => $"api/v1/orders/{id}/checkout";
    public static string Cancel(Guid id) => $"api/v1/orders/{id}/cancel";
  }

  public static class Reports
  {
    public const string Dashboard = "api/v1/reports/dashboard";
    public const string Revenue = "api/v1/reports/revenue";
    public const string TopSelling = "api/v1/reports/top-selling";
    public const string Inventory = "api/v1/reports/inventory";
    public const string SlowMoving = "api/v1/reports/slow-moving";
    public const string Export = "api/v1/reports/export";
    public static string ExportStatus(Guid jobId) => $"api/v1/reports/export/{jobId}";
    public static string ExportDownload(Guid jobId) => $"api/v1/reports/export/{jobId}/download";
  }

  public static class AiAssistant
  {
    public const string Ask = "api/v1/ai/ask";
  }

  public static class Config
  {
    public const string Store = "api/v1/config/store";
    public static string I18n(string languageCode) => $"api/v1/config/i18n/{languageCode}";
  }
}
