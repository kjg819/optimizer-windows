using System.Windows;
using System.Windows.Input;

namespace Optimizer.Views;

/// <summary>키보드 단축키 안내 (F1). 값을 바꾸지 않는 읽기 전용 창이다.</summary>
public partial class ShortcutsDialog : Window
{
    public ShortcutsDialog()
    {
        InitializeComponent();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
