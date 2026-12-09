using System.Windows.Controls;
using Optimizer.ViewModels;

namespace Optimizer.Views;

public partial class PersonalizeView : UserControl
{
    private readonly PersonalizeViewModel _viewModel = new();

    public PersonalizeView()
    {
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += async (_, _) => await _viewModel.ActivateAsync();
    }
}
