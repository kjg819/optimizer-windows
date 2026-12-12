using System.Reflection;
using System.Windows;
using System.Windows.Input;
using Optimizer.Core.Infrastructure;
using Optimizer.Infrastructure;
using Optimizer.Views;

namespace Optimizer.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly Dictionary<string, object> _viewCache = new();
    private NavItem _selectedNav;
    private object? _currentView;

    public MainViewModel() : this(CreateDefaultNavItems())
    {
    }

    internal MainViewModel(IReadOnlyList<NavItem> navItems)
    {
        NavItems = navItems;
        _selectedNav = NavItems[0];
        _currentView = Resolve(_selectedNav);

        RecheckCommand = new RelayCommand(() =>
        {
            OnPropertyChanged(nameof(IsElevated));
            OnPropertyChanged(nameof(NeedsElevation));
            OnPropertyChanged(nameof(AdminBadge));
            OnPropertyChanged(nameof(StatusNote));
        });

        ElevateCommand = new RelayCommand(Elevate);
    }

    private static IReadOnlyList<NavItem> CreateDefaultNavItems() => new List<NavItem>
    {
        new("dashboard", "대시보드", () => new DashboardView(new DashboardViewModel())),
        new("optimize", "성능 최적화", () => new OptimizeView()),
        new("cleanup", "파일 정리", () => new CleanupView()),
        new("startup", "시작프로그램", () => new StartupView()),
        new("personalize", "Windows 설정", () => new PersonalizeView()),
        new("checks", "시스템 검사", () => new ChecksView()),
        new("restore", "복원 지점", () => new RestorePointView())
    };

    public IReadOnlyList<NavItem> NavItems { get; }

    public NavItem SelectedNav
    {
        get => _selectedNav;
        set
        {
            if (value is null || !SetProperty(ref _selectedNav, value))
            {
                return;
            }

            CurrentView = Resolve(value);
        }
    }

    public object? CurrentView
    {
        get => _currentView;
        private set => SetProperty(ref _currentView, value);
    }

    /// <summary>대시보드가 이미 만들어졌으면 그 뷰 모델. (설정 변경 즉시 반영용)</summary>
    public DashboardViewModel? Dashboard =>
        _viewCache.TryGetValue("dashboard", out var view) && view is Optimizer.Views.DashboardView dashboard
            ? dashboard.DataContext as DashboardViewModel
            : null;

    public bool IsElevated => AdminGuard.IsElevated;

    /// <summary>화면을 옮겨 다녀도 진행 중인 작업이 있으면 닫기 전에 확인한다.</summary>
    public bool HasRunningWork => HasRunningWorkIn(_viewCache.Values);

    internal static bool HasRunningWorkIn(IEnumerable<object> views) =>
        views.Any(view => view is FrameworkElement { DataContext: IRunningWorkSource { IsBusy: true } });

    /// <summary>창을 닫기 전에 오래 걸리는 정리·적용·검사 작업을 취소한다.</summary>
    public void CancelRunningWork()
    {
        foreach (var view in _viewCache.Values)
        {
            switch (view)
            {
                case CleanupView { DataContext: CleanupViewModel cleanup }:
                    cleanup.CancelRunningWork();
                    break;
                case OptimizeView { DataContext: OptimizeViewModel optimize }:
                    optimize.CancelPending();
                    break;
                case ChecksView { DataContext: ChecksViewModel checks }:
                    checks.CancelRunningWork();
                    break;
            }
        }
    }

    public bool NeedsElevation => !IsElevated;

    /// <summary>관리자 권한으로 앱을 다시 시작한다. 취소하면 아무 일도 하지 않는다.</summary>
    public ICommand ElevateCommand { get; }

    public string AdminBadge => IsElevated ? "관리자 권한" : "읽기 전용 모드";

    public string StatusNote => IsElevated
        ? "모든 최적화 항목을 적용할 수 있습니다."
        : "관리자 권한 없이 실행 중입니다. 시스템 변경은 관리자 권한으로 재실행한 뒤 가능합니다.";

    public string VersionText
    {
        get
        {
            try
            {
                // 단일 파일 배포에서는 Assembly.Location이 비어 있으므로 실행 파일의
                // 파일 버전을 우선 사용한다. (csproj의 <Version>과 항상 일치)
                var assembly = typeof(MainViewModel).Assembly;
                var path = string.IsNullOrEmpty(assembly.Location)
                    ? Environment.ProcessPath
                    : assembly.Location;

                if (!string.IsNullOrEmpty(path))
                {
                    var fileVersion = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileVersion;
                    if (Version.TryParse(fileVersion, out var parsed))
                    {
                        return "v" + parsed.ToString(3);
                    }
                }
            }
            catch
            {
                // 파일 버전을 읽지 못하면 어셈블리 버전으로 대체한다.
            }

            return "v" + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.1.0");
        }
    }

    /// <summary>창 제목·작업 표시줄에 표시할 이름. 버전이 바뀌면 자동으로 따라간다.</summary>
    public string WindowTitle => "Optimizer " + VersionText;

    public ICommand RecheckCommand { get; }

    private void Elevate() => ElevationService.RestartElevated();

    /// <summary>개발/검증용: 키로 페이지를 선택한다.</summary>
    public bool SelectByKey(string key)
    {
        var item = NavItems.FirstOrDefault(n => string.Equals(n.Key, key, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            return false;
        }

        SelectedNav = item;
        return true;
    }

    private object Resolve(NavItem item)
    {
        if (_viewCache.TryGetValue(item.Key, out var cached))
        {
            return cached;
        }

        var view = item.ViewFactory();
        _viewCache[item.Key] = view;
        return view;
    }
}
