using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.ViewModels;

namespace Optimizer.Views;

public partial class ChecksView : UserControl
{
    private readonly ChecksViewModel _viewModel = new();
    private Task? _run;

    public ChecksView()
    {
        InitializeComponent();
        DataContext = _viewModel;
    }

    /// <summary>개발/검증용: 검사가 끝날 때까지 기다린다.</summary>
    public Task RunNowAsync() => _run ??= _viewModel.ActivateAsync();

    private async void OnShareDiagnosticsClick(object sender, RoutedEventArgs e)
    {
        var report = await _viewModel.RunShareDiagnosticsAsync();
        if (report is null)
        {
            return;
        }

        new ShareDiagnosticsDialog(report)
        {
            Owner = Window.GetWindow(this)
        }.ShowDialog();
    }

    private void OnNetworkDropClick(object sender, RoutedEventArgs e)
    {
        new NetworkDropDialog
        {
            Owner = Window.GetWindow(this)
        }.ShowDialog();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            SearchInput.Focus();
            SearchInput.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            if (_viewModel.RunAllCommand.CanExecute(null))
            {
                _viewModel.RunAllCommand.Execute(null);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _viewModel.HasSearch)
        {
            _viewModel.ClearSearchCommand.Execute(null);
            e.Handled = true;
        }
    }
}
