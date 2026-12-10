using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.ViewModels;

namespace Optimizer.Views;

public partial class StartupView : UserControl
{
    private readonly StartupViewModel _viewModel = new();

    public StartupView()
    {
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += async (_, _) => await _viewModel.ActivateAsync();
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
