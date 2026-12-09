using System.Text.Json;

namespace Optimizer.Core.Infrastructure;

/// <summary>창 크기와 마지막 페이지 등 앱 표시 설정.</summary>
public sealed class AppSettings
{
    public double WindowWidth { get; set; } = 1240;

    public double WindowHeight { get; set; } = 780;

    public bool Maximized { get; set; }

    public string LastPage { get; set; } = "dashboard";

    /// <summary>성능 최적화 프리셋 적용 전에 복원 지점을 자동 생성할지.</summary>
    public bool CreateRestorePointBeforeApply { get; set; } = true;

    /// <summary>현재 값을 읽어 일부만 바꾼 뒤 저장한다(다른 화면의 설정을 덮어쓰지 않음).</summary>
    public static void Update(Action<AppSettings> mutate)
    {
        var settings = Load();
        mutate(settings);
        settings.Save();
    }

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(AppPaths.SettingsFile))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(AppPaths.SettingsFile);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            Log.Warn($"설정 파일을 읽지 못했습니다: {ex.Message}");
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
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
