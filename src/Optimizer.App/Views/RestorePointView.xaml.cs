using System.Windows.Controls;
using Optimizer.ViewModels;

namespace Optimizer.Views;

public partial class RestorePointView : UserControl
{
    private readonly RestorePointViewModel _viewModel = new();

    public RestorePointView()
    {
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += async (_, _) => await _viewModel.ActivateAsync();
    }
}
