using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using SolixTaskbar.Core;
using SolixTaskbar.Services;
using SolixTaskbar.ViewModels;
using SolixTaskbar.Views;

namespace SolixTaskbar;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private ServiceProvider? _serviceProvider;
    private ILoggerService? _logger;
    private SettingsWindow? _settingsWindow;

    public IServiceProvider Services => _serviceProvider
        ?? throw new InvalidOperationException("Service provider has not been initialized.");

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, AppConstants.SingleInstanceMutexName, out var isNewInstance);
        if (!isNewInstance)
        {
            MessageBox.Show(
                $"{AppConstants.AppName} is already running.",
                AppConstants.AppName,
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown(0);
            return;
        }

        RegisterGlobalExceptionHandlers();

        var serviceCollection = new ServiceCollection();
        ConfigureServices(serviceCollection);
        _serviceProvider = serviceCollection.BuildServiceProvider();

        _logger = _serviceProvider.GetRequiredService<ILoggerService>();
        _logger.Info(nameof(App), $"Starting {AppConstants.AppName} v{AppConstants.AppVersion}.");

        try
        {
            var settingsService = _serviceProvider.GetRequiredService<ISettingsService>();
            await settingsService.LoadAsync().ConfigureAwait(true);

            var mainViewModel = _serviceProvider.GetRequiredService<MainTaskbarViewModel>();
            mainViewModel.AttachOpenSettingsHandler(ShowSettingsWindow);

            var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.Show();

            // Apply optional native taskbar hide only after Solix Taskbar is successfully visible.
            if (settingsService.Current.General.HideWindowsTaskbar)
            {
                var windowManager = _serviceProvider.GetRequiredService<IWindowManagerService>();
                windowManager.SetWindowsTaskbarVisible(false);

                // During Windows login boot, explorer.exe may finish creating the taskbar slightly after startup.
                // Re-apply once after a brief delay so the native taskbar stays hidden reliably after reboot.
                _ = Task.Run(async () =>
                {
                    await Task.Delay(2500).ConfigureAwait(false);
                    Dispatcher.Invoke(() =>
                    {
                        if (settingsService.Current.General.HideWindowsTaskbar)
                        {
                            windowManager.SetWindowsTaskbarVisible(false);
                        }
                    });
                });
            }

            // Ensure startup registry stays aligned if the user explicitly enabled StartWithWindows.
            var startupService = _serviceProvider.GetRequiredService<IStartupService>();
            if (settingsService.Current.General.StartWithWindows && !startupService.IsStartupEnabled())
            {
                startupService.SetStartupEnabled(true);
            }

            // Only show the Control Center window when launched manually (not via --startup on Windows login).
            var isAutoStartup = e.Args.Any(a => a.Equals("--startup", StringComparison.OrdinalIgnoreCase));
            if (!isAutoStartup)
            {
                ShowSettingsWindow();
            }
        }
        catch (Exception ex)
        {
            _logger.Fatal(nameof(App), "Fatal error during application startup.", ex);
            MessageBox.Show(
                $"Solix Taskbar failed to start:\n\n{ex.Message}",
                AppConstants.AppName,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    private void ShowSettingsWindow()
    {
        if (_serviceProvider is null)
        {
            return;
        }

        if (_settingsWindow is null)
        {
            _settingsWindow = _serviceProvider.GetRequiredService<SettingsWindow>();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }

        if (!_settingsWindow.IsVisible)
        {
            _settingsWindow.Show();
        }

        if (_settingsWindow.WindowState == WindowState.Minimized)
        {
            _settingsWindow.WindowState = WindowState.Normal;
        }

        _settingsWindow.Activate();
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        // Core
        services.AddSingleton<ILoggerService>(_ => new LightweightLogger());

        // Services
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IIconCacheService, IconCacheService>();
        services.AddSingleton<IAppLauncherService, AppLauncherService>();
        services.AddSingleton<IApplicationManagerService, ApplicationManagerService>();
        services.AddSingleton<IWindowManagerService, WindowManagerService>();
        services.AddSingleton<ISystemTrayService, SystemTrayService>();
        services.AddSingleton<BackgroundAppsService>();
        services.AddSingleton<WifiService>();
        services.AddSingleton<UpdateService>();
        services.AddSingleton<IPerformanceService, PerformanceService>();
        services.AddSingleton<IStartupService, StartupService>();
        services.AddSingleton<IComponentCheckerService, ComponentCheckerService>();

        // ViewModels
        services.AddSingleton<MainTaskbarViewModel>();
        services.AddTransient<SettingsViewModel>();

        // Views
        services.AddSingleton<MainWindow>();
        services.AddTransient<SettingsWindow>();
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnCurrentDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.Error(nameof(App), "Unhandled UI exception.", e.Exception);
        MessageBox.Show(
            $"An unexpected error occurred. Windows Explorer has not been modified.\n\n{e.Exception.Message}",
            AppConstants.AppName,
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        e.Handled = true;
    }

    private void OnCurrentDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        _logger?.Fatal(nameof(App), "Unhandled AppDomain exception.", ex);
        try
        {
            _serviceProvider?.GetService<IWindowManagerService>()?.RestoreWindowsTaskbar();
        }
        catch
        {
            // Best-effort safety restore.
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger?.Error(nameof(App), "Unobserved background task exception.", e.Exception);
        e.SetObserved();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logger?.Info(nameof(App), "Shutting down Solix Taskbar cleanly.");
        try
        {
            // Always restore the original Windows taskbar when Solix Taskbar exits.
            _serviceProvider?.GetService<IWindowManagerService>()?.RestoreWindowsTaskbar();
        }
        catch
        {
            // Best-effort safety restore.
        }
        _serviceProvider?.Dispose();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
