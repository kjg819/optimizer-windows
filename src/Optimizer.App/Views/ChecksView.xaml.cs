using System.Windows.Controls;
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
}
