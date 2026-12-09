using System.Windows;
using System.Windows.Input;
using Optimizer.Core.Tweaks;

namespace Optimizer.Views;

public partial class ApplyPreviewDialog : Window
{
    public ApplyPreviewDialog(IReadOnlyList<TweakChange> changes)
    {
        InitializeComponent();

        ChangeList.ItemsSource = changes;
        SubtitleText.Text = $"{changes.Count}개 설정이 변경됩니다. 아래 내용을 확인한 뒤 적용하세요.";
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Apply_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
