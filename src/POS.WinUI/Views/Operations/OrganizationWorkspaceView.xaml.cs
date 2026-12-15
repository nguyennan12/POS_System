using System.Windows.Controls;
using POS.WinUI.ViewModels.Operations;

namespace POS.WinUI.Views.Operations;

public partial class OrganizationWorkspaceView : UserControl
{
    public OrganizationWorkspaceView() => InitializeComponent();

    private void StoresGrid_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && DataContext is OrganizationWorkspaceViewModel vm && vm.CanChangeContext)
        {
            _ = vm.DetailsCommand.ExecuteAsync(null);
        }
    }
}
