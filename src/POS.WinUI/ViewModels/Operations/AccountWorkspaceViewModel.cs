using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Auth;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;
using POS.WinUI.Views.Auth;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class AccountWorkspaceViewModel(OperationsApiClient api, INavigationService navigation,
    SessionService session) : ApiWorkspaceViewModel(session)
{
    public override string TabId => "Account";
    public override string Title => "Tài khoản của tôi";
    public override string Subtitle => "Thông tin đăng nhập và bảo mật tài khoản";
    [ObservableProperty] private CurrentUserResponse? _profile;
    [ObservableProperty] private string _oldPassword = "";
    [ObservableProperty] private string _newPassword = "";
    [ObservableProperty] private string _confirmPassword = "";
    [ObservableProperty] private string _oldPin = "";
    [ObservableProperty] private string _newPin = "";
    [ObservableProperty] private string _confirmPin = "";
    public override bool HasUnsavedChanges => new[] { OldPassword, NewPassword, ConfirmPassword, OldPin, NewPin, ConfirmPin }.Any(s => s.Length > 0);
    public override Task InitializeAsync() => RunAsync(async ct => { var profile = await api.MeAsync(ct); ct.ThrowIfCancellationRequested(); Profile = profile; });
    [RelayCommand] private Task ChangePasswordAsync() => RunAsync(async ct =>
    {
        Require(OldPassword.Length > 0 && NewPassword.Length >= 6, "Nhập mật khẩu hiện tại và mật khẩu mới ít nhất 6 ký tự.");
        Require(NewPassword == ConfirmPassword, "Xác nhận mật khẩu mới chưa khớp."); Require(NewPassword != OldPassword, "Mật khẩu mới phải khác mật khẩu hiện tại.");
        await api.ChangePasswordAsync(new(OldPassword, NewPassword), ct); ct.ThrowIfCancellationRequested(); EndSession();
    });
    [RelayCommand] private Task ChangePinAsync() => RunAsync(async ct =>
    {
        Require(Regex.IsMatch(OldPin, @"\A[0-9]{6}\z") && Regex.IsMatch(NewPin, @"\A[0-9]{6}\z"), "PIN hiện tại và PIN mới phải gồm đúng 6 chữ số.");
        Require(NewPin == ConfirmPin, "Xác nhận PIN mới chưa khớp."); Require(NewPin != OldPin, "PIN mới phải khác PIN hiện tại.");
        await api.ChangePinAsync(new(OldPin, NewPin), ct); ct.ThrowIfCancellationRequested(); EndSession();
    });
    private void EndSession() { ClearContext(); SessionService.Clear(); navigation.NavigateTo<LoginView>(); }
    protected override void ClearContext() { Profile = null; OldPassword = NewPassword = ConfirmPassword = OldPin = NewPin = ConfirmPin = ""; }
    public override void Dispose() { ClearContext(); base.Dispose(); }
}
