using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Optimizer.ViewModels;

namespace Optimizer.Views;

public partial class CleanupView : UserControl
{
    private readonly CleanupViewModel _viewModel = new();

    public CleanupView()
    {
        InitializeComponent();
        DataContext = _viewModel;

        Loaded += (_, _) => _viewModel.ScrollToTopRequested += OnScrollToTopRequested;
        Unloaded += (_, _) => _viewModel.ScrollToTopRequested -= OnScrollToTopRequested;
    }

    /// <summary>개발/검증용: 화면을 띄우지 않은 상태에서 스캔을 실행한다.</summary>
    public Task ScanNowAsync() => _viewModel.ScanNowAsync();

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
            if (_viewModel.ScanCommand.CanExecute(null))
            {
                _viewModel.ScanCommand.Execute(null);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _viewModel.HasSearch)
        {
            _viewModel.ClearSearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnScrollToTopRequested(object? sender, EventArgs e)
    {
        DependencyObject? current = this;

        while (current is not null)
        {
            if (current is ScrollViewer viewer)
            {
                viewer.ScrollToTop();
                return;
            }

            current = VisualTreeHelper.GetParent(current);
        }
    }

    private void OnFindLargeFilesClick(object sender, RoutedEventArgs e)
    {
        new LargeFileFinderDialog
        {
            Owner = Window.GetWindow(this)
        }.ShowDialog();
    }

    private void OnFolderSizeClick(object sender, RoutedEventArgs e)
    {
        new FolderSizeDialog
        {
            Owner = Window.GetWindow(this)
        }.ShowDialog();
    }

    private void OnDuplicatesClick(object sender, RoutedEventArgs e)
    {
        new DuplicateFinderDialog
        {
            Owner = Window.GetWindow(this)
        }.ShowDialog();
    }

    private void OnShowDetailsClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: CleanupItemViewModel item })
        {
            return;
        }

        var dialog = new CleanupFileListDialog(item)
        {
            Owner = Window.GetWindow(this)
        };

        dialog.ShowDialog();
    }

    private void OnShowFailureDetailsClick(object sender, RoutedEventArgs e)
    {
        var rows = _viewModel.Items
            .Where(item => item.HasFailureDetails)
            .SelectMany(item => item.Failures.Select(failure =>
                new CleanupFailureDisplayRow(item.Name, failure.Path, failure.Reason)))
            .ToList();

        new CleanupFailureDialog(_viewModel.SkipDetail, rows)
        {
            Owner = Window.GetWindow(this)
        }.ShowDialog();
    }
}
