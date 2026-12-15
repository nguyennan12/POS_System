using System.Windows.Controls;
using POS.WinUI.ViewModels.Operations;

namespace POS.WinUI.Views.Operations;

public partial class SuppliersWorkspaceView : UserControl
{
    public SuppliersWorkspaceView() => InitializeComponent();

    private void SuppliersGrid_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && DataContext is SuppliersWorkspaceViewModel vm && vm.CanChangeContext)
        {
            _ = vm.DetailsCommand.ExecuteAsync(null);
        }
    }
}
