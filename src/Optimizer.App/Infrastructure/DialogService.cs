using System.Windows;
using Optimizer.Views;

namespace Optimizer.Infrastructure;

/// <summary>확인·경고 대화상자를 한 곳에서 띄운다.</summary>
public static class DialogService
{
    public static bool Confirm(
        string title,
        string message,
        string? detail = null,
        bool danger = true,
        string yesText = "예",
        string noText = "아니요") =>
        ConfirmDialog.Ask(title, message, detail, danger, yesText, noText);

    public static void Warn(string message, string title) =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
}
