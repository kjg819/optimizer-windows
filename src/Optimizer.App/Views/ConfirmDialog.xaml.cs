using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Optimizer.Views;

/// <summary>
/// 앱 스타일 확인 다이얼로그. 기본 버튼은 항상 '아니요'라서 Enter로 실수로 진행하지 않는다.
/// </summary>
public partial class ConfirmDialog : Window
{
    /// <summary>현재 활성 창을 소유자로 삼아 앱 스타일 확인 창을 띄운다.</summary>
    public static bool Ask(
        string title,
        string message,
        string? detail = null,
        bool danger = true,
        string yesText = "예",
        string noText = "아니요")
    {
        var dialog = new ConfirmDialog(title, message, detail, danger, yesText, noText);
        var owner = System.Windows.Application.Current?.Windows
            .OfType<Window>()
            .FirstOrDefault(window => window.IsActive)
            ?? System.Windows.Application.Current?.MainWindow;

        if (owner is not null && !ReferenceEquals(owner, dialog))
        {
            dialog.Owner = owner;
        }

        return dialog.ShowDialog() == true;
    }

    public ConfirmDialog(
        string title,
        string message,
        string? detail = null,
        bool danger = true,
        string yesText = "예",
        string noText = "아니요")
    {
        InitializeComponent();

        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        YesButton.Content = yesText;
        NoButton.Content = noText;

        if (string.IsNullOrWhiteSpace(detail))
        {
            DetailBorder.Visibility = Visibility.Collapsed;
        }
        else
        {
            DetailText.Text = detail;
        }

        if (danger)
        {
            IconText.Text = "!";
            IconText.Foreground = (Brush)FindResource("WarningBrush");
            IconBorder.Background = (Brush)FindResource("ChipWarningBg");
            YesButton.Background = (Brush)FindResource("DangerBrush");
            YesButton.BorderBrush = (Brush)FindResource("DangerBrush");
        }
        else
        {
            IconText.Text = "i";
            IconText.Foreground = (Brush)FindResource("AccentBrush");
            IconBorder.Background = (Brush)FindResource("AccentSoftBrush");
        }

        Loaded += (_, _) => NoButton.Focus();
    }

    private void Yes_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void No_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    // Esc는 '아니요' 버튼의 IsCancel이 처리한다. 여기서 DialogResult를 또 설정하면
    // 닫히는 중에 두 번 설정되어 예외가 발생한다.
}
