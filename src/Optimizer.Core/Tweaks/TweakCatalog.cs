using Microsoft.Win32;

namespace Optimizer.Core.Tweaks;

/// <summary>v1 최적화 항목 카탈로그 (63개).</summary>
public static class TweakCatalog
{
    /// <summary>
    /// UI에서 숨기는 항목. 다른 페이지와 같은 레지스트리 값을 중복 관리해 혼란을 주는 항목만 넣는다.
    /// 카탈로그에는 남겨 두어 기존 저널 기록을 계속 복원할 수 있게 한다.
    /// </summary>
    public static IReadOnlySet<string> HiddenIds { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Windows 설정 페이지의 '마우스 가속'과 중복
            "reg.mouse.accel"
        };

    private const string ExplorerAdvanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string ExplorerVisualFx = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects";
    private const string ExplorerSerialize = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize";
    private const string ThemesPersonalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string GameBar = @"Software\Microsoft\GameBar";
    private const string GameDvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
    private const string GameConfigStore = @"System\GameConfigStore";
    private const string SearchKey = @"Software\Microsoft\Windows\CurrentVersion\Search";
    private const string SearchSettings = @"Software\Microsoft\Windows\CurrentVersion\SearchSettings";
    private const string AdvertisingInfo = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo";
    private const string ContentDelivery = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    private const string DeliveryOptimization = @"Software\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Settings";
    private const string PrivacyKey = @"Software\Microsoft\Windows\CurrentVersion\Privacy";
    private const string BackgroundApps = @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications";
    private const string PushNotifications = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";
    private const string CopilotPolicy = @"Software\Policies\Microsoft\Windows\WindowsCopilot";
    private const string EdgePolicy = @"SOFTWARE\Policies\Microsoft\Edge";
    private const string MouseKey = @"Control Panel\Mouse";
    private const string KeyboardKey = @"Control Panel\Keyboard";
    private const string PowerControl = @"SYSTEM\CurrentControlSet\Control\Power";
    private const string PowerSession = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power";
    private const string MmcssGames = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
    private const string MmcssProfile = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string TcpipInterfaces = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";

    private static readonly Guid HighPerformanceScheme = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

    private static readonly Guid ProcessorSubgroup = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid PcieSubgroup = new("501a4d13-42af-4429-9fd1-a8218c268e20");
    private static readonly Guid UsbSubgroup = new("2a737441-1930-4402-8d77-b2bebba308a3");
    private static readonly Guid DiskSubgroup = new("0012ee47-9041-4b5d-9b77-535fba8b1442");

    public static IReadOnlyList<ITweak> CreateAll() => new ITweak[]
    {
        // ===== 서비스 (18) =====
        Service("svc.sysmain", "SysMain", "SysMain (Superfetch) 끄기",
            "백그라운드 디스크 I/O를 줄입니다. SSD에서는 체감 차이가 작을 수 있습니다.",
            desiredStart: 4, defaultStart: 2,
            effectNote: "효과 낮음~보통"),

        Service("svc.diagtrack", "DiagTrack", "원격 분석 서비스 끄기",
            "Windows 사용 데이터 수집/전송을 중단합니다.",
            desiredStart: 4, defaultStart: 2),

        Service("svc.wsearch", "WSearch", "Windows 검색 색인 끄기",
            "파일 색인 부하를 제거합니다. 시작 메뉴/탐색기 검색이 느려질 수 있습니다.",
            desiredStart: 4, defaultStart: 2, risk: RiskLevel.Medium),

        new CompositeTweak("svc.xbox", "Xbox 서비스 수동 전환",
            "게임을 사용하지 않을 때 필요한 Xbox 관련 서비스를 수동으로 돌립니다.",
            TweakCategory.Service, RiskLevel.Low,
            () => new ITweak[]
            {
                Service("svc.xbox", "XblAuthManager", "Xbox 인증 관리자", "Xbox Live 인증 서비스를 수동으로 전환합니다.", 3, 3),
                Service("svc.xbox", "XblGameSave", "Xbox 게임 저장", "Xbox 클라우드 저장 서비스를 수동으로 전환합니다.", 3, 3),
                Service("svc.xbox", "XboxNetApiSvc", "Xbox 네트워크 API", "Xbox 네트워크 서비스를 수동으로 전환합니다.", 3, 3),
                Service("svc.xbox", "XboxGipSvc", "Xbox 입력 장치", "Xbox 컨트롤러 입력 서비스를 수동으로 전환합니다.", 3, 3)
            }),

        Service("svc.mapsbroker", "MapsBroker", "지도 다운로더 끄기",
            "오프라인 지도 다운로드 서비스를 중지합니다.",
            desiredStart: 4, defaultStart: 2),

        Service("svc.pcasvc", "PcaSvc", "호환성 도우미 끄기",
            "프로그램 호환성 자동 점검을 중지합니다.",
            desiredStart: 4, defaultStart: 3),

        Service("svc.spooler", "Spooler", "인쇄 스풀러 수동 전환",
            "인쇄할 때만 스풀러를 시작합니다. 상시 인쇄 환경에서는 켜 두세요.",
            desiredStart: 3, defaultStart: 2, risk: RiskLevel.Medium),

        Service("svc.fax", "Fax", "팩스 서비스 끄기",
            "팩스 송수신 서비스를 사용 안 함으로 변경합니다.",
            desiredStart: 4, defaultStart: 3),

        Service("svc.remoteregistry", "RemoteRegistry", "원격 레지스트리 끄기",
            "외부에서 이 PC 레지스트리에 접근하는 서비스를 중지합니다.",
            desiredStart: 4, defaultStart: 3),

        Service("svc.retaildemo", "RetailDemo", "매장 데모 모드 끄기",
            "소매점 데모용 서비스를 중지합니다.",
            desiredStart: 4, defaultStart: 3),

        Service("svc.wmpnet", "WMPNetworkSvc", "미디어 공유 서비스 끄기",
            "Windows Media Player 네트워크 공유를 중지합니다.",
            desiredStart: 4, defaultStart: 3),

        Service("svc.dmwappush", "dmwappushservice", "기기 관리 푸시 끄기",
            "WAP 푸시 메시지 라우팅 서비스를 중지합니다.",
            desiredStart: 4, defaultStart: 3),

        Service("svc.wer", "WerSvc", "오류 보고 서비스 끄기",
            "프로그램 오류 보고 전송을 중지합니다.",
            desiredStart: 4, defaultStart: 3),

        Service("svc.insider", "wisvc", "Insider 프로그램 끄기",
            "Windows Insider 미리보기 관련 서비스를 중지합니다.",
            desiredStart: 4, defaultStart: 3),

        Service("svc.lfsvc", "lfsvc", "위치 서비스 끄기",
            "앱의 위치 기반 기능이 동작하지 않습니다.",
            desiredStart: 4, defaultStart: 3, risk: RiskLevel.Medium),

        Service("svc.phonesvc", "PhoneSvc", "휴대폰 연동 서비스 끄기",
            "휴대폰과의 연동 기능을 중지합니다.",
            desiredStart: 4, defaultStart: 3),

        Service("svc.nvtelemetry", "NvTelemetryContainer", "NVIDIA 텔레메트리 끄기",
            "NVIDIA 사용 데이터 수집 서비스를 중지합니다. NVIDIA 드라이버가 설치된 PC에만 해당됩니다.",
            desiredStart: 4, defaultStart: 2, effectNote: "NVIDIA 전용"),

        Service("svc.dosvc", "DoSvc", "배달 최적화 서비스 수동 전환",
            "업데이트 배포(P2P) 통신이 필요할 때만 서비스를 시작합니다.",
            desiredStart: 3, defaultStart: 2, effectNote: "업데이트 배포 속도 저하 가능"),

        // ===== 레지스트리 · 개인 설정 (37) =====
        Dword("reg.vfx", "시각 효과 최소화",
            "창 애니메이션·그림자 등 시각 효과를 최소화합니다.",
            RegistryHive.CurrentUser, ExplorerVisualFx, "VisualFXSetting", 2, 0,
            restart: TweakRestart.Logoff, category: TweakCategory.Privacy),

        Text("reg.menu.showdelay", "메뉴 지연 제거",
            "탐색기 우클릭 메뉴가 나타나는 지연(400ms)을 없앱니다.",
            RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "0", "400",
            TweakRestart.Explorer, TweakCategory.Privacy),

        Dword("reg.taskbar.anim", "작업 표시줄 애니메이션 끄기",
            "작업 표시줄 버튼 애니메이션을 끕니다.",
            RegistryHive.CurrentUser, ExplorerAdvanced, "TaskbarAnimations", 0, 1,
            restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        Dword("reg.transparency", "투명 효과 끄기",
            "창 배경 투명/블러 효과를 끕니다.",
            RegistryHive.CurrentUser, ThemesPersonalize, "EnableTransparency", 0, 1,
            restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        Dword("reg.startup.delay", "시작프로그램 지연 제거",
            "로그인 직후 시작프로그램 실행을 지연시키는 설정을 없앱니다.",
            RegistryHive.CurrentUser, ExplorerSerialize, "StartupDelayInMSec", 0, null,
            restart: TweakRestart.Logoff),

        new CompositeTweak("reg.gamedvr", "게임 DVR 끄기",
            "백그라운드 게임 녹화를 끄고 CPU/GPU/디스크 부하를 줄입니다.",
            TweakCategory.Registry, RiskLevel.Low,
            () => new ITweak[]
            {
                Dword("reg.gamedvr", "게임 DVR 사용", "게임 DVR 기능을 끕니다.",
                    RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0, 1),
                Dword("reg.gamedvr", "앱 캡처", "Win+G 백그라운드 캡처를 끕니다.",
                    RegistryHive.CurrentUser, GameDvr, "AppCaptureEnabled", 0, 1)
            }),

        new CompositeTweak("reg.mmcss.games", "게임 작업 우선순위 상향",
            "MMCSS의 'Games' 작업에 높은 CPU/GPU/입출력 우선순위를 부여합니다.",
            TweakCategory.Registry, RiskLevel.Medium,
            () => new ITweak[]
            {
                Dword("reg.mmcss.games", "Priority", "게임 작업 CPU 우선순위.",
                    RegistryHive.LocalMachine, MmcssGames, "Priority", 6, 2,
                    restart: TweakRestart.Boot),
                Dword("reg.mmcss.games", "GPU Priority", "게임 작업 GPU 우선순위.",
                    RegistryHive.LocalMachine, MmcssGames, "GPU Priority", 8, 8,
                    restart: TweakRestart.Boot),
                Text("reg.mmcss.games", "Scheduling Category", "게임 작업 스케줄링 범주.",
                    RegistryHive.LocalMachine, MmcssGames, "Scheduling Category", "High", "Medium",
                    TweakRestart.Boot),
                Text("reg.mmcss.games", "SFIO Priority", "게임 작업 입출력 우선순위.",
                    RegistryHive.LocalMachine, MmcssGames, "SFIO Priority", "High", "Normal",
                    TweakRestart.Boot)
            },
            effectNote: "근거 보통"),

        Text("reg.window.minmax", "창 최소화/최대화 애니메이션 끄기",
            "창이 커지고 작아지는 애니메이션을 끕니다.",
            RegistryHive.CurrentUser, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", "1",
            TweakRestart.Explorer, TweakCategory.Privacy),

        Dword("reg.taskbar.widgets", "작업 표시줄 위젯 끄기",
            "작업 표시줄의 날씨·뉴스 위젯을 숨깁니다.",
            RegistryHive.CurrentUser, ExplorerAdvanced, "TaskbarDa", 0, 1,
            restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        Dword("reg.search.bing", "검색창 Bing 결과 끄기",
            "시작 메뉴 검색에서 웹 결과 표시를 줄입니다.",
            RegistryHive.CurrentUser, SearchKey, "BingSearchEnabled", 0, 1,
            restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        Dword("reg.search.web", "검색 웹 연결 끄기",
            "검색 시 웹으로 전송되는 쿼리를 끕니다.",
            RegistryHive.CurrentUser, SearchKey, "ConnectedSearchUseWeb", 0, 1,
            risk: RiskLevel.Medium, restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        Dword("reg.search.highlights", "검색 하이라이트 끄기",
            "시작 메뉴 검색의 동적 하이라이트 콘텐츠를 끕니다.",
            RegistryHive.CurrentUser, SearchSettings, "IsDynamicSearchBoxEnabled", 0, 1,
            restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        Dword("reg.cortana", "Cortana 비활성",
            "Cortana 음성 비서 기능을 끕니다.",
            RegistryHive.CurrentUser, SearchKey, "AllowCortana", 0, 1,
            restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        Dword("reg.tips", "Windows 팁 알림 끄기",
            "설정·팁 제안 알림을 받지 않습니다.",
            RegistryHive.CurrentUser, ContentDelivery, "SubscribedContent-338389Enabled", 0, 1,
            restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        Dword("reg.suggestions", "앱 추천 알림 끄기",
            "시작 메뉴의 앱 설치 제안을 끕니다.",
            RegistryHive.CurrentUser, ContentDelivery, "SubscribedContent-338388Enabled", 0, 1,
            risk: RiskLevel.Medium, restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        Dword("reg.activity", "활동 기록 전송 끄기",
            "로컬 활동 기록의 Microsoft 전송을 끕니다.",
            RegistryHive.CurrentUser, PrivacyKey, "PublishUserActivities", 0, 1,
            category: TweakCategory.Privacy),

        new CompositeTweak("reg.preinstalled.apps", "사전 설치 앱 자동 설치 차단",
            "Windows가 시작 메뉴 등에서 제안하는 앱을 백그라운드에서 자동 설치하지 않도록 합니다. 다음 로그온 후 적용됩니다.",
            TweakCategory.Privacy, RiskLevel.Medium,
            () => new ITweak[]
            {
                Dword("reg.preinstalled.apps", "사전 설치 앱", "새 사용자에 기본 앱을 자동 설치하지 않습니다.",
                    RegistryHive.CurrentUser, ContentDelivery, "PreInstalledAppsEnabled", 0, 1,
                    restart: TweakRestart.Logoff),
                Dword("reg.preinstalled.apps", "OEM 사전 설치 앱", "PC 제조사 기본 앱의 자동 설치를 막습니다.",
                    RegistryHive.CurrentUser, ContentDelivery, "OemPreInstalledAppsEnabled", 0, 1,
                    restart: TweakRestart.Logoff),
                Dword("reg.preinstalled.apps", "조용한 자동 설치", "백그라운드에서 앱이 조용히 설치되지 않도록 합니다.",
                    RegistryHive.CurrentUser, ContentDelivery, "SilentInstalledAppsEnabled", 0, 1,
                    restart: TweakRestart.Logoff)
            },
            effectNote: "다음 로그온 후 적용"),

        Dword("reg.advertising.id", "광고 ID 끄기",
            "앱이 광고 식별자를 사용하지 않도록 합니다.",
            RegistryHive.CurrentUser, AdvertisingInfo, "Enabled", 0, 1,
            restart: TweakRestart.Logoff, category: TweakCategory.Privacy),

        Dword("reg.deliveryopt", "업데이트 배달 최적화 제한",
            "업데이트를 다른 PC로 배포하지 않도록 LAN 내부로 제한합니다.",
            RegistryHive.CurrentUser, DeliveryOptimization, "DODownloadMode", 1, 3,
            risk: RiskLevel.Medium),

        Text("reg.mouse.hover", "마우스 올림 지연 제거",
            "마우스를 올렸을 때 반응하는 지연을 없앱니다.",
            RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseHoverTime", "0", "400",
            TweakRestart.Logoff, TweakCategory.Privacy),

        Text("reg.keyboard.delay", "키보드 반복 지연 줄이기",
            "키를 누르고 있을 때 반복 입력이 시작되기까지의 지연을 줄입니다. 키 반복에만 적용되며 게임 입력 지연과는 무관합니다.",
            RegistryHive.CurrentUser, KeyboardKey, "KeyboardDelay", "0", "1",
            restart: TweakRestart.Logoff),

        Dword("reg.thumbnail.cache", "썸네일 캐시 사용 안 함",
            "탐색기가 썸네일을 디스크에 저장하지 않습니다. 폴더를 열 때 느려질 수 있습니다.",
            RegistryHive.CurrentUser, ExplorerAdvanced, "DisableThumbnailCache", 1, 0,
            risk: RiskLevel.Medium, restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        Dword("reg.win32priority", "CPU 우선순위 분리 조정",
            "전경 프로그램에 더 많은 CPU 시간을 배분합니다.",
            RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl",
            "Win32PrioritySeparation", 38, 2,
            risk: RiskLevel.Medium, effectNote: "근거 낮음 · 표준 프리셋 제외", restart: TweakRestart.Boot),

        Dword("reg.hags", "하드웨어 GPU 스케줄링 켜기",
            "GPU 스케줄링을 하드웨어로 넘겨 입력 지연을 줄입니다. 재부팅이 필요합니다.",
            RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers",
            "HwSchMode", 2, 1,
            risk: RiskLevel.Medium, reboot: true, effectNote: "GPU 지원 필요",
            restart: TweakRestart.Boot),

        Dword("reg.netthrottling", "네트워크 스로틀링 해제",
            "멀티미디어 재생 시 적용되는 네트워크 대역 제한을 해제합니다.",
            RegistryHive.LocalMachine, MmcssProfile, "NetworkThrottlingIndex", -1, 10,
            risk: RiskLevel.Medium, effectNote: "근거 낮음 · 표준 프리셋 제외", restart: TweakRestart.Boot),

        Dword("reg.copilot", "Windows Copilot 끄기",
            "작업 표시줄의 Copilot 기능을 끕니다.",
            RegistryHive.CurrentUser, CopilotPolicy, "TurnOffWindowsCopilot", 1, null,
            restart: TweakRestart.Explorer, category: TweakCategory.Privacy),

        new CompositeTweak("reg.gamemode", "게임 모드 켜기",
            "게임 실행 시 Windows가 백그라운드 작업을 억제하도록 게임 모드를 자동으로 켭니다.",
            TweakCategory.Registry, RiskLevel.Low,
            () => new ITweak[]
            {
                Dword("reg.gamemode", "자동 게임 모드", "게임 실행 시 게임 모드를 자동으로 켭니다.",
                    RegistryHive.CurrentUser, GameBar, "AutoGameModeEnabled", 1, 0,
                    restart: TweakRestart.Explorer),
                Dword("reg.gamemode", "게임 모드 허용", "게임 모드 사용을 허용합니다.",
                    RegistryHive.CurrentUser, GameBar, "AllowAutoGameMode", 1, 0,
                    restart: TweakRestart.Explorer)
            }),

        new CompositeTweak("reg.gamebar", "Xbox Game Bar 자체 끄기",
            "게임 DVR와 별개로 Game Bar 시작 패널과 Win+G 넥서스를 끕니다.",
            TweakCategory.Privacy, RiskLevel.Low,
            () => new ITweak[]
            {
                Dword("reg.gamebar", "시작 패널", "게임 실행 시 Game Bar 시작 패널을 표시하지 않습니다.",
                    RegistryHive.CurrentUser, GameBar, "ShowStartupPanel", 0, 1,
                    restart: TweakRestart.Explorer),
                Dword("reg.gamebar", "넥서스", "Win+G Game Bar 넥서스를 사용하지 않습니다.",
                    RegistryHive.CurrentUser, GameBar, "UseNexusForGameBarEnabled", 0, 1,
                    restart: TweakRestart.Explorer)
            }),

        new CompositeTweak("reg.mouse.accel", "마우스 가속 끄기",
            "포인터 가속을 꺼서 마우스 이동과 조준을 일정하게 만듭니다. FPS 게임에 유리합니다.",
            TweakCategory.Privacy, RiskLevel.Low,
            () => new ITweak[]
            {
                Text("reg.mouse.accel", "마우스 가속", "포인터 가속을 끕니다.",
                    RegistryHive.CurrentUser, MouseKey, "MouseSpeed", "0", "1",
                    TweakRestart.Logoff),
                Text("reg.mouse.accel", "가속 임계값 1", "첫 번째 가속 임계값을 끕니다.",
                    RegistryHive.CurrentUser, MouseKey, "MouseThreshold1", "0", "6",
                    TweakRestart.Logoff),
                Text("reg.mouse.accel", "가속 임계값 2", "두 번째 가속 임계값을 끕니다.",
                    RegistryHive.CurrentUser, MouseKey, "MouseThreshold2", "0", "10",
                    TweakRestart.Logoff)
            }),

        Dword("reg.background.apps", "백그라운드 앱 실행 제한",
            "앱이 백그라운드에서 계속 실행되지 않도록 제한해 CPU·메모리 사용을 줄입니다.",
            RegistryHive.CurrentUser, BackgroundApps, "GlobalUserDisabled", 1, 0,
            effectNote: "메일·메신저 알림 지연 가능", restart: TweakRestart.Logoff),

        Dword("reg.faststartup", "빠른 시작 끄기",
            "종료 시 커널 상태를 저장하지 않아 드라이버 갱신 꼬임을 줄입니다. 종료가 완전 종료로 바뀝니다.",
            RegistryHive.LocalMachine, PowerSession, "HiberbootEnabled", 0, 1,
            restart: TweakRestart.Shutdown),

        new CompositeTweak("reg.edge.boost", "Edge 시작 부스트·백그라운드 끄기",
            "Edge가 Windows 시작 시 미리 실행되거나 종료 후 백그라운드에 남지 않도록 합니다.",
            TweakCategory.Registry, RiskLevel.Low,
            () => new ITweak[]
            {
                Dword("reg.edge.boost", "시작 부스트", "Windows 시작 시 Edge를 미리 실행하지 않습니다.",
                    RegistryHive.LocalMachine, EdgePolicy, "StartupBoostEnabled", 0, null),
                Dword("reg.edge.boost", "백그라운드 모드", "Edge 종료 후 백그라운드 프로세스를 남기지 않습니다.",
                    RegistryHive.LocalMachine, EdgePolicy, "BackgroundModeEnabled", 0, null)
            },
            effectNote: "Edge 재시작 필요"),

        new CompositeTweak("reg.fse", "전체 화면 최적화 끄기",
            "게임의 독점 전체 화면 사용을 우선해 입력 지연과 프레임 저하 가능성을 줄입니다.",
            TweakCategory.Registry, RiskLevel.Medium,
            () => new ITweak[]
            {
                Dword("reg.fse", "FSE 동작 모드", "전체 화면 최적화 동작을 끕니다.",
                    RegistryHive.CurrentUser, GameConfigStore, "GameDVR_FSEBehaviorMode", 2, 0),
                Dword("reg.fse", "사용자 FSE 설정 우선", "사용자가 끈 전체 화면 최적화를 유지합니다.",
                    RegistryHive.CurrentUser, GameConfigStore, "GameDVR_HonorUserFSEBehaviorMode", 1, 0),
                Dword("reg.fse", "DXGI 호환 모드", "DXGI 전체 화면 호환 동작을 켭니다.",
                    RegistryHive.CurrentUser, GameConfigStore, "GameDVR_DXGIHonorFSEWindowsCompatible", 1, 0)
            },
            effectNote: "게임별 차이 있음"),

        new CompositeTweak("reg.lockscreen.tips", "잠금 화면 팁·광고 끄기",
            "잠금 화면에 표시되는 Windows 팁과 추천 콘텐츠를 끕니다.",
            TweakCategory.Privacy, RiskLevel.Low,
            () => new ITweak[]
            {
                Dword("reg.lockscreen.tips", "잠금 화면 오버레이", "잠금 화면 팁 오버레이를 끕니다.",
                    RegistryHive.CurrentUser, ContentDelivery, "RotatingLockScreenOverlayEnabled", 0, 1),
                Dword("reg.lockscreen.tips", "잠금 화면 추천", "잠금 화면의 추천 콘텐츠를 끕니다.",
                    RegistryHive.CurrentUser, ContentDelivery, "SubscribedContent-338387Enabled", 0, 1)
            }),

        Dword("reg.notifications", "알림(토스트) 끄기",
            "게임 중 방해되는 Windows 토스트 알림을 모두 끕니다.",
            RegistryHive.CurrentUser, PushNotifications, "ToastEnabled", 0, 1,
            risk: RiskLevel.Medium, effectNote: "모든 알림 꺼짐", restart: TweakRestart.Logoff,
            category: TweakCategory.Privacy),

        new CompositeTweak("reg.explorer.recent", "탐색기 최근 파일 표시 끄기",
            "탐색기 홈의 최근 사용 파일·자주 사용 폴더 표시를 꺼 기록 수집과 로딩을 줄입니다.",
            TweakCategory.Privacy, RiskLevel.Low,
            () => new ITweak[]
            {
                Dword("reg.explorer.recent", "최근 문서 추적", "최근 사용한 문서 기록을 남기지 않습니다.",
                    RegistryHive.CurrentUser, ExplorerAdvanced, "Start_TrackDocs", 0, 1,
                    restart: TweakRestart.Explorer),
                Dword("reg.explorer.recent", "최근 파일 표시", "탐색기의 최근 파일 목록을 숨깁니다.",
                    RegistryHive.CurrentUser, ExplorerAdvanced, "ShowRecent", 0, 1,
                    restart: TweakRestart.Explorer),
                Dword("reg.explorer.recent", "자주 사용 폴더 표시", "탐색기의 자주 사용 폴더 목록을 숨깁니다.",
                    RegistryHive.CurrentUser, ExplorerAdvanced, "ShowFrequent", 0, 1,
                    restart: TweakRestart.Explorer)
            }),

        new CompositeTweak("reg.hibernate", "최대 절전 모드 끄기",
            "최대 절전 모드를 사용 안 함으로 설정해 hiberfil.sys 예약 공간을 줄입니다.",
            TweakCategory.Registry, RiskLevel.Medium,
            () => new ITweak[]
            {
                Dword("reg.hibernate", "최대 절전 모드", "최대 절전 모드를 끕니다.",
                    RegistryHive.LocalMachine, PowerControl, "HibernateEnabled", 0, 1,
                    restart: TweakRestart.Boot),
                Dword("reg.hibernate", "기본 최대 절전", "새 전원 구성표에도 최대 절전을 끕니다.",
                    RegistryHive.LocalMachine, PowerControl, "HibernateEnabledDefault", 0, 1,
                    restart: TweakRestart.Boot)
            },
            effectNote: "재부팅 후 적용"),

        // ===== 전원 (6) =====
        new PowerSchemeTweak("power.highperf", "고성능 전원 관리 옵션",
            "CPU가 절전 상태로 내려가지 않도록 고성능 전원 옵션을 적용합니다.",
            HighPerformanceScheme, "고성능"),

        new PowerSettingTweak("power.coreparking", "코어 파킹 해제",
            "모든 CPU 코어를 항상 사용 가능한 상태로 유지합니다.",
            ProcessorSubgroup, new Guid("0cc5b647-c1df-4637-891a-dec35c318583"),
            "코어 파킹 최소 코어", 100, RiskLevel.Medium,
            effectNote: "전력 사용 증가"),

        new PowerSettingTweak("power.minproc", "최소 프로세서 상태 100%",
            "CPU 클럭이 내려가지 않도록 최소 상태를 100%로 고정합니다.",
            ProcessorSubgroup, new Guid("893dee8e-2bef-41e0-89c6-b55d0929964c"),
            "최소 프로세서 상태", 100, RiskLevel.High,
            effectNote: "발열·소비전력 증가",
            // 기록이 없을 때 사용할 일반 기본값. 원래 사용자 값과 다를 수 있다.
            defaultAc: 0, defaultDc: 5),

        new PowerSettingTweak("power.pcieaspm", "PCIe 링크 절전 끄기",
            "그래픽카드·NVMe의 PCIe 링크 전원 관리를 끕니다.",
            PcieSubgroup, new Guid("ee12f906-d277-404b-b6da-e5fa1a576df5"),
            "PCI Express 링크 상태 전원 관리", 0, RiskLevel.Medium),

        new PowerSettingTweak("power.usbsuspend", "USB 선택적 절전 끄기",
            "USB 장치가 유휴 상태에서 전원이 꺼지지 않게 합니다.",
            UsbSubgroup, new Guid("48e6b7a6-50f5-4782-a5d4-53bb8f07e226"),
            "USB 선택적 절전 모드", 0, RiskLevel.Low,
            effectNote: "노트북 배터리 소모 증가"),

        new PowerSettingTweak("power.diskidle", "디스크 끄기 시간 제한 해제",
            "유휴 시 하드디스크를 끄는 시간 제한을 없앱니다.",
            DiskSubgroup, new Guid("6738e2c4-e8a5-4a42-b16a-e040e769756e"),
            "디스크 끄기 시간 제한", 0, RiskLevel.Low),

        // ===== 네트워크 (1) =====
        new CompositeTweak("net.nagle", "Nagle 알고리즘 비활성",
            "네트워크 인터페이스마다 TcpAckFrequency/TCPNoDelay를 적용해 지연을 줄입니다.",
            TweakCategory.Network, RiskLevel.Medium,
            NagleChildren,
            effectNote: "게임별 차이 있음 · 표준 프리셋 제외",
            // 적용 후 비활성화된 어댑터도 저널 기록으로 복원한다.
            revertProvider: context => context.Journal
                .FindAll("net.nagle")
                .Select(RegistryTweak.FromJournalEntry)
                .OfType<ITweak>()
                .ToList(),
            // 기록이 없으면 현재 활성 어댑터를 Windows 기본값으로 되돌린다.
            fallbackToProvider: true),

        // ===== 예약 작업 (1) =====
        new TelemetryTaskTweak()
    };

    private static ServiceTweak Service(
        string id,
        string serviceName,
        string title,
        string description,
        int desiredStart,
        int defaultStart,
        RiskLevel risk = RiskLevel.Low,
        string? effectNote = null) =>
        new(id, serviceName, title, description, desiredStart, defaultStart, risk, effectNote);

    private static RegistryTweak Dword(        string id,
        string title,
        string description,
        RegistryHive hive,
        string keyPath,
        string valueName,
        int desired,
        int? windowsDefault,
        RiskLevel risk = RiskLevel.Low,
        bool reboot = false,
        string? effectNote = null,
        TweakRestart restart = TweakRestart.None,
        TweakCategory category = TweakCategory.Registry) =>
        new(id, title, description, hive, keyPath, valueName,
            RegistryValueKind.DWord, desired, windowsDefault,
            category, risk, effectNote, reboot, restart);

    private static RegistryTweak Text(
        string id,
        string title,
        string description,
        RegistryHive hive,
        string keyPath,
        string valueName,
        string desired,
        string? windowsDefault,
        TweakRestart restart = TweakRestart.None,
        TweakCategory category = TweakCategory.Registry) =>
        new(id, title, description, hive, keyPath, valueName,
            RegistryValueKind.String, desired, windowsDefault,
            category, RiskLevel.Low, null, false, restart);

    private static IReadOnlyList<ITweak> NagleChildren()
    {
        var children = new List<ITweak>();

        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var interfacesKey = baseKey.OpenSubKey(TcpipInterfaces, writable: false);

            if (interfacesKey is null)
            {
                return children;
            }

            foreach (var subName in interfacesKey.GetSubKeyNames())
            {
                using var nic = interfacesKey.OpenSubKey(subName, writable: false);
                if (nic is null || !IsActiveInterface(nic))
                {
                    continue;
                }

                var keyPath = $"{TcpipInterfaces}\\{subName}";

                children.Add(new RegistryTweak("net.nagle", "TcpAckFrequency",
                    "TCP ACK 지연을 끕니다.", RegistryHive.LocalMachine, keyPath,
                    "TcpAckFrequency", RegistryValueKind.DWord, 1, 2,
                    TweakCategory.Network, RiskLevel.Medium, null, false, TweakRestart.Boot));

                children.Add(new RegistryTweak("net.nagle", "TCPNoDelay",
                    "Nagle 알고리즘을 끕니다.", RegistryHive.LocalMachine, keyPath,
                    "TCPNoDelay", RegistryValueKind.DWord, 1, 0,
                    TweakCategory.Network, RiskLevel.Medium, null, false, TweakRestart.Boot));
            }
        }
        catch (Exception ex)
        {
            Infrastructure.Log.Warn($"네트워크 인터페이스 조회 실패: {ex.Message}");
        }

        return children;
    }

    private static bool IsActiveInterface(Microsoft.Win32.RegistryKey nic)
    {
        var ip = nic.GetValue("IPAddress") as string[];
        if (ip is not null && ip.Length > 0 && !string.IsNullOrWhiteSpace(ip[0]))
        {
            return true;
        }

        var dhcp = nic.GetValue("DhcpIPAddress") as string;
        return !string.IsNullOrWhiteSpace(dhcp) && dhcp != "0.0.0.0";
    }
}
