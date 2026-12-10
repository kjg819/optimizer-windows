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

        // 다른 페이지에서 성능 항목을 바꾼 뒤 돌아오면 변경 이력을 다시 읽는다.
        IsVisibleChanged += async (_, e) =>
        {
            if (e.NewValue is true)
            {
                await _viewModel.ActivateAsync();
            }
        };
    }
}
