using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Optimizer.Core.Diagnostics;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Views;

public partial class CrashEventsDialog : Window
{
    public CrashEventsDialog(IReadOnlyList<CrashEvent> events)
    {
        InitializeComponent();

        EventList.ItemsSource = events;
        CountText.Text = events.Count == 0
            ? "기록 없음"
            : $"{events.Count}건";

        if (events.Count == 0)
        {
            EmptyText.Visibility = Visibility.Visible;
        }
    }

    private void OpenEventViewer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("eventvwr.msc")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Warn($"이벤트 뷰어 열기 실패: {ex.Message}");
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
