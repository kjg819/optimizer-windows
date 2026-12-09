using System.Windows;
using System.Windows.Controls;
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
}
