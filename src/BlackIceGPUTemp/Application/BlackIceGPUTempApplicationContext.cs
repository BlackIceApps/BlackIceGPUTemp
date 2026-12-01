using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;
using BlackIceGPUTemp.Logging;
using BlackIceGPUTemp.Monitoring;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.History;
using BlackIceGPUTemp.Monitoring.Runtime;
using BlackIceGPUTemp.Settings;
using BlackIceGPUTemp.Tray;
using BlackIceGPUTemp.UI;

namespace BlackIceGPUTemp.Application
{
    internal sealed class BlackIceGPUTempApplicationContext : ApplicationContext
    {
        private const int TimerIntervalMs = 1000;

        private readonly NotifyIcon _notifyIcon;
        private readonly Timer _timer;
        private Icon? _currentIcon;
        private readonly CancellationTokenSource _cancellationTokenSource = new();
        private readonly MonitoringShutdownState _shutdownState;
        private readonly Control _uiDispatcher = new();
        private readonly MonitoringReadExecutor _readExecutor;
        private readonly MonitoringReadTrigger _readTrigger;
        private MonitoringSession? _session;
        private MonitoringReadCycle? _readCycle;
        private readonly MonitoringLifecycleOwner _lifecycleOwner = new();
        private readonly MonitoringDisplayUpdater _displayUpdater;
        private readonly TrayMenu _trayMenu;
        private readonly GpuInitializationCoordinator _initializationCoordinator;
        private readonly AppSettingsStore _iconTextColorStore;
        private readonly TemperatureHistoryForm _temperatureHistoryForm;
        private readonly TemperatureHistoryBuffer _historyBuffer;
        private readonly WindowsStartupManager _startupManager;
        private bool _initializationFailed = false;
        private Color _iconTextColor = Color.White;
        private string _lastRenderedText = "--";

        private sealed class MonitoringSession
        {
            public HardwareMonitorService MonitorService { get; }
            public string ProviderId { get; }
            public string DeviceId { get; }
            public string DeviceName { get; }

            public MonitoringSession(HardwareMonitorService monitorService, string providerId, string deviceId, string deviceName)
            {
                MonitorService = monitorService;
                ProviderId = providerId;
                DeviceId = deviceId;
                DeviceName = deviceName;
            }
        }

        public BlackIceGPUTempApplicationContext(IGpuMonitoringSessionFactory monitoringSessionFactory)
        {
            _initializationCoordinator = new GpuInitializationCoordinator(monitoringSessionFactory ?? throw new ArgumentNullException(nameof(monitoringSessionFactory)));
            _iconTextColorStore = new AppSettingsStore();
            _iconTextColor = _iconTextColorStore.LoadIconTextColor();

            _notifyIcon = new NotifyIcon
            {
                Icon = TrayIconRenderer.CreateTemperatureIcon("--", _iconTextColor),
                Visible = true,
                Text = "BlackIceGPUTemp: Starting..."
            };
            _currentIcon = _notifyIcon.Icon;

            _notifyIcon.MouseClick += OnNotifyIconMouseClick;
            _notifyIcon.MouseDoubleClick += OnNotifyIconMouseDoubleClick;

            _timer = new Timer { Interval = TimerIntervalMs };
            _timer.Tick += OnTimerTick;

            _ = _uiDispatcher.Handle;

            _shutdownState = new MonitoringShutdownState(_cancellationTokenSource);
            _readExecutor = new MonitoringReadExecutor(action => Task.Run(action));
            _readTrigger = new MonitoringReadTrigger(_readExecutor);
            _displayUpdater = new MonitoringDisplayUpdater(
                InvokeOnUiThread,
                UpdateTooltip,
                UpdateIcon,
                ex => Logger.LogError("Monitoring display update failed", ex));

            _historyBuffer = new TemperatureHistoryBuffer(new StopwatchClock());
            _startupManager = new WindowsStartupManager();
            _temperatureHistoryForm = new TemperatureHistoryForm(_historyBuffer);
            _temperatureHistoryForm.Theme = _iconTextColorStore.LoadTemperatureHistoryTheme();
            _temperatureHistoryForm.ThemeChanged += OnTemperatureHistoryThemeChanged;
            _temperatureHistoryForm.ExitRequested += (_, _) => ExitThread();
            _temperatureHistoryForm.StartupToggleRequested += OnStartupToggleRequested;
            _temperatureHistoryForm.StartMinimizedToggleRequested += OnStartMinimizedToggleRequested;

            try
            {
                bool startupEnabled = _startupManager.IsEnabled();
                _temperatureHistoryForm.SetStartupChecked(startupEnabled);
                _temperatureHistoryForm.SetStartupEnabled(true);
            }
            catch (Exception ex)
            {
                Logger.LogError("Failed to read startup state", ex);
                _temperatureHistoryForm.SetStartupEnabled(false);
                InvokeOnUiThreadSync(() =>
                {
                    if (!_shutdownState.IsDisposing)
                    {
                        MessageBox.Show(
                            "Failed to read autostart state from registry. The option has been disabled.",
                            "Black Ice GPU Temp",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                });
            }

            bool startMinimized;
            try
            {
                startMinimized = _iconTextColorStore.LoadStartMinimized();
            }
            catch (Exception ex)
            {
                Logger.LogWarn($"Failed to load StartMinimized setting, defaulting to false: {ex.Message}");
                startMinimized = false;
            }
            _temperatureHistoryForm.SetStartMinimizedChecked(startMinimized);

            if (!startMinimized)
            {
                _temperatureHistoryForm.Show();
            }

            var initToken = _cancellationTokenSource.Token;
            _trayMenu = new TrayMenu(_uiDispatcher.Handle);
            _ = _initializationCoordinator.TryInitializeAsync(
                initToken,
                onAttemptStart: () => InvokeOnUiThreadSync(() => UpdateTooltip("BlackIceGPUTemp: Initializing...")),
                onResult: HandleInitResult);
        }

        private void OnNotifyIconMouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
            {
                return;
            }

            var cursorPos = Cursor.Position;

            TrayMenuResult result = _trayMenu.ShowContextMenu(cursorPos, _initializationFailed && !_shutdownState.IsDisposing);
            if (result == TrayMenuResult.Exit)
            {
                ExitThread();
            }
            else if (result == TrayMenuResult.Retry)
            {
                RetryInitialization();
            }
            else if (result == TrayMenuResult.TextColor)
            {
                HandleTextColorSelection();
            }
            else if (result == TrayMenuResult.ShowHide)
            {
                ToggleTemperatureHistoryForm();
            }
        }

        private void OnNotifyIconMouseDoubleClick(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            if (!_temperatureHistoryForm.Visible)
            {
                _temperatureHistoryForm.Show();
            }

            _temperatureHistoryForm.Activate();
            _temperatureHistoryForm.BringToFront();
        }

        private void ToggleTemperatureHistoryForm()
        {
            if (_temperatureHistoryForm.Visible)
            {
                _temperatureHistoryForm.Hide();
            }
            else
            {
                _temperatureHistoryForm.Show();
                _temperatureHistoryForm.Activate();
                _temperatureHistoryForm.BringToFront();
            }
        }

        private void HandleTextColorSelection()
        {
            using (var dialog = new ColorDialog())
            {
                dialog.Color = _iconTextColor;
                dialog.FullOpen = true;
                dialog.AnyColor = true;

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    _iconTextColor = dialog.Color;
                    UpdateIcon(_lastRenderedText);
                    _iconTextColorStore.SaveIconTextColor(_iconTextColor);
                }
            }
        }

        private void OnTemperatureHistoryThemeChanged(object? sender, EventArgs e)
        {
            _iconTextColorStore.SaveTemperatureHistoryTheme(_temperatureHistoryForm.Theme);
        }

        private void OnStartupToggleRequested(bool enabled)
        {
            try
            {
                if (enabled)
                {
                    _startupManager.Enable();
                }
                else
                {
                    _startupManager.Disable();
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Failed to {(enabled ? "enable" : "disable")} startup", ex);
                InvokeOnUiThreadSync(() =>
                {
                    if (!_shutdownState.IsDisposing)
                    {
                        _temperatureHistoryForm.SetStartupChecked(!enabled);
                        MessageBox.Show(
                            $"Failed to {(enabled ? "enable" : "disable")} autostart: {ex.Message}",
                            "Black Ice GPU Temp",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                    }
                });
            }
        }

        private void OnStartMinimizedToggleRequested(bool enabled)
        {
            try
            {
                _iconTextColorStore.SaveStartMinimized(enabled);
            }
            catch (Exception ex)
            {
                Logger.LogError($"Failed to save StartMinimized setting", ex);
                InvokeOnUiThreadSync(() =>
                {
                    if (!_shutdownState.IsDisposing)
                    {
                        _temperatureHistoryForm.SetStartMinimizedChecked(!enabled);
                        MessageBox.Show(
                            $"Failed to save Start minimized setting: {ex.Message}",
                            "Black Ice GPU Temp",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                    }
                });
            }
        }

        private void RetryInitialization()
        {
            if (!_shutdownState.TryGetCancellationToken(out var token))
            {
                return;
            }

            _ = _initializationCoordinator.TryInitializeAsync(
                token,
                onAttemptStart: () => InvokeOnUiThreadSync(() => UpdateTooltip("BlackIceGPUTemp: Initializing...")),
                onResult: HandleInitResult);
        }

        private Task HandleInitResult(GpuMonitoringInitializationResult initResult, CancellationToken token)
        {
            if (token.IsCancellationRequested)
            {
                SafeDisconnect(initResult.ProviderLifecycle, "Error disconnecting provider after cancellation");
                return Task.CompletedTask;
            }

            if (!initResult.IsSuccess)
            {
                HandleInitFailure(initResult.Message ?? "Initialization failed", token);
            }
            else
            {
                HandleInitSuccess(initResult, token);
            }

            return Task.CompletedTask;
        }

        private void HandleInitFailure(string message, CancellationToken token)
        {
            Logger.LogWarn($"GPU monitoring initialization failed: {message}");
            InvokeOnUiThreadSync(() =>
            {
                if (token.IsCancellationRequested || _shutdownState.IsDisposing)
                {
                    return;
                }
                _initializationFailed = true;
                UpdateTooltip($"BlackIceGPUTemp: {message}");
            });
        }

        private void HandleInitSuccess(GpuMonitoringInitializationResult result, CancellationToken token)
        {
            var monitorService = result.HardwareMonitorService;
            var providerId = result.ProviderId;
            var deviceId = result.DeviceId;
            var deviceName = result.DeviceName;
            var providerLifecycle = result.ProviderLifecycle;

            if (monitorService == null ||
                providerId == null || string.IsNullOrWhiteSpace(providerId) ||
                deviceId == null || string.IsNullOrWhiteSpace(deviceId) ||
                deviceName == null || string.IsNullOrWhiteSpace(deviceName))
            {
                SafeDisconnect(providerLifecycle, "Error disconnecting provider after invalid initialization data");

                if (token.IsCancellationRequested || _shutdownState.IsDisposing)
                {
                    return;
                }

                HandleInitFailure("Initialization error", token);
                return;
            }

            if (token.IsCancellationRequested || _shutdownState.IsDisposing)
            {
                SafeDisconnect(providerLifecycle, "Error disconnecting provider after cancellation");
                return;
            }

            var session = new MonitoringSession(
                monitorService,
                providerId,
                deviceId,
                deviceName);

            bool registered = _lifecycleOwner.TryRegister(providerLifecycle);
            if (!registered)
            {
                SafeDisconnect(providerLifecycle, "Error disconnecting provider during disposal race");
                return;
            }

            var readCycle = new MonitoringReadCycle(
                monitorService,
                _displayUpdater.Update,
                ex => Logger.LogError("Error reading temperature", ex),
                providerId,
                deviceId,
                deviceName,
                _historyBuffer);

            InvokeOnUiThreadSync(() =>
            {
                if (token.IsCancellationRequested || _shutdownState.IsDisposing)
                {
                    return;
                }
                _session = session;
                _readCycle = readCycle;
                _initializationFailed = false;
                _timer.Start();
                UpdateTooltip("BlackIceGPUTemp: Reading temperature...");
            });
        }

        private void InvokeOnUiThread(Action action)
        {
            if (_shutdownState.IsDisposing)
            {
                return;
            }

            try
            {
                _uiDispatcher.BeginInvoke(() =>
                {
                    if (_shutdownState.IsDisposing)
                    {
                        return;
                    }
                    action();
                });
            }
            catch (ObjectDisposedException)
            {
                // Intentionally swallow: expected when UI dispatcher is disposed during shutdown
            }
            catch (InvalidOperationException)
            {
                // Intentionally swallow: expected when UI dispatcher is unavailable during shutdown
            }
        }

        private void InvokeOnUiThreadSync(Action action)
        {
            if (_shutdownState.IsDisposing)
            {
                return;
            }

            try
            {
                if (_uiDispatcher.InvokeRequired)
                {
                    _uiDispatcher.Invoke(action);
                }
                else
                {
                    action();
                }
            }
            catch (ObjectDisposedException)
            {
                // Intentionally swallow: expected when UI dispatcher is disposed during shutdown
            }
            catch (InvalidOperationException)
            {
                // Intentionally swallow: expected when UI dispatcher is unavailable during shutdown
            }
        }

        private void OnTimerTick(object? sender, EventArgs e)
        {
            var session = _session;
            var readCycle = _readCycle;

            if (!_shutdownState.TryGetCancellationToken(out var token))
            {
                return;
            }

            if (_temperatureHistoryForm.Visible)
            {
                _temperatureHistoryForm.Invalidate();
            }

            bool isDisposing = _shutdownState.IsDisposing;

            _readTrigger.TryStart(
                hasSession: session != null,
                providerId: session?.ProviderId,
                deviceId: session?.DeviceId,
                isDisposing: isDisposing,
                operation: ct =>
                {
                    if (readCycle == null)
                    {
                        return;
                    }

                    readCycle.Execute(ct, () => _shutdownState.IsDisposing);
                },
                cancellationToken: token);
        }

        private void UpdateIcon(string text)
        {
            if (_notifyIcon == null)
            {
                return;
            }

            var newIcon = TrayIconRenderer.CreateTemperatureIcon(text, _iconTextColor);
            if (newIcon == null)
            {
                return;
            }

            var oldIcon = _currentIcon;
            _notifyIcon.Icon = newIcon;
            _currentIcon = newIcon;

            if (oldIcon != null)
            {
                oldIcon.Dispose();
            }

            _lastRenderedText = text;
        }

        private void UpdateTooltip(string text)
        {
            if (_notifyIcon != null)
            {
                if (text.Length > 63)
                {
                    text = text.Substring(0, 60) + "...";
                }
                _notifyIcon.Text = text;
            }
        }

        private void SafeDisconnect(IGpuProviderLifecycle? providerLifecycle, string logMessage)
        {
            if (providerLifecycle == null)
            {
                return;
            }

            try
            {
                providerLifecycle.Disconnect();
            }
            catch (Exception ex)
            {
                Logger.LogError(logMessage, ex);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (!_shutdownState.TryBeginDispose())
                {
                    base.Dispose(disposing);
                    return;
                }

                var cleanup = new MonitoringShutdownCleanup(
                    stopTimer: () => _timer?.Stop(),
                    stopAndTakeLifecycle: () => _lifecycleOwner.StopAndTake(),
                    stopExecutor: () => _readExecutor.Stop(),
                    cancelTokenSource: () => _cancellationTokenSource.Cancel(),
                    waitForIdle: () => _readExecutor.WaitForIdle(),
                    disposeTokenSource: () => _cancellationTokenSource.Dispose(),
                    disposeTimer: () => _timer?.Dispose(),
                    hideNotifyIcon: () =>
                    {
                        if (_notifyIcon != null)
                        {
                            _notifyIcon.Visible = false;
                        }
                    },
                    disposeNotifyIcon: () =>
                    {
                        if (_notifyIcon != null)
                        {
                            _notifyIcon.Dispose();
                        }
                    },
                    disposeCurrentIcon: () => _currentIcon?.Dispose(),
                    disposeTemperatureHistoryForm: () =>
                    {
                        if (_temperatureHistoryForm != null)
                        {
                            _temperatureHistoryForm.ThemeChanged -= OnTemperatureHistoryThemeChanged;
                            _temperatureHistoryForm.AllowClose();
                            _temperatureHistoryForm.Dispose();
                        }
                    },
                    disposeUiDispatcher: () => _uiDispatcher.Dispose());

                cleanup.Execute();
            }
            base.Dispose(disposing);
        }
    }
}