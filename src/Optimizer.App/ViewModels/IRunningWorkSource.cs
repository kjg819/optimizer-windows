namespace Optimizer.ViewModels;

/// <summary>화면에서 진행 중인 작업이 있는지 확인하기 위한 최소 인터페이스.</summary>
public interface IRunningWorkSource
{
    bool IsBusy { get; }
}
