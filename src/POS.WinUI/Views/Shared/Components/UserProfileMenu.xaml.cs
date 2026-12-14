using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using POS.WinUI.ViewModels.Operations;

namespace POS.WinUI.Views.Shared.Components;

public partial class UserProfileMenu : UserControl
{
    public AccountNavigationViewModel? AccountNavigation => Application.Current is App ? App.Services.GetService<AccountNavigationViewModel>() : null;
    public UserProfileMenu()
    {
        InitializeComponent();
    }

    private void OnMenuItemClick(object sender, RoutedEventArgs e)
    {
        ProfilePopup.IsOpen = false;
    }
}
