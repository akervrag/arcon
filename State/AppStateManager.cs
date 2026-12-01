using System.Diagnostics;
using Arcon.Logging;
using Arcon.Models;
using Arcon.Services;

namespace Arcon.State;

// Состояние приложения и все операции над правилами. От WPF не зависит.
public sealed class AppStateManager : IDisposable
{
    private const string AdminRequiredMessage =
        "Нужны права администратора. Перезапустите приложение от имени администратора.";

    private readonly IFirewallService _firewall;
    private readonly SettingsStore _settingsStore;
    private readonly IElevationService _elevation;
    private readonly IAppLogger _log;

    // одна операция за раз, остальные нажатия отклоняются
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private AppSettings _settings = new();

    public string? ExecutablePath { get; private set; }
    public NetworkState State { get; private set; } = NetworkState.Unknown;
    public bool IsBusy { get; private set; }
    public bool IsPulsing { get; private set; }
    public bool IsElevated => _elevation.IsElevated;

    // вызывается из UI-потока
    public event Action? Changed;

    public AppStateManager(IFirewallService firewall, SettingsStore settingsStore,
                           IElevationService elevation, IAppLogger log)
    {
        _firewall = firewall;
        _settingsStore = settingsStore;
        _elevation = elevation;
        _log = log;
    }

    public Task<OperationResult> InitializeAsync() => RunExclusiveAsync(async () =>
    {
        _settings = _settingsStore.Load();
        if (string.IsNullOrWhiteSpace(_settings.LastExecutablePath))
            return OperationResult.Ok("Выберите .exe приложения.");

        ExecutablePath = _settings.LastExecutablePath;
        await RefreshCoreAsync();

        var note = File.Exists(ExecutablePath) ? "" : " (по сохранённому пути файла нет)";
        return OperationResult.Ok($"Загружен последний файл{note}. {DescribeState()}");
    });

    public Task<OperationResult> SelectExecutableAsync(string? path) => RunExclusiveAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(path))
            return OperationResult.Fail("Путь не указан.");

        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return OperationResult.Fail("Некорректный путь.");
        }

        if (!string.Equals(Path.GetExtension(full), ".exe", StringComparison.OrdinalIgnoreCase))
            return OperationResult.Fail("Это не .exe файл.");
        if (!File.Exists(full))
            return OperationResult.Fail("Файл не найден.");

        ExecutablePath = full;
        _settings.LastExecutablePath = full;
        _settingsStore.Save(_settings);
        _log.Info($"Выбран файл: {full}");

        await RefreshCoreAsync();
        return OperationResult.Ok($"Файл выбран. {DescribeState()}");
    });

    public Task<OperationResult> BlockAsync() => RunExclusiveAsync(async () =>
    {
        if (ExecutablePath is null)
            return OperationResult.Fail("Сначала выберите .exe.");
        if (!_elevation.IsElevated)
            return OperationResult.Fail(AdminRequiredMessage);
        if (!File.Exists(ExecutablePath))
            return OperationResult.Fail("Файл приложения не найден. Выберите его заново.");

        await RefreshCoreAsync();
        if (State == NetworkState.Blocked)
            return OperationResult.Ok("Доступ уже ограничен.");

        _log.Info($"Блокировка: {ExecutablePath}");
        await _firewall.BlockAsync(ExecutablePath, _cts.Token);
        await RefreshCoreAsync();

        return State == NetworkState.Blocked
            ? OperationResult.Ok($"Доступ для {Path.GetFileName(ExecutablePath)} ограничен.")
            : OperationResult.Fail("Правила созданы, но блокировка не подтвердилась. " + DescribeState());
    });

    public Task<OperationResult> UnblockAsync() => RunExclusiveAsync(async () =>
    {
        if (ExecutablePath is null)
            return OperationResult.Fail("Сначала выберите .exe.");
        if (!_elevation.IsElevated)
            return OperationResult.Fail(AdminRequiredMessage);

        await RefreshCoreAsync();
        if (State == NetworkState.Allowed)
            return OperationResult.Ok("Ограничений нет.");

        _log.Info($"Восстановление: {ExecutablePath}");
        await _firewall.UnblockAsync(ExecutablePath, _cts.Token);
        await RefreshCoreAsync();

        return State == NetworkState.Allowed
            ? OperationResult.Ok($"Доступ для {Path.GetFileName(ExecutablePath)} восстановлен.")
            : OperationResult.Fail("Не все правила удалось убрать. " + DescribeState());
    });

    // Блокировка, пауза, восстановление. Восстановление в finally, поэтому
    // правила не останутся даже при ошибке или отмене.
    public Task<OperationResult> PulseAsync(TimeSpan duration) => RunExclusiveAsync(async () =>
    {
        if (ExecutablePath is null)
            return OperationResult.Fail("Сначала выберите .exe.");
        if (!_elevation.IsElevated)
            return OperationResult.Fail(AdminRequiredMessage);
        if (!File.Exists(ExecutablePath))
            return OperationResult.Fail("Файл приложения не найден. Выберите его заново.");
        if (State is NetworkState.Blocked or NetworkState.PartiallyBlocked)
            return OperationResult.Fail("Доступ уже ограничен. Сначала нажмите «Восстановить».");

        var path = ExecutablePath;
        _log.Info($"Разрыв на {duration.TotalSeconds:0.#} с: {path}");

        bool restored;
        IsPulsing = true;
        Changed?.Invoke();
        var sw = Stopwatch.StartNew();
        try
        {
            await _firewall.BlockFastAsync(path, _cts.Token);
            State = NetworkState.Blocked;
            Changed?.Invoke();

            // пауза считается от начала блокировки
            var remaining = duration - sw.Elapsed;
            if (remaining > TimeSpan.Zero)
                await Task.Delay(remaining, _cts.Token);
        }
        finally
        {
            restored = await TryRestoreAsync(path);
            State = restored ? NetworkState.Allowed : NetworkState.PartiallyBlocked;
            IsPulsing = false;
            Changed?.Invoke();
        }

        return restored
            ? OperationResult.Ok($"Разрыв на {duration.TotalSeconds:0.#} с выполнен, доступ восстановлен.")
            : OperationResult.Fail("Доступ не восстановился автоматически. Нажмите «Восстановить».");
    });

    private async Task<bool> TryRestoreAsync(string path)
    {
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                await _firewall.UnblockFastAsync(path, CancellationToken.None);
                return true;
            }
            catch (Exception ex)
            {
                _log.Error($"Восстановление, попытка {attempt}", ex);
            }
        }
        return false;
    }

    private async Task<OperationResult> RunExclusiveAsync(Func<Task<OperationResult>> operation)
    {
        if (!await _gate.WaitAsync(0))
            return OperationResult.Fail("Операция ещё выполняется.");

        try
        {
            IsBusy = true;
            Changed?.Invoke();
            return await operation();
        }
        catch (OperationCanceledException)
        {
            return OperationResult.Fail("Операция отменена.");
        }
        catch (FirewallException ex)
        {
            _log.Error("Ошибка брандмауэра", ex);
            return OperationResult.Fail(ex.Message);
        }
        catch (Exception ex)
        {
            _log.Error("Непредвиденная ошибка", ex);
            return OperationResult.Fail("Непредвиденная ошибка: " + ex.Message);
        }
        finally
        {
            IsBusy = false;
            Changed?.Invoke();
            try { _gate.Release(); } catch (ObjectDisposedException) { }
        }
    }

    private async Task RefreshCoreAsync()
    {
        State = NetworkState.Unknown;
        if (ExecutablePath is not null)
            State = await _firewall.GetStateAsync(ExecutablePath, _cts.Token);
        Changed?.Invoke();
    }

    private string DescribeState() => State switch
    {
        NetworkState.Allowed => "Доступ не ограничен.",
        NetworkState.Blocked => "Доступ ограничен.",
        NetworkState.PartiallyBlocked => "Блокировка неполная: нажмите «Ограничить» или «Восстановить».",
        _ => "Состояние неизвестно."
    };

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
        _cts.Dispose();
        _gate.Dispose();
    }
}
