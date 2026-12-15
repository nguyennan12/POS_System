using System.Runtime.CompilerServices;
using FluentAssertions;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.UseCases.Categories.Commands.CreateCategory;
using POS.Application.UseCases.Invoices.Commands.GenerateInvoice;
using POS.Application.UseCases.Orders.Commands.ProcessOrderPaid;

namespace POS.Application.Tests.Common.Behaviors;

public sealed class CommandPermissionMappingTests
{
    private static readonly IReadOnlyDictionary<string, string> ExpectedPermissions =
        new Dictionary<string, string>
        {
            ["CreateCategoryCommand"] = "categories:manage",
            ["UpdateCategoryCommand"] = "categories:manage",
            ["DeleteCategoryCommand"] = "categories:manage",
            ["CreateCustomerCommand"] = "customers:create",
            ["UpdateCustomerCommand"] = "customers:manage",
            ["DeleteCustomerCommand"] = "customers:manage",
            ["UpdateMemberTierCommand"] = "member_tiers:manage",
            ["CreateEmployeeCommand"] = "employees:manage",
            ["UpdateEmployeeCommand"] = "employees:manage",
            ["LockEmployeeCommand"] = "employees:manage",
            ["ResetPasswordCommand"] = "employees:manage",
            ["ResetPinCommand"] = "employees:manage",
            ["CreateStockInVoucherCommand"] = "stock_in_vouchers:manage",
            ["CompleteStockInVoucherCommand"] = "stock_in_vouchers:complete",
            ["CancelStockInVoucherCommand"] = "stock_in_vouchers:manage",
            ["ImportStockInVoucherCommand"] = "stock_in_vouchers:manage",
            ["CreateStockTakeCommand"] = "stock_takes:manage",
            ["UpdateStockTakeItemsCommand"] = "stock_takes:manage",
            ["SubmitStockTakeCommand"] = "stock_takes:manage",
            ["ApproveStockTakeCommand"] = "stock_takes:approve",
            ["DisposeStockCommand"] = "inventory:dispose",
            ["CreateOrderCommand"] = "orders:create_own",
            ["SetDraftOrderItemCommand"] = "orders:create_own",
            ["PrepareAiOrderProposalCommand"] = "orders:create_own",
            ["SelectAiOrderProposalItemCommand"] = "orders:create_own",
            ["RejectAiOrderProposalCommand"] = "orders:create_own",
            ["ConfirmAiOrderProposalCommand"] = "orders:create_own",
            ["AddOrderItemCommand"] = "orders:create_own",
            ["ApplyVoucherCommand"] = "vouchers:apply_own",
            ["CheckoutOrderCommand"] = "payments:create_own",
            ["GenerateQrPaymentCommand"] = "payments:create_own",
            ["ExpirePendingPaymentCommand"] = "payments:read",
            ["CancelOrderCommand"] = "orders:cancel_own",
            ["CreateRoleCommand"] = "roles:manage",
            ["UpdateRoleCommand"] = "roles:manage",
            ["UpdateRolePermissionsCommand"] = "roles:manage",
            ["OpenShiftCommand"] = "shifts:manage_own",
            ["CloseShiftCommand"] = "shifts:manage_own",
            ["CreateStoreCommand"] = "stores:manage",
            ["CreateRegisterCommand"] = "stores:manage",
            ["UpdateStoreCommand"] = "stores:manage",
            ["UpdateStoreStatusCommand"] = "stores:manage",
            ["AssignAdminToStoreCommand"] = "stores:manage",
            ["CreateSupplierCommand"] = "suppliers:manage",
            ["UpdateSupplierCommand"] = "suppliers:manage",
            ["DeleteSupplierCommand"] = "suppliers:manage",
            ["CreateSupplierPaymentCommand"] = "suppliers:pay",
            ["CreatePromotionCommand"] = "promotions:manage",
            ["UpdatePromotionCommand"] = "promotions:manage",
            ["DeletePromotionCommand"] = "promotions:manage",
            ["CreateVoucherCommand"] = "vouchers:manage",
            ["UpdateVoucherCommand"] = "vouchers:manage",
            ["DeleteVoucherCommand"] = "vouchers:manage",
            ["AccruePointsCommand"] = "customers:manage",
            ["RedeemPointsCommand"] = "customers:manage",
            ["AdjustPointsCommand"] = "customers:loyalty_adjust",
            ["CreateProductCommand"] = "products:manage",
            ["UpdateProductCommand"] = "products:manage",
            ["CreateSkuCommand"] = "skus:manage",
            ["UpdateSkuCommand"] = "skus:manage",
            ["DeleteSkuCommand"] = "skus:manage",
            ["CreateUnitConversionCommand"] = "skus:manage",
            ["UpdateUnitConversionCommand"] = "skus:manage",
            ["CreatePriceListCommand"] = "skus:price_override",
            ["BulkImportProductsCommand"] = "products:import",
            ["ExportReportCommand"] = "reports:export",
            ["UpdateStoreConfigCommand"] = "config:manage_store",
            ["UpdateI18nDictionaryCommand"] = "config:manage_global",
            ["CreateStoreLayoutCommand"] = "store_layouts:manage",
            ["UpdateStoreLayoutCommand"] = "store_layouts:manage",
            ["RequestSePayRecoveryCommand"] = "config:manage_global",
            ["CancelBankPaymentCommand"] = "payments:create_own",
            ["RetrySePayTransactionCommand"] = "payments:create_own",
            ["PublishStoreLayoutCommand"] = "store_layouts:approve",
            ["ArchiveStoreLayoutCommand"] = "store_layouts:manage",
            ["CloneStoreLayoutCommand"] = "store_layouts:manage",
            ["UpdateLayoutCellsCommand"] = "store_layouts:manage",
            ["CreateZoneCommand"] = "store_layouts:manage",
            ["UpdateZoneCommand"] = "store_layouts:manage",
            ["DeleteZoneCommand"] = "store_layouts:manage",
            ["CreateShelfCommand"] = "store_layouts:manage",
            ["UpdateShelfCommand"] = "store_layouts:manage",
            ["DeleteShelfCommand"] = "store_layouts:manage",
            ["AddShelfLevelCommand"] = "store_layouts:manage",
            ["UpdateShelfLevelCommand"] = "store_layouts:manage",
            ["DeleteShelfLevelCommand"] = "store_layouts:manage",
            ["AssignProductPlacementCommand"] = "product_placements:manage",
            ["MoveProductPlacementCommand"] = "product_placements:manage",
            ["SetPrimaryPlacementCommand"] = "product_placements:manage",
            ["RemoveProductPlacementCommand"] = "product_placements:manage",
            ["BulkAssignProductPlacementsCommand"] = "product_placements:manage",
            ["PreviewPlacementImportCommand"] = "product_placements:read",
            ["ImportProductPlacementsCommand"] = "product_placements:manage",
        };

    private static readonly HashSet<string> AuthenticationCommands =
    [
        "EmployeeLoginWithPasswordCommand",
        "EmployeeLoginWithPinCommand",
        "RefreshTokenCommand",
        "LogoutCommand",
        "ChangePasswordCommand",
        "ChangePinCommand",
    ];

    // Invoked by checkout after its authorization, inside its existing transaction.
    private static readonly HashSet<string> InternalCommands = [nameof(GenerateInvoiceCommand), nameof(ProcessOrderPaidCommand)];
    // Public callbacks are authorized by provider signature, never an employee permission.
    private static readonly HashSet<string> WebhookCommands = ["ProcessMomoWebhookCommand", "ProcessSePayWebhookCommand"];

    [Fact]
    public void Commands_ShouldDeclareExpectedBusinessPermissions()
    {
        Type[] commandTypes = typeof(CreateCategoryCommand).Assembly
            .GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && IsCommand(type))
            .ToArray();

        commandTypes
            .GroupBy(type => type.Name)
            .Where(group => group.Count() > 1)
            .Should()
            .BeEmpty("command names are used as stable keys in this exhaustive permission test");

        commandTypes
            .Select(type => type.Name)
            .Should()
            .BeEquivalentTo(ExpectedPermissions.Keys.Concat(AuthenticationCommands).Concat(InternalCommands).Concat(WebhookCommands));

        foreach (Type commandType in commandTypes.Where(type => ExpectedPermissions.ContainsKey(type.Name)))
        {
            commandType.Should().Implement<IRequirePermission>();

            var command = (IRequirePermission)RuntimeHelpers.GetUninitializedObject(commandType);
            command.RequiredPermission.Should().Be(ExpectedPermissions[commandType.Name]);
        }

        foreach (Type commandType in commandTypes.Where(type => AuthenticationCommands.Contains(type.Name)))
        {
            commandType.Should().NotImplement<IRequirePermission>(
                "authentication lifecycle commands must remain callable before business authorization");
        }

        foreach (Type commandType in commandTypes.Where(type => InternalCommands.Contains(type.Name)))
        {
            commandType.Should().NotImplement<IRequirePermission>(
                "internal commands inherit the caller's authorized workflow");
        }

        foreach (Type commandType in commandTypes.Where(type => WebhookCommands.Contains(type.Name)))
            commandType.Should().NotImplement<IRequirePermission>("webhooks have no authenticated employee");
    }

    private static bool IsCommand(Type type) =>
        type.GetInterfaces().Any(@interface =>
            @interface == typeof(ICommand) ||
            (@interface.IsGenericType && @interface.GetGenericTypeDefinition() == typeof(ICommand<>)));
}
