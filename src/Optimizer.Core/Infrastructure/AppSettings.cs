using System.Text.Json;

namespace Optimizer.Core.Infrastructure;

/// <summary>창 크기와 마지막 페이지 등 앱 표시 설정.</summary>
public sealed class AppSettings
{
    public double WindowWidth { get; set; } = 1240;

    public double WindowHeight { get; set; } = 780;

    public bool Maximized { get; set; }

    /// <summary>마지막 창 위치 (DIP). 모니터가 바뀌면 시작 시 보정한다.</summary>
    public double? WindowLeft { get; set; }

    public double? WindowTop { get; set; }

    /// <summary>창 위치를 기억할지. 끄면 다음 실행 시 화면 가운데에 연다.</summary>
    public bool RememberWindowPosition { get; set; } = true;

    public string LastPage { get; set; } = "dashboard";

    /// <summary>시작 화면. "last"면 마지막 페이지, "dashboard"면 항상 대시보드.</summary>
    public string StartPage { get; set; } = "last";

    /// <summary>시작 크기. "last"면 마지막 크기, "monitor"면 현재 모니터 작업 영역.</summary>
    public string StartSize { get; set; } = "last";

    /// <summary>앱 글자 크기. "small", "normal", "large", "xlarge".</summary>
    public string FontScale { get; set; } = "normal";

    /// <summary>앱 테마. "dark", "light", "system".</summary>
    public string Theme { get; set; } = "dark";

    /// <summary>대시보드의 1초 실시간 갱신(CPU·메모리·속도)을 켤지.</summary>
    public bool DashboardLiveUpdates { get; set; } = true;

    /// <summary>시작할 때 GitHub에서 새 버전을 확인할지.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>로그 보관 기간(일).</summary>
    public int LogRetentionDays { get; set; } = 7;

    /// <summary>로그 폴더 최대 크기(바이트).</summary>
    public long LogMaxBytes { get; set; } = 5L * 1024 * 1024;

    /// <summary>성능 최적화 프리셋 적용 전에 복원 지점을 자동 생성할지.</summary>
    public bool CreateRestorePointBeforeApply { get; set; } = true;

    /// <summary>잘못된 값이 들어와도 앱이 안전하게 동작하도록 범위를 맞춘다.</summary>
    public void Normalize()
    {
        WindowWidth = Math.Clamp(WindowWidth, 900, 10000);
        WindowHeight = Math.Clamp(WindowHeight, 420, 10000);
        WindowLeft = NormalizeCoordinate(WindowLeft);
        WindowTop = NormalizeCoordinate(WindowTop);

        if (!RememberWindowPosition)
        {
            WindowLeft = null;
            WindowTop = null;
        }

        LogRetentionDays = Math.Clamp(LogRetentionDays, 1, 90);
        LogMaxBytes = Math.Clamp(LogMaxBytes, 1024 * 1024, 100L * 1024 * 1024);

        StartPage = string.Equals(StartPage, "dashboard", StringComparison.OrdinalIgnoreCase)
            ? "dashboard"
            : "last";

        StartSize = string.Equals(StartSize, "monitor", StringComparison.OrdinalIgnoreCase)
            ? "monitor"
            : "last";

        FontScale = FontScale?.Trim().ToLowerInvariant() switch
        {
            "small" => "small",
            "large" => "large",
            "xlarge" => "xlarge",
            _ => "normal"
        };

        Theme = Theme?.Trim().ToLowerInvariant() switch
        {
            "light" => "light",
            "system" => "system",
            _ => "dark"
        };
    }

    private static double? NormalizeCoordinate(double? value) =>
        value is double coordinate && !double.IsNaN(coordinate) && !double.IsInfinity(coordinate)
            ? coordinate
            : null;

    /// <summary>설정 파일을 읽지 못해 기본값을 사용 중인지. 이 상태에서는 덮어쓰지 않는다.</summary>
    public static bool LastLoadFailed { get; private set; }

    /// <summary>현재 값을 읽어 일부만 바꾼 뒤 저장한다(다른 화면의 설정을 덮어쓰지 않음).</summary>
    public static void Update(Action<AppSettings> mutate)
    {
        var settings = Load();

        if (LastLoadFailed)
        {
            Log.Warn("설정 파일을 읽지 못해 저장을 건너뜁니다. 기존 파일을 덮어쓰지 않습니다.");
            return;
        }

        mutate(settings);
        settings.Save();
    }

    public static AppSettings Load()
    {
        LastLoadFailed = false;

        try
        {
            if (!File.Exists(AppPaths.SettingsFile))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(AppPaths.SettingsFile);
            var settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            settings.Normalize();
            return settings;
        }
        catch (JsonException ex)
        {
            Log.Warn($"설정 JSON이 손상되었습니다. .bad로 보관합니다: {ex.Message}");
            TryBackupCorrupt();
            return new AppSettings();
        }
        catch (IOException ex)
        {
            LastLoadFailed = true;
            Log.Warn($"설정 파일을 읽지 못했습니다(일시적 IO): {ex.Message}");
            return new AppSettings();
        }
        catch (Exception ex)
        {
            LastLoadFailed = true;
            Log.Warn($"설정 파일을 읽지 못했습니다: {ex.Message}");
            return new AppSettings();
        }
    }

    private static void TryBackupCorrupt()
    {
        try
        {
            if (!File.Exists(AppPaths.SettingsFile))
            {
                return;
            }

            var backup = AppPaths.SettingsFile + ".bad";
            if (File.Exists(backup))
            {
                backup = AppPaths.SettingsFile + $".{DateTime.Now:yyyyMMdd-HHmmss}.bad";
            }

            File.Move(AppPaths.SettingsFile, backup, overwrite: false);
        }
        catch
        {
            // 백업 실패는 원본을 건드리지 않는다.
        }
    }

    public void Save()
    {
        try
        {
            Normalize();
            AppPaths.EnsureCreated();
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });

            // 저장 중 크래시로 파일이 잘리는 일을 막기 위해 임시 파일에 쓴 뒤 교체한다.
            var temp = AppPaths.SettingsFile + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, AppPaths.SettingsFile, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warn($"설정 파일을 저장하지 못했습니다: {ex.Message}");
        }
    }
}
