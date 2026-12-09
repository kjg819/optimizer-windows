using System.Windows.Input;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Infrastructure;

/// <summary>비동기 실행 커맨드 (중복 실행 방지).</summary>
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Func<bool>? _canExecute;
    private bool _running;

    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => !_running && (_canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (_running)
        {
            return;
        }

        _running = true;
        CommandManager.InvalidateRequerySuggested();

        try
        {
            await _execute();
        }
        catch (Exception ex)
        {
            Log.Error("비동기 커맨드 실행 실패", ex);
        }
        finally
        {
            _running = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}

/// <summary>매개변수를 받는 비동기 실행 커맨드.</summary>
public sealed class AsyncRelayCommand<T> : ICommand where T : class
{
    private readonly Func<T, Task> _execute;
    private readonly Func<T, bool>? _canExecute;
    private readonly HashSet<T> _running = new();

    public AsyncRelayCommand(Func<T, Task> execute, Func<T, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) =>
        parameter is T item && !_running.Contains(item) && (_canExecute?.Invoke(item) ?? true);

    public async void Execute(object? parameter)
    {
        if (parameter is not T item || !_running.Add(item))
        {
            return;
        }

        CommandManager.InvalidateRequerySuggested();

        try
        {
            await _execute(item);
        }
        catch (Exception ex)
        {
            Log.Error("비동기 커맨드 실행 실패", ex);
        }
        finally
        {
            _running.Remove(item);
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
