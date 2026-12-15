using System.Windows.Controls;
using POS.WinUI.ViewModels.Operations;
namespace POS.WinUI.Views.Operations;
public partial class RolesWorkspaceView : UserControl
{
    public RolesWorkspaceView() => InitializeComponent();

    private void RolesGrid_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is RolesWorkspaceViewModel vm && vm.Selected != null && !vm.IsEditing && vm.CanChangeContext && vm.DetailsCommand.CanExecute(null))
        {
            vm.DetailsCommand.Execute(null);
        }
    }
}
