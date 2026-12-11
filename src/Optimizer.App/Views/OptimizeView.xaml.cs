using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.Core.Tweaks;
using Optimizer.ViewModels;

namespace Optimizer.Views;

public partial class OptimizeView : UserControl
{
    private readonly OptimizeViewModel _viewModel = new();

    public OptimizeView()
    {
        InitializeComponent();
        DataContext = _viewModel;
        _viewModel.PreviewConfirmer = ConfirmChangesAsync;
        Loaded += async (_, _) => await _viewModel.ActivateAsync();
    }

    private Task<bool> ConfirmChangesAsync(IReadOnlyList<TweakChange> changes)
    {
        var dialog = new ApplyPreviewDialog(changes)
        {
            Owner = Window.GetWindow(this)
        };

        return Task.FromResult(dialog.ShowDialog() == true);
    }

    private void OnBackgroundAppsClick(object sender, RoutedEventArgs e)
    {
        new BackgroundAppsDialog
        {
            Owner = Window.GetWindow(this)
        }.ShowDialog();
    }

    private void OnRestartDetailsClick(object sender, RoutedEventArgs e)    {
        new RestartDetailsDialog(_viewModel.RestartDetails)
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
            if (_viewModel.RefreshCommand.CanExecute(null))
            {
                _viewModel.RefreshCommand.Execute(null);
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
