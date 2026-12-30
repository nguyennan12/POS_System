using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace POS.WinUI.ViewModels.Cashier;

public partial class PosCashierMainViewModel
{
    private readonly DispatcherTimer _phoneScannerTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private Guid? _phoneScannerReceiverId;
    private Guid? _phoneScannerShiftId;
    private bool _phoneScannerPolling;
    private int _phoneScannerVersion;
    private bool _phoneScannerDisposed;
    private int _phoneScannerConsecutiveFailures;
    private DateTimeOffset _lastPhoneScannerWarningAt = DateTimeOffset.MinValue;

    [ObservableProperty] private bool _isPhoneScannerConnected;

    public void OnViewLoaded()
    {
        _phoneScannerDisposed = false;
        if (CurrentShiftId is Guid shiftId && !IsPhoneScannerConnected && _phoneScannerReceiverId is null)
        {
            _ = AttachPhoneScannerAsync(shiftId);
        }
    }

    public void OnViewUnloaded()
    {
        _phoneScannerDisposed = true;
        _clockTimer.Stop();
        StopSePayMonitoring();
        _ = StopPhoneScannerAsync();
    }

    partial void OnCurrentShiftIdChanged(Guid? value)
    {
        if (value.HasValue && !_phoneScannerDisposed) _ = AttachPhoneScannerAsync(value.Value);
        else _ = StopPhoneScannerAsync();
    }

    private async Task AttachPhoneScannerAsync(Guid shiftId, bool silent = false)
    {
        if (_phoneScannerDisposed) return;
        await StopPhoneScannerAsync();
        if (_phoneScannerDisposed || CurrentShiftId != shiftId) return;
        var version = _phoneScannerVersion;
        try
        {
            var receiver = await _cashierScannerApiClient.StartReceiverAsync(shiftId);
            if (receiver is null) throw new InvalidOperationException("Máy chủ không trả về đầu nhận mã.");
            if (_phoneScannerDisposed || version != _phoneScannerVersion || CurrentShiftId != shiftId)
            {
                try { await _cashierScannerApiClient.StopReceiverAsync(receiver.ReceiverId, shiftId); } catch { }
                return;
            }
            _phoneScannerReceiverId = receiver.ReceiverId;
            _phoneScannerShiftId = shiftId;
            IsPhoneScannerConnected = true;
            _phoneScannerTimer.Tick -= OnPhoneScannerTick;
            _phoneScannerTimer.Tick += OnPhoneScannerTick;
            _phoneScannerTimer.Start();
        }
        catch (Exception ex)
        {
            if (!_phoneScannerDisposed && version == _phoneScannerVersion && !silent)
                NotifyPhoneScannerWarning($"Máy quét điện thoại chưa sẵn sàng: {ex.Message}");
        }
    }

    private async Task StopPhoneScannerAsync()
    {
        _phoneScannerVersion++;
        _phoneScannerTimer.Stop();
        _phoneScannerTimer.Tick -= OnPhoneScannerTick;
        var receiverId = _phoneScannerReceiverId;
        var shiftId = _phoneScannerShiftId;
        _phoneScannerReceiverId = null;
        _phoneScannerShiftId = null;
        IsPhoneScannerConnected = false;
        if (receiverId.HasValue && shiftId.HasValue)
        {
            try { await _cashierScannerApiClient.StopReceiverAsync(receiverId.Value, shiftId.Value); }
            catch { /* The receiver expires after missed heartbeats. */ }
        }
    }

    private void NotifyPhoneScannerWarning(string message)
    {
        var now = DateTimeOffset.UtcNow;
        if (now - _lastPhoneScannerWarningAt < TimeSpan.FromSeconds(30))
            return;
        _lastPhoneScannerWarningAt = now;
        ShowWarning(message);
    }

    private async void OnPhoneScannerTick(object? sender, EventArgs e)
    {
        if (_phoneScannerDisposed || _phoneScannerPolling ||
            _phoneScannerReceiverId is not Guid receiverId ||
            _phoneScannerShiftId is not Guid shiftId) return;
        if (CurrentShiftId != shiftId)
        {
            await StopPhoneScannerAsync();
            return;
        }

        var version = _phoneScannerVersion;
        _phoneScannerPolling = true;
        try
        {
            var paused = IsPaymentModalOpen || IsProcessingCheckout;
            var scans = await _cashierScannerApiClient.PollAsync(receiverId, shiftId, paused);
            if (_phoneScannerDisposed || version != _phoneScannerVersion) return;
            _phoneScannerConsecutiveFailures = 0;
            if (paused || scans is null) return;
            foreach (var scan in scans)
            {
                SearchQuery = scan.Barcode;
                await ScanBarcodeAsync();
            }
        }
        catch (Exception ex)
        {
            // Ignore errors from a stale/stopped/unloaded ViewModel so zombie timers can never resurrect.
            if (_phoneScannerDisposed || version != _phoneScannerVersion || CurrentShiftId != shiftId)
                return;

            _phoneScannerTimer.Stop();
            IsPhoneScannerConnected = false;
            _phoneScannerConsecutiveFailures++;

            // First transient expiry/network blip: silently re-attach without spamming a toast.
            if (_phoneScannerConsecutiveFailures > 1)
            {
                NotifyPhoneScannerWarning($"Mất kết nối máy quét điện thoại: {ex.Message}");
            }

            var delaySeconds = Math.Min(15, _phoneScannerConsecutiveFailures * 2);
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
            if (!_phoneScannerDisposed && version == _phoneScannerVersion && CurrentShiftId == shiftId)
                _ = AttachPhoneScannerAsync(shiftId, silent: _phoneScannerConsecutiveFailures <= 1);
        }
        finally
        {
            _phoneScannerPolling = false;
        }
    }
}
