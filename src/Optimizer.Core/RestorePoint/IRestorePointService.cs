namespace Optimizer.Core.RestorePoint;

/// <summary>복원 지점 기능을 테스트에서 대체할 수 있는 인터페이스.</summary>
public interface IRestorePointService
{
    Task<(bool Success, string Message)> TryCreateAsync(
        string description = "Optimizer 설정 변경",
        CancellationToken ct = default);

    Task<RestorePointListResult> ListAsync(CancellationToken ct = default);

    Task<(bool Success, string Message)> DeleteAllAsync(CancellationToken ct = default);

    Task<(bool Success, string Message)> EnableAsync(CancellationToken ct = default);
}

/// <summary>정적 <see cref="RestorePointService"/>를 인터페이스로 감싼 기본 구현.</summary>
public sealed class RestorePointServiceAdapter : IRestorePointService
{
    public Task<(bool Success, string Message)> TryCreateAsync(
        string description = "Optimizer 설정 변경",
        CancellationToken ct = default) =>
        RestorePointService.TryCreateAsync(description, ct);

    public Task<RestorePointListResult> ListAsync(CancellationToken ct = default) =>
        RestorePointService.ListAsync(ct);

    public Task<(bool Success, string Message)> DeleteAllAsync(CancellationToken ct = default) =>
        RestorePointService.DeleteAllAsync(ct);

    public Task<(bool Success, string Message)> EnableAsync(CancellationToken ct = default) =>
        RestorePointService.EnableAsync(ct);
}
