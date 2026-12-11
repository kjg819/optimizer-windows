using Microsoft.Win32;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Settings;

/// <summary>우클릭 '소유권 가져오기'가 사용하는 고정 스크립트. 경로를 인자로 받아 따옴표 문제를 피한다.</summary>
public static class OwnershipScript
{
    public static string Path => System.IO.Path.Combine(AppPaths.Root, "take-ownership.ps1");

    public static void Ensure()
    {
        AppPaths.EnsureCreated();

        const string script =
            "param([Parameter(Mandatory=$true)][string]$Path)\n" +
            "$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())\n" +
            "if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {\n" +
            "  $arguments = @('-NoProfile','-ExecutionPolicy','Bypass','-File',('\"' + $PSCommandPath + '\"'),('\"' + $Path + '\"'))\n" +
            "  Start-Process powershell.exe -Verb RunAs -ArgumentList $arguments\n" +
            "  exit\n" +
            "}\n" +
            "takeown.exe /f $Path /r /d y | Out-Null\n" +
            "icacls.exe $Path /grant '*S-1-5-32-544:F' /t | Out-Null\n";

        try
        {
            System.IO.File.WriteAllText(Path, script, new System.Text.UTF8Encoding(false));
        }
        catch
        {
            // 스크립트를 쓰지 못하면 항목 적용이 실패한다.
        }
    }
}

/// <summary>Windows 설정 화면에서 개별적으로 켜고 끄는 항목.</summary>
public static class SettingsCatalog
{
    /// <summary>
    /// UI에서 숨기는 항목. 성능 최적화 페이지와 같은 값을 중복 관리하는 항목만 넣는다.
    /// 카탈로그에는 남겨 두어 기존 저널 기록을 계속 복원할 수 있게 한다.
    /// </summary>
    public static IReadOnlySet<string> HiddenIds { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // 성능 최적화의 '빠른 시작 끄기'와 반대 방향이라 혼란을 준다.
            "set.quickstart",

            // 성능 최적화의 '탐색기 최근 파일 표시 끄기'가 같은 값을 더 넓게 다룬다.
            "set.recent.files"
        };

    private const string ExplorerAdvanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    /// <summary>Windows 11 클래식(구형) 우클릭 메뉴를 켜는 CLSID.</summary>
    private const string ClassicMenuClsid =
        @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32";

    /// <summary>탐색기 왼쪽 창의 '홈' 항목.</summary>
    private const string HomeClsid = @"Software\Classes\CLSID\{f874310e-b6b7-47dc-bc84-b9e6b38f5903}";

    /// <summary>탐색기 왼쪽 창의 '갤러리' 항목.</summary>
    private const string GalleryClsid = @"Software\Classes\CLSID\{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}";

    private const string PinnedToNavPane = "System.IsPinnedToNameSpaceTree";

    public static IReadOnlyList<ITweak> CreateAll() => new ITweak[]
    {
        Dword("set.fileext", "파일 확장자 표시",
            "탐색기에서 파일 확장자를 항상 표시합니다.",
            ExplorerAdvanced, "HideFileExt", 0, 1),

        Dword("set.hidden", "숨김 파일 표시",
            "숨김 속성 파일과 폴더를 표시합니다.",
            ExplorerAdvanced, "Hidden", 1, 2),

        Dword("set.recent.files", "최근 사용한 파일 숨기기",
            "탐색기 홈에 최근 파일 목록을 표시하지 않습니다.",
            ExplorerAdvanced, "Start_TrackDocs", 0, 1),

        Dword("set.start.recommend", "시작 메뉴 추천 항목 숨기기",
            "시작 메뉴의 추천(권장) 영역을 비웁니다.",
            ExplorerAdvanced, "Start_IrisRecommendations", 0, 1),

        Dword("set.start.recentapps", "시작 메뉴 최근 앱 숨기기",
            "시작 메뉴에 최근에 연 앱을 표시하지 않습니다.",
            ExplorerAdvanced, "Start_TrackProgs", 0, 1),

        Dword("set.taskbar.left", "작업 표시줄 왼쪽 정렬",
            "가운데 정렬 대신 왼쪽 정렬을 사용합니다.",
            ExplorerAdvanced, "TaskbarAl", 0, 1),

        Dword("set.clock.seconds", "시계에 초 표시",
            "작업 표시줄 시계에 초 단위를 표시합니다.",
            ExplorerAdvanced, "ShowSecondsInSystemClock", 1, 0),

        Dword("set.search.icon", "작업 표시줄 검색 아이콘만 표시",
            "검색 상자를 아이콘으로 줄여 공간을 확보합니다.",
            ExplorerAdvanced, "SearchboxTaskbarMode", 1, 2),

        Dword("set.explorer.thispc", "탐색기 시작 위치를 내 PC로",
            "파일 탐색기를 열면 '내 PC'에서 시작합니다.",
            ExplorerAdvanced, "LaunchTo", 1, 2),

        Text("set.pointer.shadow", "마우스 포인터 그림자 끄기",
            "포인터 그림자를 꺼서 그리기 부하를 줄입니다.",
            @"Control Panel\Cursors", "CursorShadow", "0", "1"),

        new CompositeTweak("set.mouse.accel", "마우스 가속 끄기",
            "포인터 가속을 꺼서 손 움직임과 커서 이동을 일치시킵니다.",
            TweakCategory.Registry, RiskLevel.Low,
            () => new ITweak[]
            {
                Text("set.mouse.accel", "MouseSpeed", "가속 사용 안 함.",
                    @"Control Panel\Mouse", "MouseSpeed", "0", "1"),
                Text("set.mouse.accel", "MouseThreshold1", "가속 임계값 1.",
                    @"Control Panel\Mouse", "MouseThreshold1", "0", "6"),
                Text("set.mouse.accel", "MouseThreshold2", "가속 임계값 2.",
                    @"Control Panel\Mouse", "MouseThreshold2", "0", "10")
            },
            effectNote: "FPS 조준에 유리"),

        Dword("set.taskbar.nocombine", "작업 표시줄 단추 결합 안 함",
            "같은 앱 창을 하나로 묶지 않고 각각 표시합니다. 창이 많으면 작업 표시줄이 길어집니다.",
            ExplorerAdvanced, "TaskbarGlomLevel", 2, 0, TweakRestart.Explorer),

        Dword("set.home.hide", "탐색기 '홈' 숨기기",
            "파일 탐색기 왼쪽 창에서 홈 항목을 숨깁니다.",
            HomeClsid, PinnedToNavPane, 0, 1, TweakRestart.Explorer),

        Dword("set.gallery.hide", "탐색기 '갤러리' 숨기기",
            "파일 탐색기 왼쪽 창에서 갤러리 항목을 숨깁니다. 사진 파일은 그대로 남습니다.",
            GalleryClsid, PinnedToNavPane, 0, 1, TweakRestart.Explorer),

        new RegistryKeyTweak("set.classic.menu", "Windows 10 스타일 클래식 우클릭 메뉴",
            "파일 우클릭 시 '더 많은 옵션 표시'를 거치지 않고 예전 메뉴를 바로 엽니다.",
            Microsoft.Win32.RegistryHive.CurrentUser,
            ClassicMenuClsid,
            defaultValue: string.Empty,
            effectNote: "Windows 11 24H2 이상에서도 동작"),

        new ShellCommandTweak("set.context.takeownership", "우클릭에 '소유권 가져오기' 추가",
            "파일·폴더 우클릭 메뉴에서 관리자 권한으로 소유권과 전체 권한을 가져옵니다.",
            "OptimizerTakeOwnership",
            new[]
            {
                new ShellVerbTarget(@"*\shell", "%1"),
                new ShellVerbTarget(@"Directory\shell", "%1"),
                new ShellVerbTarget(@"Directory\Background\shell", "%V")
            },
            new[]
            {
                new KeyValuePair<string, string>("MUIVerb", "소유권 가져오기"),
                new KeyValuePair<string, string>("Icon", @"%SystemRoot%\System32\imageres.dll,-78"),
                new KeyValuePair<string, string>("NoWorkingDirectory", string.Empty)
            },
            "powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"%LOCALAPPDATA%\\Optimizer\\take-ownership.ps1\" \"{0}\"",
            effectNote: "실행할 때마다 UAC 승인 창이 뜹니다"),

        new ShellCommandTweak("set.context.terminal", "우클릭에 '터미널에서 열기' 추가",
            "폴더 우클릭 메뉴에서 Windows Terminal을 해당 경로로 엽니다.",
            "OptimizerOpenTerminal",
            new[]
            {
                new ShellVerbTarget(@"Directory\shell", "%1"),
                new ShellVerbTarget(@"Directory\Background\shell", "%V")
            },
            new[]
            {
                new KeyValuePair<string, string>("MUIVerb", "터미널에서 열기"),
                new KeyValuePair<string, string>("Icon", @"%SystemRoot%\System32\conhost.exe")
            },
            "wt.exe -d \"{0}\"",
            effectNote: "Windows Terminal이 설치된 Windows 11 기준"),

        new RegistryTweak("set.quickstart", "빠른 시작 켜기",
            "종료 시 커널 상태를 저장해 다음 부팅을 빠르게 합니다. 재부팅 후 적용됩니다.",
            RegistryHive.LocalMachine,
            @"SYSTEM\CurrentControlSet\Control\Session Manager\Power",
            "HiberbootEnabled", RegistryValueKind.DWord, 1, 0,
            TweakCategory.Registry, RiskLevel.Medium, "듀얼부팅 환경에서 문제가 될 수 있음")
    };

    private static RegistryTweak Dword(
        string id,
        string title,
        string description,
        string keyPath,
        string valueName,
        int desired,
        int windowsDefault,
        TweakRestart restart = TweakRestart.None) =>
        new(id, title, description, RegistryHive.CurrentUser, keyPath, valueName,
            RegistryValueKind.DWord, desired, windowsDefault, restart: restart);

    private static RegistryTweak Text(
        string id,
        string title,
        string description,
        string keyPath,
        string valueName,
        string desired,
        string windowsDefault) =>
        new(id, title, description, RegistryHive.CurrentUser, keyPath, valueName,
            RegistryValueKind.String, desired, windowsDefault);
}
