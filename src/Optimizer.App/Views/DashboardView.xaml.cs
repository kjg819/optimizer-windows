using System.Windows;
using System.Windows.Controls;
using Optimizer.ViewModels;

namespace Optimizer.Views;

public partial class DashboardView : UserControl
{
    public DashboardView(DashboardViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnShowCrashEventsClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is DashboardViewModel viewModel)
        {
            new CrashEventsDialog(viewModel.CrashEvents)
            {
                Owner = Window.GetWindow(this)
            }.ShowDialog();
        }
    }
}
