namespace Optimizer.Core.Checks;

/// <summary>재부팅 후 적용 대기 상태.</summary>
public sealed record RebootPendingInfo(int Renames, bool ComponentPending, bool UpdatePending)
{
    public bool Any => Renames > 0 || ComponentPending || UpdatePending;

    /// <summary>화면에 표시할 근거 문구. 대기가 없으면 빈 문자열.</summary>
    public string Evidence
    {
        get
        {
            var parts = new List<string>();

            if (Renames > 0) parts.Add($"파일 교체 대기 {Renames}건");
            if (ComponentPending) parts.Add("구성 요소 설치 대기");
            if (UpdatePending) parts.Add("Windows Update 대기");

            return string.Join(" · ", parts);
        }
    }
}

/// <summary>
/// <c>PendingFileRenameOperations</c>를 해석해 실제로 재부팅이 필요한지 판단한다.
/// 이 값에는 Windows가 예약한 '임시 파일 삭제'가 흔히 섞여 있어 그대로 보면 오탐이 된다.
/// </summary>
public static class RebootPending
{
    public static RebootPendingInfo Analyze(
        IReadOnlyList<string>? renames,
        bool componentPending,
        bool updatePending,
        Func<string, bool>? fileExists = null)
    {
        fileExists ??= File.Exists;
        var count = 0;

        if (renames is not null)
        {
            // (원본, 대상) 쌍으로 저장된다. 대상이 비어 있으면 '삭제 예약'.
            for (var i = 0; i + 1 < renames.Count; i += 2)
            {
                var source = Normalize(renames[i]);
                if (source is null)
                {
                    continue;
                }

                var destination = renames[i + 1];

                // 이름 변경·교체는 실제 작업이다.
                if (!string.IsNullOrWhiteSpace(destination))
                {
                    count++;
                    continue;
                }

                // 삭제 예약은 임시 폴더·백업 파일이거나 이미 사라진 파일이면 무시한다.
                if (IsTemporary(source) || IsBackupArtifact(source) || !fileExists(source))
                {
                    continue;
                }

                count++;
            }
        }

        return new RebootPendingInfo(count, componentPending, updatePending);
    }

    /// <summary>`*1\??\C:\...` 같은 접두사를 떼고 실제 경로를 돌려준다.</summary>
    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var text = raw.Trim();
        var start = 0;

        // '*' 삭제, '!' 교체, 숫자는 내부 플래그
        while (start < text.Length && (text[start] is '*' or '!' || char.IsDigit(text[start])))
        {
            start++;
        }

        text = text[start..];

        if (text.StartsWith(@"\??\", StringComparison.Ordinal))
        {
            text = text[4..];
        }

        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static bool IsTemporary(string path) =>
        path.Contains(@"\Windows\Temp\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\AppData\Local\Temp\", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(@"\Temp", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\Temp\", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 설치·서비스 작업이 남긴 백업 파일(<c>*.tmp</c>, <c>*.bak</c>, <c>*.dll.0</c>).
    /// 재부팅 때 지워질 뿐 사용자에게 영향이 없다.
    /// </summary>
    private static bool IsBackupArtifact(string path)
    {
        var name = Path.GetFileName(path);
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(".old", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var dot = name.LastIndexOf('.');
        return dot > 0 && name[(dot + 1)..].All(char.IsDigit);
    }
}
