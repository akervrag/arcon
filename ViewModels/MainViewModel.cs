using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Arcon.Logging;
using Arcon.Models;
using Arcon.Services;
using Arcon.State;

namespace Arcon.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    // Длительность разрыва. Анимация кольца в MainWindow.xaml рассчитана на те же 3 секунды.
    private const int PulseSeconds = 3;
    private static readonly TimeSpan PulseDuration = TimeSpan.FromSeconds(PulseSeconds);

    private readonly AppStateManager _state;
    private readonly IFilePicker _picker;
    private readonly IElevationService _elevation;
    private readonly IAppLogger _log;

    private string _message = string.Empty;
    private bool _messageIsError;
    private bool _isCollapsed;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? RequestClose;

    public MainViewModel(AppStateManager state, IFilePicker picker, IElevationService elevation, IAppLogger log)
    {
        _state = state;
        _picker = picker;
        _elevation = elevation;
        _log = log;

        _state.Changed += () =>
        {
            OnPropertyChanged(string.Empty);
            CommandManager.InvalidateRequerySuggested();
        };

        BrowseCommand = new AsyncRelayCommand(BrowseAsync, () => !IsBusy, OnCommandError);
        BlockCommand = new AsyncRelayCommand(async () => SetResult(await _state.BlockAsync()), () => !IsBusy, OnCommandError);
        UnblockCommand = new AsyncRelayCommand(async () => SetResult(await _state.UnblockAsync()), () => !IsBusy, OnCommandError);
        PulseCommand = new AsyncRelayCommand(async () => SetResult(await _state.PulseAsync(PulseDuration)), () => !IsBusy, OnCommandError);
        RestartAsAdminCommand = new AsyncRelayCommand(RestartAsAdminAsync, () => !IsBusy, OnCommandError);
        OpenLogCommand = new AsyncRelayCommand(OpenLogAsync, null, OnCommandError);
        ToggleCollapseCommand = new AsyncRelayCommand(() => { IsCollapsed = !IsCollapsed; return Task.CompletedTask; });
    }

    public ICommand BrowseCommand { get; }
    public ICommand BlockCommand { get; }
    public ICommand UnblockCommand { get; }
    public ICommand PulseCommand { get; }
    public ICommand RestartAsAdminCommand { get; }
    public ICommand OpenLogCommand { get; }
    public ICommand ToggleCollapseCommand { get; }

    public bool IsBusy => _state.IsBusy;
    public bool IsPulsing => _state.IsPulsing;
    public bool ShowAdminBanner => !_state.IsElevated;
    public NetworkState StateKind => _state.State;
    public string PathDisplay => _state.ExecutablePath ?? "Файл не выбран";

    public string PulseLabel => $"Разрыв на {PulseSeconds} с";
    public string OrbToolTip => $"Клик: разрыв на {PulseSeconds} с\nПеретаскивание: переместить\nПравая кнопка: меню";

    public bool IsCollapsed
    {
        get => _isCollapsed;
        private set
        {
            if (_isCollapsed == value) return;
            _isCollapsed = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsExpanded));
        }
    }

    public bool IsExpanded => !_isCollapsed;

    public string StateText => _state.State switch
    {
        NetworkState.Allowed => "Доступ разрешён",
        NetworkState.Blocked => "Доступ ограничен",
        NetworkState.PartiallyBlocked => "Ограничен частично",
        _ => _state.ExecutablePath is null ? "Приложение не выбрано" : "Состояние неизвестно"
    };

    public string Message
    {
        get => _message;
        private set { _message = value; OnPropertyChanged(); }
    }

    public bool MessageIsError
    {
        get => _messageIsError;
        private set { _messageIsError = value; OnPropertyChanged(); }
    }

    public async Task InitializeAsync() => SetResult(await _state.InitializeAsync());

    private async Task BrowseAsync()
    {
        var picked = _picker.PickExecutable(_state.ExecutablePath);
        if (picked is null) return;
        SetResult(await _state.SelectExecutableAsync(picked));
    }

    private Task RestartAsAdminAsync()
    {
        if (_elevation.TryRestartElevated(out var error))
            RequestClose?.Invoke();
        else
            SetResult(OperationResult.Fail(error ?? "Не удалось получить права администратора."));
        return Task.CompletedTask;
    }

    private Task OpenLogAsync()
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = _log.LogDirectory, UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            _log.Error("Не удалось открыть папку журнала", ex);
            SetResult(OperationResult.Fail("Не удалось открыть папку журнала: " + ex.Message));
        }
        return Task.CompletedTask;
    }

    private void OnCommandError(Exception ex)
    {
        _log.Error("Ошибка команды", ex);
        SetResult(OperationResult.Fail("Ошибка: " + ex.Message));
    }

    private void SetResult(OperationResult result)
    {
        Message = result.Message;
        MessageIsError = !result.Success;

        // в свёрнутом виде сообщение не видно, поэтому при ошибке разворачиваем окно
        if (!result.Success && IsCollapsed) IsCollapsed = false;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
