using Microsoft.AspNetCore.SignalR.Client;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Payments;

namespace POS.WinUI.Core.ApiClients;

public sealed partial class OrderApiClient
{
    public Task<ApiResponse<SePaySettingsResponse>?> GetBankTransferSettingsAsync(CancellationToken ct = default) =>
        GetAsync<ApiResponse<SePaySettingsResponse>>("api/v1/payments/sepay/settings", ct);

    public Task<ApiResponse<QrPaymentResponse>?> GenerateBankQrAsync(Guid orderId, CancellationToken ct = default) => GenerateQrAsync(orderId, "BankTransfer", ct);
    public Task<ApiResponse<QrPaymentResponse>?> GenerateQrAsync(Guid orderId, string method, CancellationToken ct = default) =>
        PostAsync<ApiResponse<QrPaymentResponse>>("api/v1/payments/qr/generate", new GenerateQrPaymentRequest(orderId, method), ct);

    public Task<ApiResponse<QrPaymentResponse>?> GenerateQrAmountAsync(Guid orderId, string method, decimal? amount) =>
        PostAsync<ApiResponse<QrPaymentResponse>>("api/v1/payments/qr/generate", new GenerateQrPaymentRequest(orderId, method, amount));

    public Task<ApiResponse<PaymentStatusResponse>?> CancelBankPaymentAsync(Guid paymentId, CancellationToken ct = default) =>
        PostAsync<ApiResponse<PaymentStatusResponse>>($"api/v1/payments/{paymentId}/cancel", new { }, ct);

    public Task<ApiResponse<PaymentStatusResponse>?> GetBankPaymentAsync(Guid paymentId, CancellationToken ct = default) =>
        GetAsync<ApiResponse<PaymentStatusResponse>>($"api/v1/payments/{paymentId}/status", ct);

    public async Task MonitorBankPaymentAsync(Guid paymentId, Func<PaymentStatusResponse, Task> update,
        Action disconnected, CancellationToken ct)
    {
        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_http.BaseAddress!, "hubs/payment"), o => o.AccessTokenProvider = () => Task.FromResult(_session.AccessToken))
            .WithAutomaticReconnect().Build();
        // Events trigger authoritative REST reads, never settlement from event data.
        var wake = new SemaphoreSlim(0, 1);
        void Signal() { if (wake.CurrentCount == 0) { try { wake.Release(); } catch (SemaphoreFullException) { } } }
        using var success = hub.On<PaymentStatusResponse>(PaymentHubEvents.PaymentSuccess, _ => Signal());
        using var failed = hub.On<PaymentStatusResponse>(PaymentHubEvents.PaymentFailed, _ => Signal());
        hub.Reconnected += async _ => { await hub.InvokeAsync<object>("SubscribePayment", paymentId, ct); Signal(); };
        hub.Reconnecting += _ => { disconnected(); return Task.CompletedTask; };
        try
        {
            try { await hub.StartAsync(ct); await hub.InvokeAsync<object>("SubscribePayment", paymentId, ct); }
            catch (Exception) when (!ct.IsCancellationRequested) { disconnected(); }
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var result = await GetBankPaymentAsync(paymentId, ct);
                    if (result is { Success: true, Data: not null })
                    {
                        await update(result.Data);
                        if (result.Data.Status is "Success" or "Failed" or "Timeout") return;
                    }
                }
                catch (Exception) when (!ct.IsCancellationRequested) { disconnected(); }
                await wake.WaitAsync(TimeSpan.FromSeconds(3), ct);
            }
        }
        finally { await hub.StopAsync(CancellationToken.None); wake.Dispose(); }
    }
}
