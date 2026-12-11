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

        // 페이지를 벗어나면 1초 갱신을 멈춘다. (백그라운드 CPU·메모리 사용 최소화)
        Loaded += (_, _) => viewModel.StartLiveUpdates();
        Unloaded += (_, _) => viewModel.StopLiveUpdates();
    }

    private void OnSelectPauseAppsClick(object sender, RoutedEventArgs e)
    {
        new BackgroundAppsDialog
        {
            Owner = Window.GetWindow(this)
        }.ShowDialog();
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
