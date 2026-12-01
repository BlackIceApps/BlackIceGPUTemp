using System;
using System.Threading;
using BlackIceGPUTemp.Monitoring;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.History;

namespace BlackIceGPUTemp.Monitoring.Runtime
{
    internal sealed class MonitoringReadCycle
    {
        private readonly HardwareMonitorService _monitorService;
        private readonly Action<string, bool, TemperatureReading?, string?> _updateDisplay;
        private readonly Action<Exception> _reportError;
        private readonly string _providerId;
        private readonly string _deviceId;
        private readonly string _deviceName;
        private readonly TemperatureHistoryBuffer _historyBuffer;

        public MonitoringReadCycle(
            HardwareMonitorService monitorService,
            Action<string, bool, TemperatureReading?, string?> updateDisplay,
            Action<Exception> reportError,
            string providerId,
            string deviceId,
            string deviceName,
            TemperatureHistoryBuffer historyBuffer)
        {
            _monitorService = monitorService ?? throw new ArgumentNullException(nameof(monitorService));
            _updateDisplay = updateDisplay ?? throw new ArgumentNullException(nameof(updateDisplay));
            _reportError = reportError ?? throw new ArgumentNullException(nameof(reportError));
            _providerId = providerId ?? throw new ArgumentNullException(nameof(providerId));
            _deviceId = deviceId ?? throw new ArgumentNullException(nameof(deviceId));
            _deviceName = deviceName ?? throw new ArgumentNullException(nameof(deviceName));
            _historyBuffer = historyBuffer ?? throw new ArgumentNullException(nameof(historyBuffer));
        }

        public void Execute(CancellationToken cancellationToken, Func<bool> isDisposing)
        {
            if (cancellationToken.IsCancellationRequested || isDisposing())
            {
                return;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                bool success = _monitorService.TryReadTemperature(
                    _providerId,
                    _deviceId,
                    out var reading,
                    out var error,
                    cancellationToken);

                if (cancellationToken.IsCancellationRequested || isDisposing())
                {
                    return;
                }

                if (success && reading != null)
                {
                    _historyBuffer.Add(reading);
                }
                else
                {
                    _historyBuffer.AddGap();
                }

                _updateDisplay(_deviceName, success, reading, error);
            }
            catch (OperationCanceledException ex)
            {
                if (!cancellationToken.IsCancellationRequested && !isDisposing())
                {
                    ReportAndUpdateUnavailable(ex, cancellationToken, isDisposing);
                }
            }
            catch (Exception ex)
            {
                if (!cancellationToken.IsCancellationRequested && !isDisposing())
                {
                    ReportAndUpdateUnavailable(ex, cancellationToken, isDisposing);
                }
            }
        }

        private void ReportAndUpdateUnavailable(Exception ex, CancellationToken cancellationToken, Func<bool> isDisposing)
        {
            if (cancellationToken.IsCancellationRequested || isDisposing())
            {
                return;
            }

            try
            {
                _reportError(ex);
            }
            catch
            {
            }

            if (cancellationToken.IsCancellationRequested || isDisposing())
            {
                return;
            }

            _historyBuffer.AddGap();

            _updateDisplay(_deviceName, false, null, null);
        }
    }
}