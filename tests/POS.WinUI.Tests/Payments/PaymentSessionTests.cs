using System.Net;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NSubstitute;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Orders;
using POS.Contracts.V1.Payments;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Models.Cfd;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Cashier;

namespace POS.WinUI.Tests.Payments;

[Collection("Bank QR WPF")]
public sealed class PaymentSessionTests
{
    [Theory]
    [InlineData("Cash")]
    [InlineData("Card")]
    public void Paid_cash_and_card_orders_use_the_same_receipt_service(string method) => Run(async f =>
    {
        f.Vm.SelectPaymentMethodCommand.Execute(method);
        await f.Vm.ConfirmPaymentCommand.ExecuteAsync(null);
        await f.ReceiptService.Received(1).PrintAsync(Arg.Any<Guid>());
        Assert.False(f.Vm.IsPaymentModalOpen);
    });

    [Fact]
    public void Unchecked_receipt_option_skips_automatic_printing() => Run(async f =>
    {
        f.Vm.ShouldPrintReceipt = false;
        await f.Vm.ConfirmPaymentCommand.ExecuteAsync(null);
        await f.ReceiptService.DidNotReceive().PrintAsync(Arg.Any<Guid>());
    });

    [Fact]
    public void Momo_refresh_uses_the_selected_wallet_without_recording_cash() => Run(async f =>
    {
        f.Vm.SelectPaymentMethodCommand.Execute("MoMo");
        await f.Vm.RefreshMoMoCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        Assert.NotEmpty(f.RequestedQrAmounts);
        Assert.Equal(105000, f.RequestedQrAmounts[0]);
        Assert.NotNull(f.Vm.MoMoQrCodeImage);
        Assert.Empty(f.Checkouts);
    });

    [Fact]
    public void Selecting_qr_auto_generates_and_allows_switching_methods_or_cancelling() => Run(async f =>
    {
        f.Vm.SelectPaymentMethodCommand.Execute("BankTransfer");
        await f.Vm.RefreshSePayCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        Assert.NotNull(f.Vm.SePayCodeImage);
        Assert.True(f.Vm.CanEditSePaySelection);

        // Switch from VietQR to MoMo: auto-generates MoMo QR immediately
        f.Vm.SelectPaymentMethodCommand.Execute("MoMo");
        await f.Vm.RefreshMoMoCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        Assert.NotNull(f.Vm.MoMoQrCodeImage);
        Assert.True(f.Vm.CanEditSePaySelection);

        // Switch from MoMo to Cash and confirm checkout: cancels pending QR and finishes order
        f.Vm.SelectPaymentMethodCommand.Execute("Cash");
        await f.Vm.ConfirmPaymentCommand.ExecuteAsync(null);
        Assert.False(f.Vm.IsPaymentModalOpen);
        Assert.Single(f.Checkouts);
        Assert.Equal("Cash", f.Checkouts[0].Single().Method);
        await f.ReceiptService.Received(1).PrintAsync(Arg.Any<Guid>());
    });

    [Fact]
    public void Selecting_bank_qr_then_cancelling_modal_closes_cleanly_and_keeps_cart() => Run(async f =>
    {
        f.Vm.SelectPaymentMethodCommand.Execute("BankTransfer");
        await f.Vm.ClosePaymentModalCommand.ExecuteAsync(null);
        Assert.False(f.Vm.IsPaymentModalOpen);
        Assert.False(f.Vm.HasSavedSePayOrder);
        Assert.Single(f.Vm.CartItems);
    });

    [Fact]
    public void Bank_settlement_during_cancel_still_allows_closing_and_keeps_the_paid_order() => Run(async f =>
    {
        f.Split(70000, 35000);
        await f.Vm.RefreshSePayCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        f.BankPaysDuringCancel = true;
        await f.Vm.ClosePaymentModalCommand.ExecuteAsync(null);
        Assert.False(f.Vm.IsPaymentModalOpen);
        Assert.True(f.Vm.HasSavedSePayOrder);
        Assert.Equal(35000, f.Vm.SePayAlreadyPaid);
        Assert.Empty(f.Checkouts);
        await f.Vm.ResumeSePayOrderCommand.ExecuteAsync(null);
        await f.Vm.ConfirmPaymentCommand.ExecuteAsync(null);
        Assert.Single(f.Checkouts);
        Assert.Equal(70000, f.Checkouts[0].Single().Amount);
        Assert.False(f.Vm.HasSavedSePayOrder);
        await f.ReceiptService.Received(1).PrintAsync(Arg.Any<Guid>());
    });

    [Fact]
    public void Zero_qr_allocation_never_collects_cash_from_refresh_button() => Run(async f =>
    {
        f.Split(105000, 0);
        await f.Vm.RefreshSePayCommand.ExecuteAsync(null);
        Assert.Empty(f.Checkouts);
        Assert.Empty(f.RequestedQrAmounts);
    });

    [Fact]
    public void Regenerating_qr_changes_amount_without_collecting_cash_and_cancel_keeps_cart() => Run(async f =>
    {
        f.Split(70000, 35000);
        await f.Vm.RefreshSePayCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        Assert.Equal(35000, f.RequestedQrAmounts.Single());
        Assert.Empty(f.Checkouts);
        Assert.True(f.Vm.CanEditSePaySelection);
        f.Vm.SplitPayments[0].AmountInput = "60,000";
        f.Vm.SplitPayments[1].AmountInput = "45,000";
        Assert.Null(f.Vm.SePayCodeImage);
        await f.Vm.RefreshSePayCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        Assert.Equal(new decimal?[] { 35000, 45000 }, f.RequestedQrAmounts);
        Assert.Empty(f.Checkouts);
        await f.Vm.ClosePaymentModalCommand.ExecuteAsync(null);
        Assert.False(f.Vm.IsPaymentModalOpen);
        Assert.False(f.Vm.HasSavedSePayOrder);
        Assert.Single(f.Vm.CartItems);
    });

    [Fact]
    public void Cash_partial_can_close_and_resume_with_products_on_both_displays_without_collecting_twice() => Run(async f =>
    {
        f.Split(70000, 35000);
        await f.Vm.ConfirmPaymentCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        Assert.Single(f.Checkouts);
        Assert.Equal(70000, f.Checkouts[0].Single().Amount);
        await f.Vm.ClosePaymentModalCommand.ExecuteAsync(null);
        Assert.False(f.Vm.IsPaymentModalOpen);
        Assert.True(f.Vm.HasSavedSePayOrder);
        f.Sync.ClearReceivedCalls();
        await f.Vm.ResumeSePayOrderCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        Assert.True(f.Vm.IsPaymentModalOpen);
        Assert.Single(f.Vm.CartItems);
        Assert.Equal(70000, f.Vm.SePayAlreadyPaid);
        Assert.Equal(35000, f.Vm.SePayAmount);
        await f.Sync.Received().SyncCartAsync(Arg.Is<CfdCartStateDto>(s => s.Items.Count == 1 && s.TotalItems == 1));
        await f.Vm.ConfirmPaymentCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        Assert.Single(f.Checkouts);
        await f.Vm.ClosePaymentModalCommand.ExecuteAsync(null);
        Assert.False(f.Vm.IsPaymentModalOpen);
    });

    [Fact]
    public void Confirming_after_qr_preview_collects_cash_once_then_requests_only_remainder() => Run(async f =>
    {
        f.Split(70000, 35000);
        await f.Vm.RefreshSePayCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        await f.Vm.ConfirmPaymentCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        Assert.Single(f.Checkouts);
        Assert.Equal(70000, f.Checkouts[0].Single().Amount);
        Assert.Equal(35000, f.Vm.SePayAmount);
        await f.Vm.ConfirmPaymentCommand.ExecuteAsync(null);
        f.Vm.StopSePayMonitoring();
        Assert.Single(f.Checkouts);
    });

    private static void Run(Func<Fixture, Task> test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            using var f = new Fixture();
            try { test(f).GetAwaiter().GetResult(); }
            catch (Exception ex) { failure = ex; }
            finally { f.Vm.StopSePayMonitoring(); Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Payment workflow timed out");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class Fixture : IDisposable
    {
        public PosCashierMainViewModel Vm { get; }
        public ICfdSyncService Sync { get; } = Substitute.For<ICfdSyncService>();
        public IPaidSaleReceiptService ReceiptService { get; } = Substitute.For<IPaidSaleReceiptService>();
        public List<decimal?> RequestedQrAmounts { get; } = [];
        public List<PaymentSplitRequest[]> Checkouts { get; } = [];
        public bool BankPaysDuringCancel { get; set; }
        private readonly HttpClient http;
        private readonly string settingsFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        private OrderDetailResponse order;
        private readonly List<OrderPaymentResponse> payments = [];
        private readonly string qrImage;

        public Fixture()
        {
            ReceiptService.PrintAsync(Arg.Any<Guid>()).Returns(new ReceiptPrintResult());
            var session = new SessionService();
            var store = Guid.NewGuid(); var employee = Guid.NewGuid(); var shift = Guid.NewGuid();
            session.SetSession("test", "test", employee.ToString(), "Cashier", "Cashier", store.ToString());
            order = new(Guid.NewGuid(), store, shift, null, null, null, "Draft", "VND", 105000, 0, 0, 105000,
                null, employee, DateTimeOffset.UtcNow, null,
                [new(Guid.NewGuid(), Guid.NewGuid(), "SKU", "Product", 1, 105000, 0, 0, 105000)], [], payments);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(PosCashierMainViewModel.GenerateQrBitmap("test")!));
            using var bytes = new MemoryStream(); encoder.Save(bytes);
            qrImage = "data:image/png;base64," + Convert.ToBase64String(bytes.ToArray());
            http = new HttpClient(new Handler(Respond)) { BaseAddress = new("http://127.0.0.1:1/") };
            // Isolate device persistence and network monitoring from the real cashier installation.
            var settings = (LocalDeviceSettingsService)RuntimeHelpers.GetUninitializedObject(typeof(LocalDeviceSettingsService));
            typeof(LocalDeviceSettingsService).GetField("_settingsFilePath", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(settings, settingsFile);
            typeof(LocalDeviceSettingsService).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(settings, new DeviceSettingsData());
            var network = (NetworkStatusService)RuntimeHelpers.GetUninitializedObject(typeof(NetworkStatusService));
            Vm = new(session, settings, network, Substitute.For<INavigationService>(), Substitute.For<ICfdDisplayService>(), Sync,
                new(http, session), new(http, session), new(http, session), new(http, session), new(http, session),
                new(http, session), new(http, session), new(http, session), new(http, session), new(http, session), new(http, session), ReceiptService);
            Vm.LoadDraftOrder(order);
            Vm.CheckoutCommand.Execute(null);
        }

        public void Split(decimal cash, decimal qr)
        {
            Vm.IsSplitPayment = true;
            Vm.AddSplitPaymentMethodCommand.Execute("BankTransfer");
            Vm.SplitPayments[0].AmountInput = cash.ToString();
            Vm.SplitPayments[0].TenderedCashInput = cash.ToString();
            Vm.SplitPayments[1].AmountInput = qr.ToString();
        }

        private async Task<HttpResponseMessage> Respond(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == $"/api/v1/orders/{order.Id}") return Ok(order);
            if (path.EndsWith("/qr/generate"))
            {
                var command = (await request.Content!.ReadFromJsonAsync<GenerateQrPaymentRequest>())!;
                RequestedQrAmounts.Add(command.Amount);
                var remaining = order.GrandTotal - payments.Where(p => p.Status == "Success").Sum(p => p.Amount);
                var amount = command.Amount ?? remaining;
                var pending = payments.LastOrDefault(p => p.Status == "Pending");
                if (pending is null || pending.Amount != amount)
                {
                    if (pending is not null) payments[payments.IndexOf(pending)] = pending with { Status = "Timeout" };
                    pending = new(Guid.NewGuid(), command.Method, amount, null, null, "Pending", null);
                    payments.Add(pending);
                }
                order = order with { Status = "Confirmed" };
                return Ok(new QrPaymentResponse(pending.Id, order.Id, command.Method, amount, qrImage, null,
                    DateTimeOffset.UtcNow.AddMinutes(10), Mode: "Sandbox"));
            }
            if (path.EndsWith("/checkout"))
            {
                var command = (await request.Content!.ReadFromJsonAsync<CheckoutOrderRequest>())!;
                Checkouts.Add(command.Payments.ToArray());
                foreach (var payment in command.Payments)
                    payments.Add(new(Guid.NewGuid(), payment.Method, payment.Amount, 0, null, "Success", DateTimeOffset.UtcNow));
                var paid = payments.Where(p => p.Status == "Success").Sum(p => p.Amount);
                order = order with { Status = paid >= order.GrandTotal ? "Paid" : "Confirmed" };
                return Ok(new CheckoutResponse(order.Id, order.GrandTotal, paid, 0, order.Status, payments));
            }
            var existing = payments.FirstOrDefault(p => path.Contains(p.Id.ToString()));
            if (existing is not null)
            {
                if (path.EndsWith("/cancel") && existing.Status == "Pending")
                {
                    existing = existing with { Status = BankPaysDuringCancel ? "Success" : "Timeout" };
                    payments[payments.FindIndex(p => p.Id == existing.Id)] = existing;
                }
                return Ok(new PaymentStatusResponse(existing.Id, order.Id, existing.Method, existing.Amount, existing.Status, null, null));
            }
            if (path.EndsWith("/cancel")) { order = order with { Status = "Cancelled" }; return Ok(order); }
            return new(HttpStatusCode.NotFound) { Content = new StringContent("{}") };
        }
        private static HttpResponseMessage Ok<T>(T data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse<T>.Ok(data)) };
        public void Dispose() { Vm.StopSePayMonitoring(); http.Dispose(); File.Delete(settingsFile); }
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(request);
    }
}
