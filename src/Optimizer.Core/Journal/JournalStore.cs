using System.Text.Json;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Journal;

/// <summary>
/// 적용 전 원래 값 저장소. 최초 적용 시점의 값을 유지하므로 여러 번 적용해도 복원이 정확하다.
/// </summary>
public sealed class JournalStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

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

    public IReadOnlyList<JournalEntry> Entries => _entries;

    public int Count => _entries.Count;

    public IEnumerable<JournalEntry> FindAll(string tweakId) =>
        _entries.Where(e => string.Equals(e.TweakId, tweakId, StringComparison.Ordinal));

    public JournalEntry? Find(string tweakId, string target) =>
        _entries.FirstOrDefault(e =>
            string.Equals(e.TweakId, tweakId, StringComparison.Ordinal) &&
            string.Equals(e.Target, target, StringComparison.OrdinalIgnoreCase));

    public JournalEntry? FindFirst(string tweakId) =>
        _entries.FirstOrDefault(e => string.Equals(e.TweakId, tweakId, StringComparison.Ordinal));

    /// <summary>이미 기록된 항목이면 원래 값을 덮어쓰지 않는다.</summary>
    public void Record(JournalEntry entry)
    {
        if (_entries.Any(e => string.Equals(e.Key, entry.Key, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        _entries.Add(entry);
    }

    public void Remove(JournalEntry entry) => _entries.Remove(entry);

    public void Clear() => _entries.Clear();

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(_entries, JsonOptions);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error("저널 저장 실패", ex);
        }
    }

    /// <summary>다른 인스턴스가 저장한 내용을 다시 읽는다.</summary>
    public void Reload()
    {
        _entries.Clear();
        Load();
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
        catch (Exception ex)
        {
            LoadFailed = true;
            Log.Error("저널 로드 실패 (손상된 파일은 무시됨)", ex);
            TryBackupCorrupt();
        }
    }

    private void TryBackupCorrupt()
    {
        try
        {
            if (File.Exists(_path))
            {
                File.Move(_path, _path + ".corrupt", overwrite: true);
            }
        }
        catch
        {
            // 무시
        }
    }
}
