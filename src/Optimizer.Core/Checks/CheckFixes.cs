using System.Globalization;
using Microsoft.Win32;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Checks;

/// <summary>검사 카드에서 바로 실행하는 수정 동작 모음.</summary>
internal static class CheckFixes
{
    private const string TrimTarget = "fsutil:DisableDeleteNotify";
    private const string FilterKeysTarget = "spi:FilterKeys";
    private const string MaintenanceKey = MaintenanceStatus.KeyPath;
    private const string MaintenanceTarget = @"HKLM\" + MaintenanceStatus.KeyPath + @"\MaintenanceDisabled";
    private const string MaintenanceValue = MaintenanceStatus.ValueName;

    private const string AdminRequired = "관리자 권한이 필요합니다. 앱을 관리자 권한으로 다시 실행하세요.";

    /// <summary>SSD TRIM 켜기. 저널에 이전 값을 기록해 되돌릴 수 있다.</summary>
    public static CheckFix Trim() => new(
        "TRIM 켜기",
        "SSD의 삭제 공간 정리(TRIM)를 켭니다. 관리자 권한이 필요하며, 되돌릴 수 있습니다.",
        EnableTrimAsync,
        RevertTrimAsync);

    /// <summary>접근성 필터 키 끄기. 관리자 권한이 필요 없다.</summary>
    public static CheckFix FilterKeysOff() => new(
        "필터 키 끄기",
        "모든 키 입력이 늦게 인식되는 접근성 기능을 끕니다. 관리자 권한은 필요 없으며, 되돌릴 수 있습니다.",
        DisableFilterKeys,
        RestoreFilterKeys,
        requiresAdmin: false);

    /// <summary>자동 유지 관리 다시 켜기. 끄지 말아야 하는 이유를 함께 안내한다.</summary>
    public static CheckFix Maintenance() => new(
        "자동 유지 관리 켜기",
        "Windows가 유휴 시간에 스스로 정리·점검하도록 다시 켭니다. 관리자 권한이 필요하며, 되돌릴 수 있습니다.",
        EnableMaintenanceAsync,
        RevertMaintenanceAsync);

    private static async Task<CheckFixResult> EnableTrimAsync(CheckFixContext context, CancellationToken ct)
    {
        if (!AdminGuard.IsElevated)
        {
            return CheckFixResult.Fail(AdminRequired);
        }

        var current = await QueryTrimAsync(ct);
        if (current is null)
        {
            return CheckFixResult.Fail("TRIM 상태를 읽지 못해 변경하지 않았습니다.");
        }

        if (current.Value)
        {
            return CheckFixResult.Ok("이미 TRIM이 켜져 있습니다.");
        }

        var result = await Task.Run(
            () => ProcessRunner.Run("fsutil.exe", "behavior set DisableDeleteNotify 0", 15000, ct), ct);

        if (!result.IsSuccess)
        {
            return CheckFixResult.Fail($"fsutil 실행에 실패했습니다: {FirstLine(result.Output)}");
        }

        var next = await QueryTrimAsync(ct);
        if (next != true)
        {
            return CheckFixResult.Fail("명령은 실행됐지만 TRIM이 켜지지 않았습니다.");
        }

        context.Record(TrimTarget, "1", "0");
        return CheckFixResult.Ok("TRIM을 켰습니다. 이제 삭제된 공간이 자동으로 정리됩니다.");
    }

    private static async Task<CheckFixResult> RevertTrimAsync(CheckFixContext context, CancellationToken ct)
    {
        if (!AdminGuard.IsElevated)
        {
            return CheckFixResult.Fail(AdminRequired);
        }

        var entry = context.Find(TrimTarget);
        if (entry is null)
        {
            return CheckFixResult.Fail("되돌릴 기록이 없습니다.");
        }

        if (entry.OriginalValue == "1")
        {
            var result = await Task.Run(
                () => ProcessRunner.Run("fsutil.exe", "behavior set DisableDeleteNotify 1", 15000, ct), ct);

            if (!result.IsSuccess)
            {
                return CheckFixResult.Fail($"fsutil 실행에 실패했습니다: {FirstLine(result.Output)}");
            }
        }

        context.Forget(TrimTarget);
        return CheckFixResult.Ok(entry.OriginalValue == "1"
            ? "TRIM을 원래대로 껐습니다."
            : "원래 상태로 되돌렸습니다.");
    }

    private static Task<CheckFixResult> DisableFilterKeys(CheckFixContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var flags = FilterKeys.Read();
        if (flags is null)
        {
            return Task.FromResult(CheckFixResult.Fail("필터 키 상태를 읽지 못했습니다."));
        }

        if (!CheckSignals.FilterKeysEnabled((int)flags.Value))
        {
            return Task.FromResult(CheckFixResult.Ok("필터 키가 이미 꺼져 있습니다."));
        }

        var next = flags.Value & ~1u;
        if (!FilterKeys.Write(next))
        {
            return Task.FromResult(CheckFixResult.Fail("필터 키 설정을 바꾸지 못했습니다."));
        }

        context.Record(
            FilterKeysTarget,
            ((int)flags.Value).ToString(CultureInfo.InvariantCulture),
            ((int)next).ToString(CultureInfo.InvariantCulture));

        return Task.FromResult(CheckFixResult.Ok("필터 키를 껐습니다. 이제 키 입력이 바로 인식됩니다."));
    }

    private static Task<CheckFixResult> RestoreFilterKeys(CheckFixContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var entry = context.Find(FilterKeysTarget);
        if (entry is null)
        {
            return Task.FromResult(CheckFixResult.Fail("되돌릴 기록이 없습니다."));
        }

        if (!int.TryParse(entry.OriginalValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var original))
        {
            context.Forget(FilterKeysTarget);
            return Task.FromResult(CheckFixResult.Fail("기록된 값을 해석하지 못했습니다."));
        }

        if (!FilterKeys.Write((uint)original))
        {
            return Task.FromResult(CheckFixResult.Fail("필터 키 설정을 되돌리지 못했습니다."));
        }

        context.Forget(FilterKeysTarget);
        return Task.FromResult(CheckFixResult.Ok("필터 키를 원래 상태로 되돌렸습니다."));
    }

    private static Task<CheckFixResult> EnableMaintenanceAsync(CheckFixContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (!AdminGuard.IsElevated)
        {
            return Task.FromResult(CheckFixResult.Fail(AdminRequired));
        }

        try
        {
            var current = ReadMaintenanceDisabled();
            if (current is null or 0)
            {
                return Task.FromResult(CheckFixResult.Ok("자동 유지 관리가 이미 켜져 있습니다."));
            }

            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var key = baseKey.CreateSubKey(MaintenanceKey, writable: true);
            if (key is null)
            {
                return Task.FromResult(CheckFixResult.Fail("레지스트리 키를 열 수 없습니다."));
            }

            key.SetValue(MaintenanceValue, 0, RegistryValueKind.DWord);
            context.Record(
                MaintenanceTarget,
                current.Value.ToString(CultureInfo.InvariantCulture),
                "0",
                "REG_DWORD");

            return Task.FromResult(CheckFixResult.Ok("자동 유지 관리를 켰습니다. Windows가 유휴 시간에 다시 정리합니다."));
        }
        catch (Exception ex)
        {
            Log.Error("자동 유지 관리 켜기 실패", ex);
            return Task.FromResult(CheckFixResult.Fail(ex.Message));
        }
    }

    private static Task<CheckFixResult> RevertMaintenanceAsync(CheckFixContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (!AdminGuard.IsElevated)
        {
            return Task.FromResult(CheckFixResult.Fail(AdminRequired));
        }

        var entry = context.Find(MaintenanceTarget);
        if (entry is null)
        {
            return Task.FromResult(CheckFixResult.Fail("되돌릴 기록이 없습니다."));
        }

        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var key = baseKey.OpenSubKey(MaintenanceKey, writable: true);
            if (key is null)
            {
                return Task.FromResult(CheckFixResult.Fail("레지스트리 키를 열 수 없습니다."));
            }

            if (!entry.ExistedBefore)
            {
                key.DeleteValue(MaintenanceValue, throwOnMissingValue: false);
            }
            else if (int.TryParse(entry.OriginalValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var original))
            {
                key.SetValue(MaintenanceValue, original, RegistryValueKind.DWord);
            }

            context.Forget(MaintenanceTarget);
            return Task.FromResult(CheckFixResult.Ok("자동 유지 관리 설정을 원래대로 되돌렸습니다."));
        }
        catch (Exception ex)
        {
            Log.Error("자동 유지 관리 되돌리기 실패", ex);
            return Task.FromResult(CheckFixResult.Fail(ex.Message));
        }
    }

    private static async Task<bool?> QueryTrimAsync(CancellationToken ct)
    {
        var output = await Task.Run(
            () => ProcessRunner.Run("fsutil.exe", "behavior query DisableDeleteNotify", 15000, ct), ct);

        return CheckSignals.TrimEnabled(output.Output);
    }

    private static int? ReadMaintenanceDisabled()
    {
        // 읽기 규칙은 MaintenanceStatus 한 곳에 둔다 (대시보드와 같은 판정).
        return MaintenanceStatus.TryRead(out var value) ? value : null;
    }

    private static string FirstLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "출력 없음";
        }

        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
        return line.Length > 160 ? line[..160] + "…" : line;
    }
}
