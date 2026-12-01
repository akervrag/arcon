using System.Windows;
using System.Windows.Threading;
using Arcon.Logging;
using Arcon.Services;
using Arcon.State;
using Arcon.ViewModels;

namespace Arcon;

public partial class App : Application
{
    private AppStateManager? _stateManager;
    private IAppLogger? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Arcon");

        var log = new FileLogger(Path.Combine(dataDir, "logs"));
        _log = log;
        log.Info("Запуск");

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            log.Error("Необработанное исключение", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            log.Error("Необработанное исключение задачи", args.Exception);
            args.SetObserved();
        };

        var elevation = new ElevationService(log);
        var firewall = new FirewallService(new CommandRunner(), log);
        var settings = new SettingsStore(dataDir, log);
        _stateManager = new AppStateManager(firewall, settings, elevation, log);

        var viewModel = new MainViewModel(_stateManager, new WpfFilePicker(), elevation, log);
        var window = new MainWindow(viewModel);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _log?.Info("Выход");
        _stateManager?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log?.Error("Необработанное исключение UI", e.Exception);
        MessageBox.Show("Непредвиденная ошибка: " + e.Exception.Message + "\nПодробности в журнале.",
            "Arcon", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
