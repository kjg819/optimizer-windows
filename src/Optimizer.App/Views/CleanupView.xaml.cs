using System.Windows.Controls;
using Optimizer.ViewModels;

namespace Optimizer.Views;

public partial class CleanupView : UserControl
{
    private readonly CleanupViewModel _viewModel = new();

    public CleanupView()
    {
        InitializeComponent();
        DataContext = _viewModel;
    }

    /// <summary>개발/검증용: 화면을 띄운 상태에서 스캔을 실행한다.</summary>
    public Task ScanNowAsync() => _viewModel.ScanNowAsync();
}
