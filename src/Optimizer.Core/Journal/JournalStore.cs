using System.Text.Json;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Journal;

/// <summary>
/// 적용 전 원래 값 저장소. 최초 적용 시점의 값을 유지하므로 여러 번 적용해도 복원이 정확하다.
/// 앱 전체가 <see cref="Shared"/> 하나를 사용해 화면 간 저장이 서로 덮어쓰지 않게 한다.
/// </summary>
public sealed class JournalStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly Lazy<JournalStore> SharedLazy =
        new(() => new JournalStore(AppPaths.Journal));

    /// <summary>앱 전체에서 공유하는 저널. 화면별 인스턴스를 만들지 않는다.</summary>
    public static JournalStore Shared => SharedLazy.Value;

    private readonly object _gate = new();
    private readonly string _path;
    private readonly List<JournalEntry> _entries = new();

    public JournalStore(string directory)
    {
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "journal.json");
        Load();
    }

    public string FilePath => _path;

    /// <summary>저장 파일을 읽지 못해 백업(.corrupt)으로 옮겼는지.</summary>
    public bool LoadFailed { get; private set; }

    public IReadOnlyList<JournalEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return _entries.ToList();
            }
        }
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    public IEnumerable<JournalEntry> FindAll(string tweakId)
    {
        lock (_gate)
        {
            return _entries
                .Where(e => string.Equals(e.TweakId, tweakId, StringComparison.Ordinal))
                .ToList();
        }
    }

    public JournalEntry? Find(string tweakId, string target)
    {
        lock (_gate)
        {
            return _entries.FirstOrDefault(e =>
                string.Equals(e.TweakId, tweakId, StringComparison.Ordinal) &&
                string.Equals(e.Target, target, StringComparison.OrdinalIgnoreCase));
        }
    }

    public JournalEntry? FindFirst(string tweakId)
    {
        lock (_gate)
        {
            return _entries.FirstOrDefault(e =>
                string.Equals(e.TweakId, tweakId, StringComparison.Ordinal));
        }
    }

    /// <summary>이미 기록된 항목이면 원래 값을 덮어쓰지 않는다.</summary>
    public void Record(JournalEntry entry)
    {
        lock (_gate)
        {
            if (_entries.Any(e => string.Equals(e.Key, entry.Key, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            _entries.Add(entry);
        }
    }

    public void Remove(JournalEntry entry)
    {
        lock (_gate)
        {
            _entries.Remove(entry);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
        }
    }

    /// <summary>저널을 디스크에 저장한다. 실패하면 false를 돌려주고 변경 전 기록 여부를 호출자가 결정한다.</summary>
    public bool Save()
    {
        lock (_gate)
        {
            try
            {
                var json = JsonSerializer.Serialize(_entries, JsonOptions);
                var temp = _path + ".tmp";
                File.WriteAllText(temp, json);
                File.Move(temp, _path, overwrite: true);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("저널 저장 실패", ex);
                return false;
            }
        }
    }

    /// <summary>다른 인스턴스가 저장한 내용을 다시 읽는다. 읽기 실패 시 기존 내용을 유지한다.</summary>
    public void Reload()
    {
        lock (_gate)
        {
            var previous = _entries.ToList();
            _entries.Clear();
            Load();

            if (LoadFailed)
            {
                _entries.Clear();
                _entries.AddRange(previous);
            }
        }
    }

    private void Load()
    {
        LoadFailed = false;

        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var json = File.ReadAllText(_path);
            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }

            var loaded = JsonSerializer.Deserialize<List<JournalEntry>>(json, JsonOptions);
            if (loaded is null)
            {
                return;
            }

            _entries.AddRange(loaded.Where(e => !string.IsNullOrWhiteSpace(e.TweakId)));
        }
        catch (JsonException ex)
        {
            // JSON이 실제로 깨진 경우에만 백업한다. 일시적 IO 오류는 파일을 건드리지 않는다.
            LoadFailed = true;
            Log.Error("저널 JSON이 손상되었습니다. .corrupt로 보관합니다.", ex);
            TryBackupCorrupt();
        }
        catch (IOException ex)
        {
            // 백신·다른 프로세스가 잠시 잡은 경우. 다음 Reload에서 다시 시도한다.
            LoadFailed = true;
            Log.Warn($"저널을 읽지 못했습니다(일시적 IO). 기존 기록을 유지합니다: {ex.Message}");
        }
        catch (Exception ex)
        {
            LoadFailed = true;
            Log.Error("저널 로드 실패", ex);
        }
    }

    private void TryBackupCorrupt()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var backup = _path + ".corrupt";
            if (File.Exists(backup))
            {
                backup = _path + $".{DateTime.Now:yyyyMMdd-HHmmss}.corrupt";
            }

            File.Move(_path, backup, overwrite: false);
        }
        catch
        {
            // 백업 실패는 원본을 건드리지 않는다.
        }
    }
}
