using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Common;
using POS.WinUI.ViewModels.Shell;
using POS.WinUI.Views.Operations;
using POS.WinUI.Views.Shell;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class AccountNavigationViewModel(IServiceProvider services, SessionService session)
{
    [RelayCommand] private async Task OpenAsync()
    {
        if (!session.IsLoggedIn) return;
        var shell = services.GetRequiredService<MainWindowViewModel>();
        if (shell.CurrentView is ManagementMainView { DataContext: ManagementMainViewModel management })
        {
            var settings = management.NavTabs.FirstOrDefault(t => t.Id == "Settings");
            if (settings == null) return;
            management.SelectTabCommand.Execute(settings);
            if (management.CurrentTabViewModel is ManagementTabViewModelBase { Sections: { } sections }) await sections.SelectCommand.ExecuteAsync("Account");
            return;
        }
        // Cashiers use a normal page and return to the same POS view/cart.
        if (shell.CurrentView is AccountPageView) return;
        var previous = shell.CurrentView;
        var scope = services.CreateScope();
        var account = scope.ServiceProvider.GetRequiredService<AccountWorkspaceViewModel>();
        void Release() { session.SessionChanged -= Release; scope.Dispose(); }
        session.SessionChanged += Release;
        var back = new RelayCommand(() => { if (session.IsLoggedIn) shell.CurrentView = previous; Release(); });
        shell.CurrentView = new AccountPageView { DataContext = new AccountPageModel(account, back) };
        await account.InitializeAsync();
    }
}
public sealed record AccountPageModel(AccountWorkspaceViewModel Account, ICommand BackCommand);
