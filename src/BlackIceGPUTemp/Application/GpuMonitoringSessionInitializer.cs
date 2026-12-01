using System;
using System.Threading;
using BlackIceGPUTemp.Monitoring;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.History;
using BlackIceGPUTemp.Monitoring.Runtime;
using BlackIceGPUTemp.Tray;

namespace BlackIceGPUTemp.Application
{
    internal sealed class GpuMonitoringSession
    {
        public HardwareMonitorService MonitorService { get; }
        public string ProviderId { get; }
        public string DeviceId { get; }
        public string DeviceName { get; }
        public MonitoringReadCycle ReadCycle { get; }

        public GpuMonitoringSession(
            HardwareMonitorService monitorService,
            string providerId,
            string deviceId,
            string deviceName,
            MonitoringReadCycle readCycle)
        {
            MonitorService = monitorService;
            ProviderId = providerId;
            DeviceId = deviceId;
            DeviceName = deviceName;
            ReadCycle = readCycle;
        }
    }

    internal sealed class GpuMonitoringSessionInitializer
    {
        private readonly MonitoringLifecycleOwner _lifecycleOwner;
        private readonly TemperatureHistoryBuffer _historyBuffer;
        private readonly Action<string, bool, TemperatureReading?, string?> _updateDisplay;
        private readonly Action<Exception> _reportReadError;
        private readonly Action<IGpuProviderLifecycle?, string> _safeDisconnect;

        public GpuMonitoringSessionInitializer(
            MonitoringLifecycleOwner lifecycleOwner,
            TemperatureHistoryBuffer historyBuffer,
            Action<string, bool, TemperatureReading?, string?> updateDisplay,
            Action<Exception> reportReadError,
            Action<IGpuProviderLifecycle?, string> safeDisconnect)
        {
            _lifecycleOwner = lifecycleOwner ?? throw new ArgumentNullException(nameof(lifecycleOwner));
            _historyBuffer = historyBuffer ?? throw new ArgumentNullException(nameof(historyBuffer));
            _updateDisplay = updateDisplay ?? throw new ArgumentNullException(nameof(updateDisplay));
            _reportReadError = reportReadError ?? throw new ArgumentNullException(nameof(reportReadError));
            _safeDisconnect = safeDisconnect ?? throw new ArgumentNullException(nameof(safeDisconnect));
        }

        public GpuMonitoringSession? TryInitializeSession(
            GpuMonitoringInitializationResult result,
            CancellationToken cancellationToken,
            Func<bool> isDisposing)
        {
            if (cancellationToken.IsCancellationRequested || isDisposing())
            {
                _safeDisconnect(result.ProviderLifecycle, "Error disconnecting provider after cancellation");
                return null;
            }

            bool registered = _lifecycleOwner.TryRegister(result.ProviderLifecycle);
            if (!registered)
            {
                _safeDisconnect(result.ProviderLifecycle, "Error disconnecting provider during disposal race");
                return null;
            }

            var readCycle = new MonitoringReadCycle(
                result.HardwareMonitorService!,
                _updateDisplay,
                _reportReadError,
                result.ProviderId!,
                result.DeviceId!,
                result.DeviceName!,
                _historyBuffer);

            return new GpuMonitoringSession(
                result.HardwareMonitorService!,
                result.ProviderId!,
                result.DeviceId!,
                result.DeviceName!,
                readCycle);
        }
    }
}