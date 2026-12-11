using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Optimizer.Core.Diagnostics;
using Optimizer.Core.Infrastructure;
using Optimizer.Infrastructure;

namespace Optimizer.Views;

/// <summary>측정 대상 한 줄.</summary>
public sealed class DropTargetRow : ObservableObject
{
    private int _lost;
    private string _lastText = "—";
    private bool? _lastOk;

    public DropTargetRow(DropTarget target)
    {
        Target = target;
    }

    public DropTarget Target { get; }

    public string Name => Target.Name;

    public string Address => Target.Address;

    public int Lost => _lost;

    public bool HasLoss => _lost > 0;

    public bool IsOk => _lastOk == true && _lost == 0;

    public string StatusText => _lastOk is null ? "대기" : _lastOk.Value ? "정상" : "응답 없음";

    public string LastText => _lastText;

    public string LossText => _lost == 0 ? string.Empty : $"손실 {_lost}";

    public void Reset()
    {
        _lost = 0;
        _lastText = "—";
        _lastOk = null;
        RaiseAll();
    }

    public void Apply(DropProbe probe)
    {
        _lastOk = probe.RttMs is not null;

        if (probe.RttMs is { } rtt)
        {
            _lastText = $"{rtt} ms";
        }
        else
        {
            _lost++;
        }

        RaiseAll();
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(Lost));
        OnPropertyChanged(nameof(HasLoss));
        OnPropertyChanged(nameof(IsOk));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(LastText));
        OnPropertyChanged(nameof(LossText));
    }
}

/// <summary>
/// 공유기·국내 DNS·Cloudflare 동시 핑. 사용자가 누를 때만 측정하고 결과를 로그로 남긴다.
/// </summary>
public partial class NetworkDropDialog : Window
{
    private readonly NetworkDropFinder _finder = new();
    private readonly ObservableCollection<DropTargetRow> _rows = new();
    private CancellationTokenSource? _cts;
    private NetworkDropReport? _report;

    public NetworkDropDialog()
    {
        InitializeComponent();

        TargetsList.ItemsSource = _rows;
        foreach (var target in NetworkDropFinder.CreateTargets())
        {
            _rows.Add(new DropTargetRow(target));
        }

        DurationBox.SelectedIndex = 1;
        Loaded += (_, _) => StartButton.Focus();
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_cts is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        _report = null;
        SetRunning(true);

        foreach (var row in _rows)
        {
            row.Reset();
        }

        VerdictTitle.Text = "측정 중…";
        VerdictDetail.Text = "게임·다운로드를 잠시 멈추면 더 정확합니다.";
        SummaryText.Text = string.Empty;
        LogPathText.Text = "측정이 끝나면 로그 파일이 자동으로 저장됩니다.";

        var seconds = SelectedSeconds();
        var progress = new Progress<NetworkDropProgress>(update =>
        {
            ProgressText.Text = $"{update.Completed} / {update.Total}회 측정";

            foreach (var probe in update.Probes)
            {
                _rows.FirstOrDefault(row =>
                    string.Equals(row.Target.Key, probe.Key, StringComparison.Ordinal))?.Apply(probe);
            }
        });

        try
        {
            _report = await _finder.RunAsync(TimeSpan.FromSeconds(seconds), progress, _cts.Token);
            ApplyReport(_report);
        }
        catch (Exception ex)
        {
            Log.Error("네트워크 끊김 측정 실패", ex);
            VerdictTitle.Text = "측정하지 못했습니다.";
            VerdictDetail.Text = ex.Message;
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetRunning(false);
        }
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        ProgressText.Text = "중지 중…";
        _cts?.Cancel();
    }

    private void ApplyReport(NetworkDropReport report)
    {
        VerdictTitle.Text = report.Verdict.Title;
        VerdictDetail.Text = report.Verdict.Detail;
        ProgressText.Text = report.Completed ? "측정 완료" : "측정 중지";

        SummaryText.Text = $"{report.TotalRounds}회 중 응답 없음 {report.LostRounds}회 · " +
                           $"{report.StartedAt.LocalDateTime:HH:mm:ss}~{report.EndedAt.LocalDateTime:HH:mm:ss}";

        if (!string.IsNullOrWhiteSpace(report.LogPath))
        {
            LogPathText.Text = $"로그: {report.LogPath}";
            OpenLogButton.IsEnabled = true;
        }
        else
        {
            LogPathText.Text = "로그 파일을 저장하지 못했습니다.";
        }

        CopyButton.IsEnabled = true;
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (_report is null)
        {
            return;
        }

        var text = $"{_report.Verdict.Title}{Environment.NewLine}{_report.Verdict.Detail}";

        if (!string.IsNullOrWhiteSpace(_report.LogPath))
        {
            text += $"{Environment.NewLine}{_report.LogPath}";
        }

        try
        {
            Clipboard.SetText(text);
            ProgressText.Text = "결과를 복사했습니다.";
        }
        catch (Exception ex)
        {
            ProgressText.Text = $"복사하지 못했습니다: {ex.Message}";
        }
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_report is not null &&
                !string.IsNullOrWhiteSpace(_report.LogPath) &&
                File.Exists(_report.LogPath))
            {
                var path = _report.LogPath;
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
                {
                    UseShellExecute = true
                });
                return;
            }

            AppPaths.EnsureCreated();
            Directory.CreateDirectory(AppPaths.Logs);
            Process.Start(new ProcessStartInfo(AppPaths.Logs) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ProgressText.Text = $"폴더를 열지 못했습니다: {ex.Message}";
        }
    }

    private int SelectedSeconds()
    {
        if (DurationBox.SelectedItem is System.Windows.Controls.ComboBoxItem { Tag: string tag } &&
            int.TryParse(tag, out var seconds))
        {
            return Math.Clamp(seconds, 10, 300);
        }

        return 60;
    }

    private void SetRunning(bool running)
    {
        StartButton.IsEnabled = !running;
        StopButton.IsEnabled = running;
        DurationBox.IsEnabled = !running;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OnClosed(object? sender, EventArgs e) => _cts?.Cancel();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
