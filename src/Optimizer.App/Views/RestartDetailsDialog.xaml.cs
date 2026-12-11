using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using Optimizer.ViewModels;

namespace Optimizer.Views;

/// <summary>재시작이 필요한 항목 목록. 값을 바꾸지 않는 읽기 전용 창이다.</summary>
public partial class RestartDetailsDialog : Window
{
    public RestartDetailsDialog(IReadOnlyList<RestartDetailRow> rows)
    {
        InitializeComponent();
        RowsList.ItemsSource = rows;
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
