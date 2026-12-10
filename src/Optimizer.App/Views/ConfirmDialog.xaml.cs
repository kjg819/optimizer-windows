using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Optimizer.Views;

/// <summary>
/// 앱 스타일 확인 다이얼로그. 기본 버튼은 항상 '아니요'라서 Enter로 실수로 진행하지 않는다.
/// </summary>
public partial class ConfirmDialog : Window
{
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

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
        }
    }
}
