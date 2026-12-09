using System.Windows.Controls;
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
}
