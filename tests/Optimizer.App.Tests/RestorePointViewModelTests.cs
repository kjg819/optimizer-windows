using System.IO;
using Optimizer.Core.Journal;
using Optimizer.Core.RestorePoint;
using Optimizer.ViewModels;

namespace Optimizer.App.Tests;

public sealed class RestorePointViewModelTests
{
    [Fact]
    public void ActivateAsync_LoadsPoints_AndClearsBusy()
    {
        StaRunner.Run(() =>
        {
            WithJournal(journal =>
            {
                var service = new FakeRestorePointService
                {
                    ListResult = new RestorePointListResult(
                        new[] { new RestorePointInfo(1, "테스트 지점", DateTimeOffset.Now) },
                        "조회 완료",
                        NeedsElevation: false,
                        IsDisabled: false)
                };

                var viewModel = new RestorePointViewModel(service, journal);
                AsyncTestPump.Wait(viewModel.ActivateAsync());

                Assert.Single(viewModel.Points);
                Assert.False(viewModel.IsBusy);
                Assert.Equal("조회 완료", viewModel.StatusMessage);
            });
        });
    }

    [Fact]
    public void ActivateAsync_WhenListThrows_ClearsBusyAndShowsError()
    {
        StaRunner.Run(() =>
        {
            WithJournal(journal =>
            {
                var service = new FakeRestorePointService { Throw = true };
                var viewModel = new RestorePointViewModel(service, journal);

                AsyncTestPump.Wait(viewModel.ActivateAsync());

                Assert.False(viewModel.IsBusy);
                Assert.Contains("오류", viewModel.StatusMessage);
            });
        });
    }

    private static void WithJournal(Action<JournalStore> action)
    {
        var directory = Path.Combine(
            Path.GetTempPath(), "optimizer-restore-" + Guid.NewGuid().ToString("N"));

        try
        {
            action(new JournalStore(directory));
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch
            {
                // 무시
            }
        }
    }

    private sealed class FakeRestorePointService : IRestorePointService
    {
        public bool Throw { get; set; }

        public RestorePointListResult ListResult { get; set; } =
            new(Array.Empty<RestorePointInfo>(), "없음", NeedsElevation: false, IsDisabled: false);

        public Task<(bool Success, string Message)> TryCreateAsync(
            string description = "Optimizer 설정 변경",
            CancellationToken ct = default) =>
            Task.FromResult((true, "생성"));

        public Task<RestorePointListResult> ListAsync(CancellationToken ct = default) =>
            Throw
                ? Task.FromException<RestorePointListResult>(new InvalidOperationException("테스트 예외"))
                : Task.FromResult(ListResult);

        public Task<(bool Success, string Message)> DeleteAllAsync(CancellationToken ct = default) =>
            Task.FromResult((true, "삭제"));

        public Task<(bool Success, string Message)> EnableAsync(CancellationToken ct = default) =>
            Task.FromResult((true, "켜기"));
    }
}
