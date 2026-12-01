using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using Arcon.Logging;

namespace Arcon.Services;

public sealed class ElevationService : IElevationService
{
    private const int ErrorCancelledByUser = 1223;
    private readonly IAppLogger _log;

    public ElevationService(IAppLogger log) => _log = log;

    public bool IsElevated
    {
        get
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception ex)
            {
                _log.Error("Не удалось определить уровень прав", ex);
                return false;
            }
        }
    }

    public bool TryRestartElevated(out string? error)
    {
        error = null;
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe))
            {
                error = "Не удалось определить путь к приложению.";
                return false;
            }

            using var p = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" });
            _log.Info("Перезапуск с правами администратора");
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelledByUser)
        {
            error = "Запрос прав администратора отменён.";
            return false;
        }
        catch (Exception ex)
        {
            _log.Error("Ошибка перезапуска от администратора", ex);
            error = "Не удалось перезапустить: " + ex.Message;
            return false;
        }
    }
}
