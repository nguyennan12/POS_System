using System.Data.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Notifications;
using POS.Application.Abstractions.Payments;
using POS.Application.UseCases.Orders.Events;
using POS.Application.UseCases.Payments;
using POS.Application.UseCases.Payments.Commands.GenerateQrPayment;
using POS.Application.UseCases.Payments.DTOs;
using POS.Domain.Common;
using POS.Domain.Employees;
using POS.Domain.Orders;
using POS.Domain.Orders.Enums;
using POS.Domain.Orders.Events;
using POS.Domain.Rbac;
using POS.Domain.Stores;
using POS.Infrastructure.Persistence;
using POS.Infrastructure.Persistence.Repositories;
using POS.Infrastructure.Tests.Stores;

namespace POS.Infrastructure.Tests.Payments;

public class QrPaymentPersistenceTests
{
    [PostgresFact]
    public async Task ConcurrentDuplicateWebhooks_CommitOnePaymentInvoiceAuditAndRealtime()
    {
        await using var f = await Database.CreateAsync();
        var pause = new ReadBarrier("FROM payments");
        await using var a = f.Db(pause);
        await using var b = f.Db(pause);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var first = f.Processor(a, f.Message());
        var second = f.Processor(b, f.Message());
        var results = await Task.WhenAll(first.ProcessAsync(PaymentMethod.MoMo, new(), timeout.Token),
            second.ProcessAsync(PaymentMethod.MoMo, new(), timeout.Token));
        Assert.All(results, r => Assert.True(r.IsSuccess, r.Error.Code));
        await using var verify = f.Db();
        Assert.Equal(PaymentStatus.Success, (await verify.Payments.SingleAsync()).Status);
        Assert.Equal(OrderStatus.Paid, (await verify.Orders.SingleAsync(o => o.Id == f.OrderId)).Status);
        Assert.Equal(1, await verify.Invoices.CountAsync());
        Assert.Equal(1, await verify.AuditLogs.CountAsync());
        Assert.Equal(1, f.Realtime.Count);
        Assert.True(f.Realtime.AllAfterCommit);
        Assert.Equal(2, pause.Arrivals);
    }

    [PostgresFact]
    public async Task ConcurrentDifferentPayments_AggregateOnlySuccessfulAmounts()
    {
        await using var f = await Database.CreateAsync(40);
        var other = await f.AddPaymentAsync(f.OrderId, PaymentMethod.BankTransfer, 60);
        var pause = new ReadBarrier("FROM payments");
        await using var a = f.Db(pause);
        await using var b = f.Db(pause);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var results = await Task.WhenAll(
            f.Processor(a, f.Message()).ProcessAsync(PaymentMethod.MoMo, new(), timeout.Token),
            f.Processor(b, f.Message(other, "second-provider-ref")).ProcessAsync(PaymentMethod.BankTransfer, new(), timeout.Token));
        Assert.All(results, r => Assert.True(r.IsSuccess, r.Error.Code));
        await using var verify = f.Db();
        Assert.Equal(2, await verify.Payments.CountAsync(p => p.Status == PaymentStatus.Success));
        Assert.Equal(OrderStatus.Paid, (await verify.Orders.SingleAsync(o => o.Id == f.OrderId)).Status);
        Assert.Equal(1, await verify.Invoices.CountAsync());
        Assert.Equal(2, await verify.AuditLogs.CountAsync());
        Assert.Equal(2, f.Realtime.Count);
    }

    [PostgresFact]
    public async Task ConcurrentProviderReferenceAcrossOrders_RejectsSecondSettlement()
    {
        await using var f = await Database.CreateAsync();
        var other = await f.AddPaymentAsync(f.SecondOrderId, PaymentMethod.MoMo, 100);
        var pause = new ReadBarrier("FROM payments");
        await using var a = f.Db(pause);
        await using var b = f.Db(pause);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var results = await Task.WhenAll(
            f.Processor(a, f.Message()).ProcessAsync(PaymentMethod.MoMo, new(), timeout.Token),
            f.Processor(b, f.Message(other)).ProcessAsync(PaymentMethod.MoMo, new(), timeout.Token));
        Assert.Single(results, r => r.IsSuccess);
        Assert.Single(results, r => r.IsFailure);
        await using var verify = f.Db();
        Assert.Equal(1, await verify.Payments.CountAsync(p => p.Status == PaymentStatus.Success));
        Assert.Equal(1, await verify.Payments.CountAsync(p => p.Status == PaymentStatus.Pending));
        Assert.Equal(1, await verify.Invoices.CountAsync());
        Assert.Equal(1, await verify.AuditLogs.CountAsync());
    }

    [PostgresFact]
    public async Task ConcurrentGenerate_ReusesOneReservation()
    {
        await using var f = await Database.CreateAsync(seedPayment: false);
        var pause = new ReadBarrier("FROM orders");
        await using var a = f.Db(pause);
        await using var b = f.Db(pause);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var results = await Task.WhenAll(f.Generator(a).Handle(new(f.OrderId, "MoMo"), timeout.Token),
            f.Generator(b).Handle(new(f.OrderId, "MoMo"), timeout.Token));
        Assert.All(results, r => Assert.True(r.IsSuccess, r.Error.Code));
        Assert.Equal(results[0].Value!.PaymentId, results[1].Value!.PaymentId);
        await using var verify = f.Db();
        Assert.Equal(1, await verify.Payments.CountAsync());
        Assert.Equal(1, await verify.AuditLogs.CountAsync());
        Assert.Null((await verify.Payments.SingleAsync()).TransactionRef);
    }

    [PostgresFact]
    public async Task ExpiredQr_GenerateReleasesPendingUniqueIndex_InSameTransaction()
    {
        await using var f = await Database.CreateAsync();
        await using (var seed = f.Db())
        {
            var payment = await seed.Payments.SingleAsync();
            payment.SetQrMetadata(new QrSessionDto("old-qr", null, DateTimeOffset.UtcNow.AddMinutes(-1)).ToJson());
            await seed.SaveChangesAsync();
        }
        await using var db = f.Db();
        var result = await f.Generator(db).Handle(new(f.OrderId, "MoMo"), default);
        Assert.True(result.IsSuccess, result.Error.Code);
        await using var verify = f.Db();
        Assert.Equal(1, await verify.Payments.CountAsync(p => p.Status == PaymentStatus.Timeout));
        Assert.Equal(1, await verify.Payments.CountAsync(p => p.Status == PaymentStatus.Pending));
    }

    [PostgresFact]
    public async Task PartialPaymentPersists_AndInvoiceFailureRollsBackSettlement()
    {
        await using var f = await Database.CreateAsync(40);
        await using (var db = f.Db())
            Assert.True((await f.Processor(db, f.Message()).ProcessAsync(PaymentMethod.MoMo, new(), default)).IsSuccess);
        await using (var verify = f.Db())
        {
            Assert.Equal(OrderStatus.Confirmed, (await verify.Orders.SingleAsync(o => o.Id == f.OrderId)).Status);
            Assert.Equal(PaymentStatus.Success, (await verify.Payments.SingleAsync()).Status);
            Assert.Empty(await verify.Invoices.ToListAsync());
        }
        var remaining = await f.AddPaymentAsync(f.OrderId, PaymentMethod.MoMo, 60);
        await using (var db = f.Db())
        {
            var processor = f.Processor(db, f.Message(remaining, "another-ref"), failInvoice: true);
            await Assert.ThrowsAsync<InjectedInvoiceFailure>(() => processor.ProcessAsync(PaymentMethod.MoMo, new(), default));
        }
        await using var after = f.Db();
        Assert.Equal(PaymentStatus.Pending, (await after.Payments.SingleAsync(p => p.Id == remaining.Id)).Status);
        Assert.Equal(OrderStatus.Confirmed, (await after.Orders.SingleAsync(o => o.Id == f.OrderId)).Status);
        Assert.Empty(await after.Invoices.ToListAsync());
        Assert.Equal(1, await after.AuditLogs.CountAsync());
        Assert.Equal(1, f.Realtime.Count);
    }

    private sealed class InjectedInvoiceFailure : Exception;

    // Stop both readers after a serializable snapshot is established, before either can write.
    private sealed class ReadBarrier(string table) : DbCommandInterceptor
    {
        private int arrivals;
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Arrivals => Math.Min(arrivals, 2);
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("SELECT", StringComparison.Ordinal) && command.CommandText.Contains(table, StringComparison.Ordinal))
            {
                var n = Interlocked.Increment(ref arrivals);
                if (n == 2) ready.TrySetResult();
                if (n <= 2) await ready.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }

    private sealed class Gateway(VerifiedWebhookDto message, PaymentMethod method) : IPaymentGateway
    {
        public PaymentMethod Method => method;
        public Task<Result<QrSessionDto>> GenerateAsync(Payment payment, QrSessionDto session, CancellationToken ct) =>
            Task.FromResult(Result<QrSessionDto>.Success(session with { QrCodeData = "qr:" + payment.MerchantReference }));
        public Result<VerifiedWebhookDto> VerifyWebhook(WebhookEnvelopeDto webhook) => message;
    }

    private sealed class RealtimeSpy : IRealtimeEventPublisher
    {
        private int count;
        public int Count => count;
        public bool AllAfterCommit { get; private set; } = true;
        public Func<bool> Committed { get; set; } = () => true;
        public Task PublishPaymentAsync(PaymentRealtimeDto notification, CancellationToken cancellationToken)
        {
            AllAfterCommit &= Committed();
            Interlocked.Increment(ref count);
            return Task.CompletedTask;
        }
    }

    private static readonly Microsoft.Extensions.Options.IOptions<POS.Infrastructure.Payments.SePayOptions> BankOptions =
        Microsoft.Extensions.Options.Options.Create(new POS.Infrastructure.Payments.SePayOptions {
            Enabled = true, Mode = "Sandbox", BankCode = "MB", ExpectedGateway = "MBBank",
            AccountNo = "123", AccountName = "TEST", WebhookSecret = "test-secret" });

    [PostgresFact]
    public async Task SePay_InboxPersistsBeforeAck_ConcurrentWorkersSettleExactlyOnce()
    {
        await using var f = await Database.CreateAsync(seedPayment: false);
        var p = await f.AddPaymentAsync(f.OrderId, PaymentMethod.BankTransfer, 100);
        await f.ReceiveBankAsync(p, 100, "bank-ref-1");
        await f.ReceiveBankAsync(p, 100, "bank-ref-1");
        await using (var db = f.Db())
        {
            Assert.Single(await db.Set<POS.Infrastructure.Payments.SePayBankTransaction>().ToListAsync());
            Assert.Equal(PaymentStatus.Pending, (await db.Payments.SingleAsync()).Status);
        }
        await using var a = f.Db();
        await using var b = f.Db();
        await Task.WhenAll(f.BankProcessor(a).ProcessNextAsync(default), f.BankProcessor(b).ProcessNextAsync(default));
        await using var verify = f.Db();
        Assert.Equal("Processed", (await verify.Set<POS.Infrastructure.Payments.SePayBankTransaction>().SingleAsync()).Status);
        Assert.Equal(PaymentStatus.Success, (await verify.Payments.SingleAsync()).Status);
        Assert.Equal(OrderStatus.Paid, (await verify.Orders.SingleAsync(o => o.Id == f.OrderId)).Status);
        Assert.Equal(1, await verify.Invoices.CountAsync());
    }

    [PostgresFact]
    public async Task SePay_OptionalGatewayStillValidatesReceivingAccount_AndExplicitGateway()
    {
        foreach (var (gateway, account, expectedStatus) in new[] {
            ("", "123", "Processed"), ("", "other-account", "RequiresReconciliation"),
            ("OtherBank", "123", "RequiresReconciliation") })
        {
            await using var f = await Database.CreateAsync(seedPayment: false);
            var payment = await f.AddPaymentAsync(f.OrderId, PaymentMethod.BankTransfer, 100, gateway, account);
            await f.ReceiveBankAsync(payment, 100, "gateway-test-reference");
            await using var db = f.Db();
            await f.BankProcessor(db).ProcessNextAsync(default);
            Assert.Equal(expectedStatus, (await db.Set<POS.Infrastructure.Payments.SePayBankTransaction>().SingleAsync()).Status);
            Assert.Equal(expectedStatus == "Processed" ? PaymentStatus.Success : PaymentStatus.Pending,
                (await db.Payments.SingleAsync()).Status);
            Assert.Equal(expectedStatus == "Processed" ? 1 : 0, await db.Invoices.CountAsync());
        }
    }

    [PostgresFact]
    public async Task SePay_UnexpectedMoneyIsRetainedWithoutSettlement()
    {
        await using var f = await Database.CreateAsync(seedPayment: false);
        var p = await f.AddPaymentAsync(f.OrderId, PaymentMethod.BankTransfer, 100);
        await f.ReceiveBankAsync(p, 99, "bank-short");
        await f.ReceiveBankAsync(p, 101, "bank-over");
        await using var db = f.Db();
        while (await f.BankProcessor(db).ProcessNextAsync(default)) db.ChangeTracker.Clear();
        Assert.Equal(2, await db.Set<POS.Infrastructure.Payments.SePayBankTransaction>().CountAsync(x => x.Status == "RequiresReconciliation"));
        Assert.Equal(PaymentStatus.Pending, (await db.Payments.SingleAsync()).Status);
        Assert.Equal(0, await db.Invoices.CountAsync());
    }

    [PostgresFact]
    public async Task SePay_LateMoneyOnCancelledOrderIsNeverLostOrPaid()
    {
        await using var f = await Database.CreateAsync(seedPayment: false);
        var p = await f.AddPaymentAsync(f.OrderId, PaymentMethod.BankTransfer, 100);
        await using (var db = f.Db())
        {
            var order = await db.Orders.SingleAsync(x => x.Id == f.OrderId);
            order.Cancel("test"); await db.SaveChangesAsync();
        }
        await f.ReceiveBankAsync(p, 100, "bank-late");
        await using var worker = f.Db();
        await f.BankProcessor(worker).ProcessNextAsync(default);
        Assert.Equal("RequiresReconciliation", (await worker.Set<POS.Infrastructure.Payments.SePayBankTransaction>().SingleAsync()).Status);
        Assert.Equal(OrderStatus.Cancelled, (await worker.Orders.SingleAsync(x => x.Id == f.OrderId)).Status);
        Assert.Equal(0, await worker.Invoices.CountAsync());
    }

    [PostgresFact]
    public async Task SePay_WebhookAndApiRecoveryDeduplicateByBankReference_AndPersistCheckpoint()
    {
        await using var f = await Database.CreateAsync(seedPayment: false);
        var payment = await f.AddPaymentAsync(f.OrderId, PaymentMethod.BankTransfer, 100);
        await f.ReceiveBankAsync(payment, 100, "same-bank-ref");
        await using var db = f.Db();
        var handler = new RecoveryHandler(payment.MerchantReference!);
        var options = Microsoft.Extensions.Options.Options.Create(new POS.Infrastructure.Payments.SePayOptions {
            Enabled = true, Mode = "Sandbox", BankCode = "MB", ExpectedGateway = "MBBank", AccountNo = "123",
            AccountName = "TEST", WebhookSecret = "test-secret", ApiToken = "unit-test-token" });
        var adapter = new POS.Infrastructure.Payments.SePayAdapter(new HttpClient(), options, [], TimeProvider.System);
        var inbox = new POS.Infrastructure.Payments.SePayInbox(db, adapter, options);
        await new POS.Infrastructure.Payments.SePayReconciliationService(new HttpClient(handler), db, inbox, options).RecoverAsync(default);
        Assert.Equal(2, handler.Pages);
        Assert.Equal(2, await db.Set<POS.Infrastructure.Payments.SePayBankTransaction>().CountAsync());
        Assert.Single(await db.Set<POS.Infrastructure.Payments.SePayReconciliationCheckpoint>().ToListAsync());
    }

    private sealed class RecoveryHandler(string code) : HttpMessageHandler
    {
        public int Pages { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Pages++;
            Assert.Equal("userapi-sandbox.sepay.vn", request.RequestUri!.Host);
            Assert.Contains("/v2/transactions?", request.RequestUri.AbsoluteUri);
            Assert.Contains("per_page=100", request.RequestUri.Query);
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            Assert.Equal("unit-test-token", request.Headers.Authorization.Parameter);
            var row = new { id = Guid.NewGuid(), transaction_date = "2026-11-29 10:00:00", account_number = "123", va = "",
                transfer_type = "in", amount_in = Pages == 1 ? 100 : 99, amount_out = 0,
                transaction_content = code, reference_number = Pages == 1 ? "same-bank-ref" : "second-bank-ref", bank_brand_name = "MBBank", code };
            var json = System.Text.Json.JsonSerializer.Serialize(new { status = "success", data = new[] { row }, meta = new { pagination = new { has_more = Pages == 1 } } });
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    [PostgresFact]
    public async Task SePay_WrongBeneficiaryAndClosedShiftRequireReconciliation()
    {
        foreach (var scenario in new[] { "WrongAccount", "ClosedShift", "Expired" })
        {
            await using var f = await Database.CreateAsync(seedPayment: false);
            var payment = await f.AddPaymentAsync(f.OrderId, PaymentMethod.BankTransfer, 100);
            await using (var db = f.Db())
            {
                var p = await db.Payments.SingleAsync();
                var metadata = QrSessionDto.Read(p)!;
                if (scenario == "WrongAccount") p.SetQrMetadata((metadata with { AccountNo = "another-account" }).ToJson());
                if (scenario == "Expired") p.SetQrMetadata((metadata with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1) }).ToJson());
                if (scenario == "ClosedShift") (await db.Shifts.SingleAsync()).Close(0, 0, "test");
                await db.SaveChangesAsync();
            }
            await f.ReceiveBankAsync(payment, 100, "bank-" + scenario);
            await using var worker = f.Db();
            await f.BankProcessor(worker).ProcessNextAsync(default);
            Assert.Equal("RequiresReconciliation", (await worker.Set<POS.Infrastructure.Payments.SePayBankTransaction>().SingleAsync()).Status);
            Assert.Equal(PaymentStatus.Pending, (await worker.Payments.SingleAsync()).Status);
            Assert.Equal(0, await worker.Invoices.CountAsync());
        }
    }

    [PostgresFact]
    public async Task SePay_MixedCash_DeductsStockAndIssuesInvoiceOnce()
    {
        await using var f = await Database.CreateAsync(seedPayment: false);
        await using (var db = f.Db())
        {
            var order = await db.Orders.SingleAsync(x => x.Id == f.OrderId);
            var category = POS.Domain.Products.Category.Create(order.StoreId, "Bank test");
            var product = new POS.Domain.Products.Product(order.StoreId, category.Id, "Item", "piece");
            var sku = new POS.Domain.Products.Sku(product.Id, order.StoreId, "BANK-SKU", "123456", 100, 50, 0, true);
            db.AddRange(category, product, sku, new POS.Domain.Inventory.Stock.StockEntry(order.StoreId, sku.Id, 10),
                new POS.Domain.Inventory.Stock.StockBatch(order.StoreId, sku.Id, "BANK-BATCH", 10),
                new OrderItem(order.Id, sku.Id, 1, 100), Payment.CreateSuccess(order.Id, PaymentMethod.Cash, 50, changeAmount: 10));
            await db.SaveChangesAsync();
        }
        var payment = await f.AddPaymentAsync(f.OrderId, PaymentMethod.BankTransfer, 60);
        await f.ReceiveBankAsync(payment, 60, "mixed-bank-ref");
        await using (var db = f.Db()) await f.BankProcessor(db).ProcessNextAsync(default);
        await f.ReceiveBankAsync(payment, 60, "mixed-bank-ref");
        await using (var db = f.Db()) Assert.False(await f.BankProcessor(db).ProcessNextAsync(default));
        await using var verify = f.Db();
        Assert.Equal(9, (await verify.StockEntries.SingleAsync()).QtyOnHand);
        Assert.Equal(9, (await verify.StockBatches.SingleAsync()).Qty);
        Assert.Equal(1, await verify.StockTransactions.CountAsync());
        Assert.Equal(1, await verify.Invoices.CountAsync());
        var sales = await new ShiftRepository(verify).GetShiftSalesAsync((await verify.Shifts.SingleAsync()).Id);
        Assert.Equal(40, sales.CashSales);
        Assert.Equal(60, sales.QrSales);
        Assert.Equal(2, await verify.Payments.CountAsync(x => x.Status == PaymentStatus.Success));
        Assert.Equal(OrderStatus.Paid, (await verify.Orders.SingleAsync(x => x.Id == f.OrderId)).Status);
    }

    [PostgresFact]
    public async Task SePay_DraftOrderGeneratesQrFromBackendBalance_ThenSettles()
    {
        await using var f = await Database.CreateAsync(seedPayment: false);
        await using var db = f.Db();
        var order = await db.Orders.SingleAsync(x => x.Id == f.OrderId);
        typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(order, OrderStatus.Draft);
        var category = POS.Domain.Products.Category.Create(order.StoreId, "Checkout");
        var product = new POS.Domain.Products.Product(order.StoreId, category.Id, "Item", "piece");
        var sku = new POS.Domain.Products.Sku(product.Id, order.StoreId, "GEN-SKU", "654321", 100, 50, 0, true);
        db.AddRange(category, product, sku, new OrderItem(order.Id, sku.Id, 1, 100),
            new POS.Domain.Inventory.Stock.StockEntry(order.StoreId, sku.Id, 10),
            new POS.Domain.Inventory.Stock.StockBatch(order.StoreId, sku.Id, "GEN-BATCH", 10));
        await db.SaveChangesAsync();
        var adapter = new POS.Infrastructure.Payments.SePayAdapter(new HttpClient(new QrImageHandler()), BankOptions, [], TimeProvider.System);
        var generated = await f.Generator(db, adapter).Handle(new(order.Id, "BankTransfer"), default);
        Assert.True(generated.IsSuccess, generated.Error.Code);
        Assert.Equal(100, generated.Value!.Amount);
        Assert.Equal("123", generated.Value.AccountNo);
        Assert.StartsWith("data:image/png;base64,", generated.Value.QrCodeData);
        var payment = await db.Payments.SingleAsync();
        Assert.Equal(OrderStatus.Confirmed, order.Status);
        await f.ReceiveBankAsync(payment, 100, "generated-ref");
        await using var worker = f.Db();
        await f.BankProcessor(worker).ProcessNextAsync(default);
        Assert.Equal(PaymentStatus.Success, (await worker.Payments.SingleAsync()).Status);
        Assert.Equal(9, (await worker.StockEntries.AsNoTracking().SingleAsync()).QtyOnHand);
        Assert.Equal(1, await worker.Invoices.CountAsync());
    }

    private sealed class QrImageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK) {
                Content = new ByteArrayContent(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=")) };
            response.Content.Headers.ContentType = new("image/png");
            return Task.FromResult(response);
        }
    }

    [PostgresFact]
    public async Task SePay_SideEffectFailureRollsBackSettlement_AndDurableReceiptCanRetry()
    {
        await using var f = await Database.CreateAsync(seedPayment: false);
        var payment = await f.AddPaymentAsync(f.OrderId, PaymentMethod.BankTransfer, 100);
        await f.ReceiveBankAsync(payment, 100, "recovery-ref");
        await using (var db = f.Db())
        {
            await f.BankProcessor(db, failInvoice: true).ProcessNextAsync(default);
            Assert.Equal("Retry", (await db.Set<POS.Infrastructure.Payments.SePayBankTransaction>().SingleAsync()).Status);
            Assert.Equal(PaymentStatus.Pending, (await db.Payments.SingleAsync()).Status);
            Assert.Equal(0, await db.Invoices.CountAsync());
            await db.Set<POS.Infrastructure.Payments.SePayBankTransaction>().ExecuteUpdateAsync(s => s.SetProperty(x => x.RetryAt, DateTime.UtcNow.AddSeconds(-1)));
        }
        await using var restarted = f.Db();
        await f.BankProcessor(restarted).ProcessNextAsync(default);
        Assert.Equal(PaymentStatus.Success, (await restarted.Payments.SingleAsync()).Status);
        Assert.Equal("Processed", (await restarted.Set<POS.Infrastructure.Payments.SePayBankTransaction>().SingleAsync()).Status);
        Assert.Equal(1, await restarted.Invoices.CountAsync());
    }

    private sealed class Database : IAsyncDisposable
    {
        private readonly string schema = "qr_payment_test_" + Guid.NewGuid().ToString("N");
        private string connection = null!;
        public Guid OrderId { get; private set; }
        public Guid SecondOrderId { get; private set; }
        private Guid storeId;
        private Guid employeeId;
        private Payment payment = null!;
        public RealtimeSpy Realtime { get; } = new();

        public static async Task<Database> CreateAsync(decimal amount = 100, bool seedPayment = true)
        {
            var f = new Database();
            f.connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_POSTGRES"))
            { SearchPath = f.schema, Pooling = false }.ConnectionString;
            await using var admin = new NpgsqlConnection(f.connection);
            await admin.OpenAsync();
            await using (var create = new NpgsqlCommand($"CREATE SCHEMA \"{f.schema}\"", admin)) await create.ExecuteNonQueryAsync();
            try
            {
                await using var db = f.Db();
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
                var store = new Store("QR store");
                var role = new Role("Cashier", true);
                var employee = new Employee("Cashier", "qr_cashier", "unused", "unused", role.Id, storeId: store.Id);
                employee.setPinLookUpHash(new string('a', 64));
                var register = new PosRegister(store.Id, "QR register", "QR-01");
                var shift = Shift.Open(store.Id, register.Id, employee.Id, 0);
                var first = Order.CreateDraft(store.Id, shift.Id, employee.Id);
                var second = Order.CreateDraft(store.Id, shift.Id, employee.Id);
                foreach (var order in new[] { first, second })
                {
                    typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(order, OrderStatus.Confirmed);
                    typeof(Order).GetProperty(nameof(Order.GrandTotal))!.SetValue(order, 100m);
                    typeof(Order).GetProperty(nameof(Order.Subtotal))!.SetValue(order, 100m);
                }
                db.AddRange(store, role, employee, register, shift, first, second);
                await db.SaveChangesAsync();
                f.OrderId = first.Id;
                f.SecondOrderId = second.Id;
                f.storeId = store.Id;
                f.employeeId = employee.Id;
                if (seedPayment) f.payment = await f.AddPaymentAsync(first.Id, PaymentMethod.MoMo, amount);
                return f;
            }
            catch { await f.DisposeAsync(); throw; }
        }

        public AppDbContext Db(params IInterceptor[] interceptors) => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection).AddInterceptors(interceptors).Options);

        public async Task<Payment> AddPaymentAsync(Guid orderId, PaymentMethod method, decimal amount, string? gateway = "MBBank", string accountNo = "123")
        {
            var p = Payment.CreatePendingQr(orderId, method, amount, "POS" + Guid.NewGuid().ToString("N")[..20].ToUpperInvariant(),
                new QrSessionDto("qr", null, DateTimeOffset.UtcNow.AddMinutes(15),
                    BankCode: "MB", AccountNo: accountNo, AccountName: "TEST", Gateway: gateway, Mode: "Sandbox", TransferContent: null).ToJson());
            await using var db = Db();
            db.Payments.Add(p);
            await db.SaveChangesAsync();
            return p;
        }

        public VerifiedWebhookDto Message(Payment? target = null, string transactionRef = "same-provider-ref")
        {
            target ??= payment;
            return new(target.MerchantReference!, transactionRef, target.Amount, true, DateTimeOffset.UtcNow, target.OrderId);
        }

        public QrWebhookProcessor Processor(AppDbContext db, VerifiedWebhookDto message, bool failInvoice = false)
        {
            var publisher = Substitute.For<IPublisher>();
            var invoices = new OrderPaidInvoiceHandler(new OrderRepository(db), new StoreRepository(db),
                new InvoiceRepository(db), NullLogger<OrderPaidInvoiceHandler>.Instance);
            publisher.Publish(Arg.Any<OrderPaidDomainEvent>(), Arg.Any<CancellationToken>()).Returns(async call =>
            {
                await invoices.Handle(call.Arg<OrderPaidDomainEvent>(), call.Arg<CancellationToken>());
                if (failInvoice)
                {
                    await db.SaveChangesAsync(); // Ensure rollback is tested after actual SQL writes.
                    throw new InjectedInvoiceFailure();
                }
            });
            var method = db.Payments.AsNoTracking().Single(p => p.MerchantReference == message.MerchantReference).Method;
            // Each caller has its own DbContext; count only after ExecuteSerializableAsync disposed its transaction.
            var realtime = new ContextRealtime(Realtime, db);
            return new([new Gateway(message, method)], new PaymentRepository(db), new AuditLogRepository(db),
                new UnitOfWork(db), publisher, realtime, TimeProvider.System, NullLogger<QrWebhookProcessor>.Instance);
        }

        public async Task ReceiveBankAsync(Payment p, decimal amount, string reference)
        {
            await using var db = Db();
            var options = BankOptions;
            var adapter = new POS.Infrastructure.Payments.SePayAdapter(new HttpClient(), options,
                [new POS.Infrastructure.Payments.SePayWebhookSignatureVerifier(options, TimeProvider.System)], TimeProvider.System);
            var inbox = new POS.Infrastructure.Payments.SePayInbox(db, adapter, options);
            var payload = new SePayWebhookDto(123 + (reference == "bank-over" ? 1 : 0), "MBBank", "2026-11-29 10:00:00", "123", null,
                p.MerchantReference, p.MerchantReference!, "in", "", amount, 0, reference);
            var raw = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(payload, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            var signed = System.Text.Encoding.UTF8.GetBytes(timestamp + ".").Concat(raw).ToArray();
            var signature = "sha256=" + Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData(System.Text.Encoding.UTF8.GetBytes("test-secret"), signed));
            var result = await inbox.ReceiveAsync(new(SePay: payload, RawBody: raw, Signature: signature, Timestamp: timestamp), default);
            Assert.True(result.IsSuccess, result.Error.Code);
        }

        public POS.Infrastructure.Payments.SePaySettlementService BankProcessor(AppDbContext db, bool failInvoice = false)
        {
            var publisher = Substitute.For<IPublisher>();
            var invoices = new OrderPaidInvoiceHandler(new OrderRepository(db), new StoreRepository(db),
                new InvoiceRepository(db), NullLogger<OrderPaidInvoiceHandler>.Instance);
            var inventory = new OrderPaidInventoryHandler(new OrderRepository(db), new StockEntryRepository(db),
                new StockTransactionRepository(db), NullLogger<OrderPaidInventoryHandler>.Instance);
            publisher.Publish(Arg.Any<OrderPaidDomainEvent>(), Arg.Any<CancellationToken>()).Returns(async call =>
            {
                await inventory.Handle(call.Arg<OrderPaidDomainEvent>(), call.Arg<CancellationToken>());
                await invoices.Handle(call.Arg<OrderPaidDomainEvent>(), call.Arg<CancellationToken>());
                if (failInvoice) { await db.SaveChangesAsync(); throw new InjectedInvoiceFailure(); }
            });
            return new(db, publisher, Substitute.For<IRealtimeEventPublisher>(), BankOptions, TimeProvider.System);
        }

        public GenerateQrPaymentCommandHandler Generator(AppDbContext db, IPaymentGateway? gateway = null)
        {
            var access = Substitute.For<IStoreAccessPolicy>();
            access.CanAccessStore(storeId).Returns(true);
            var user = Substitute.For<ICurrentUser>();
            user.EmployeeId.Returns(employeeId);
            var guard = Substitute.For<POS.Application.UseCases.Orders.Services.ICheckoutGuardService>();
            guard.ValidateEmployeeAuthAsync(Arg.Any<CancellationToken>()).Returns(Result<Employee>.Success(db.Employees.Single()));
            guard.ValidatePreCheckoutGuardsAsync(Arg.Any<Order>(), Arg.Any<Employee>(), Arg.Any<CancellationToken>())
                .Returns(Result<(Shift, Store)>.Success((db.Shifts.Single(), db.Stores.Single())));
            guard.ValidateInventoryAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
            var calculation = Substitute.For<POS.Application.UseCases.Orders.Services.ICartCalculationService>();
            calculation.RecalculateAsync(Arg.Any<Order>(), Arg.Any<POS.Domain.Promotions.Voucher>(), Arg.Any<CancellationToken>(), Arg.Any<bool>()).Returns(Result.Success());
            return new(new OrderRepository(db), new PaymentRepository(db), new ShiftRepository(db), access,
                new UnitOfWork(db), [gateway ?? new Gateway(new("", "", 0, false, default), PaymentMethod.MoMo)], new(), TimeProvider.System,
                new AuditLogRepository(db), user, guard, calculation);
        }

        public async ValueTask DisposeAsync()
        {
            await using var admin = new NpgsqlConnection(connection);
            await admin.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private sealed class ContextRealtime(RealtimeSpy spy, AppDbContext db) : IRealtimeEventPublisher
    {
        public Task PublishPaymentAsync(PaymentRealtimeDto notification, CancellationToken cancellationToken)
        {
            Assert.Null(db.Database.CurrentTransaction);
            return spy.PublishPaymentAsync(notification, cancellationToken);
        }
    }
}
