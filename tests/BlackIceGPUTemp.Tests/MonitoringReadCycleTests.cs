using System;
using System.Collections.Generic;
using System.Threading;
using BlackIceGPUTemp.Monitoring;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.History;
using BlackIceGPUTemp.Monitoring.Runtime;
using BlackIceGPUTemp.Tray;
using BlackIceGPUTemp.UI.Display;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public class MonitoringReadCycleTests
    {
        private readonly List<string> _tooltipResults = new();
        private readonly List<string> _iconResults = new();
        private readonly List<Exception> _reportedErrors = new();

        private Action<Action> _dispatcher = action => action();
        private Action<string> _updateTooltip;
        private Action<string> _updateIcon;
        private Action<Exception> _reportError;

        public MonitoringReadCycleTests()
        {
            _updateTooltip = text => _tooltipResults.Add(text);
            _updateIcon = text => _iconResults.Add(text);
            _reportError = ex => _reportedErrors.Add(ex);
        }

        private sealed class FakeClock : IClock
        {
            private TimeSpan _elapsed;

            public TimeSpan Elapsed => _elapsed;

            public void Advance(TimeSpan delta)
            {
                if (delta < TimeSpan.Zero)
                {
                    throw new ArgumentOutOfRangeException(nameof(delta), "Cannot advance clock backwards.");
                }
                _elapsed += delta;
            }
        }

        private class FakeGpuDevice : IGpuDevice
        {
            public string Id { get; } = "test-device";
            public string ProviderId => "test-provider";
            public string Name => "Test GPU";
            public GpuVendor Vendor => GpuVendor.Unknown;
            public GpuKind Kind => GpuKind.Discrete;

            private readonly Func<CancellationToken, (bool success, TemperatureReading? reading, string? error)> _readFunc;

            public FakeGpuDevice(Func<CancellationToken, (bool success, TemperatureReading? reading, string? error)> readFunc)
            {
                _readFunc = readFunc;
            }

            public bool TryReadTemperature(out TemperatureReading? reading, out string? error, CancellationToken cancellationToken = default)
            {
                var result = _readFunc(cancellationToken);
                reading = result.reading;
                error = result.error;
                return result.success;
            }
        }

        private MonitoringReadCycle CreateCycle(
            HardwareMonitorService monitorService,
            TemperatureHistoryBuffer historyBuffer,
            string providerId = "test-provider",
            string deviceId = "test-device",
            string deviceName = "Test GPU")
        {
            var updateDisplay = new Action<string, bool, TemperatureReading?, string?>(
                (deviceName, success, reading, error) =>
                {
                    var displayUpdater = new MonitoringDisplayUpdater(_dispatcher, _updateTooltip, _updateIcon, _reportError);
                    displayUpdater.Update(deviceName, success, reading, error);
                });
            return new MonitoringReadCycle(monitorService, updateDisplay, _reportError, providerId, deviceId, deviceName, historyBuffer);
        }

        private HardwareMonitorService CreateMonitorService(Func<CancellationToken, (bool success, TemperatureReading? reading, string? error)> readFunc)
        {
            var device = new FakeGpuDevice(readFunc);
            return new HardwareMonitorService(device);
        }

        private TemperatureReading CreateReading(double celsius = 65.5)
        {
            return new TemperatureReading(celsius, "GPU Core", DateTimeOffset.UtcNow);
        }

        [Fact]
        public void Execute_SuccessfulRead_UpdatesTooltipAndIcon()
        {
            var reading = CreateReading(65.5);
            var monitorService = CreateMonitorService(_ => (true, reading, null));
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            clock.Advance(TimeSpan.FromMinutes(10));
            cycle.Execute(CancellationToken.None, () => false);

            Assert.Single(_tooltipResults);
            Assert.Single(_iconResults);
            Assert.Equal("Test GPU: 66°C", _tooltipResults[0]);
            Assert.Equal("66", _iconResults[0]);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Equal(65.5, snapshot[0].TemperatureCelsius);
            Assert.Equal(TimeSpan.FromMinutes(10), snapshot[0].MonotonicTimestamp);
        }

        [Fact]
        public void Execute_FailedReadWithErrorMessage_UpdatesTooltipWithErrorAndDashIcon()
        {
            var monitorService = CreateMonitorService(_ => (false, null, "Device not found"));
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            clock.Advance(TimeSpan.FromMinutes(10));
            cycle.Execute(CancellationToken.None, () => false);

            Assert.Single(_tooltipResults);
            Assert.Single(_iconResults);
            Assert.Equal("Test GPU: Device not found", _tooltipResults[0]);
            Assert.Equal("--", _iconResults[0]);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Null(snapshot[0].TemperatureCelsius);
            Assert.Equal(TimeSpan.FromMinutes(10), snapshot[0].MonotonicTimestamp);
        }

        [Fact]
        public void Execute_FailedReadWithoutErrorMessage_UpdatesTooltipUnavailableAndDashIcon()
        {
            var monitorService = CreateMonitorService(_ => (false, null, ""));
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            clock.Advance(TimeSpan.FromMinutes(10));
            cycle.Execute(CancellationToken.None, () => false);

            Assert.Single(_tooltipResults);
            Assert.Single(_iconResults);
            Assert.Equal("Test GPU: Failed to read temperature from device.", _tooltipResults[0]);
            Assert.Equal("--", _iconResults[0]);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Null(snapshot[0].TemperatureCelsius);
        }

        [Fact]
        public void Execute_FailedReadWithNullError_UpdatesTooltipUnavailableAndDashIcon()
        {
            var monitorService = CreateMonitorService(_ => (false, null, null));
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            clock.Advance(TimeSpan.FromMinutes(10));
            cycle.Execute(CancellationToken.None, () => false);

            Assert.Single(_tooltipResults);
            Assert.Single(_iconResults);
            Assert.Equal("Test GPU: Failed to read temperature from device.", _tooltipResults[0]);
            Assert.Equal("--", _iconResults[0]);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Null(snapshot[0].TemperatureCelsius);
        }

        [Fact]
        public void Execute_FailedReadWithWhitespaceError_UpdatesTooltipUnavailableAndDashIcon()
        {
            var monitorService = CreateMonitorService(_ => (false, null, "   "));
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            clock.Advance(TimeSpan.FromMinutes(10));
            cycle.Execute(CancellationToken.None, () => false);

            Assert.Single(_tooltipResults);
            Assert.Single(_iconResults);
            Assert.Equal("Test GPU: Failed to read temperature from device.", _tooltipResults[0]);
            Assert.Equal("--", _iconResults[0]);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Null(snapshot[0].TemperatureCelsius);
        }

        [Fact]
        public void Execute_ExceptionDuringRead_ReportsErrorAndUpdatesUnavailable()
        {
            var exception = new InvalidOperationException("Hardware failure");
            var monitorService = CreateMonitorService(_ => throw exception);
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            clock.Advance(TimeSpan.FromMinutes(10));
            cycle.Execute(CancellationToken.None, () => false);

            Assert.Single(_tooltipResults);
            Assert.Single(_iconResults);
            Assert.Equal("Test GPU: Temp unavailable", _tooltipResults[0]);
            Assert.Equal("--", _iconResults[0]);
            Assert.Single(_reportedErrors);
            Assert.Same(exception, _reportedErrors[0]);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Null(snapshot[0].TemperatureCelsius);
        }

        [Fact]
        public void Execute_CancellationBeforeRead_NoReadNoUpdate()
        {
            var readCalled = false;
            var monitorService = CreateMonitorService(ct =>
            {
                readCalled = true;
                ct.ThrowIfCancellationRequested();
                return (true, CreateReading(), null);
            });
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);
            var cts = new CancellationTokenSource();
            cts.Cancel();

            cycle.Execute(cts.Token, () => false);

            Assert.False(readCalled);
            Assert.Empty(_tooltipResults);
            Assert.Empty(_iconResults);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Empty(snapshot);
        }

        [Fact]
        public void Execute_CancellationDuringRead_NoUpdate()
        {
            var cts = new CancellationTokenSource();
            var monitorService = CreateMonitorService(ct =>
            {
                cts.Cancel();
                return (true, CreateReading(), null);
            });
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            cycle.Execute(cts.Token, () => false);

            Assert.Empty(_tooltipResults);
            Assert.Empty(_iconResults);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Empty(snapshot);
        }

        [Fact]
        public void Execute_DisposingTrueBeforeRead_NoReadNoUpdate()
        {
            var readCalled = false;
            var monitorService = CreateMonitorService(_ =>
            {
                readCalled = true;
                return (true, CreateReading(), null);
            });
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            cycle.Execute(CancellationToken.None, () => true);

            Assert.False(readCalled);
            Assert.Empty(_tooltipResults);
            Assert.Empty(_iconResults);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Empty(snapshot);
        }

        [Fact]
        public void Execute_DisposingBecomesTrueDuringRead_NoUpdate()
        {
            var disposing = false;
            var readCompleted = false;
            var monitorService = CreateMonitorService(_ =>
            {
                disposing = true;
                readCompleted = true;
                return (true, CreateReading(), null);
            });
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            cycle.Execute(CancellationToken.None, () => disposing);

            Assert.True(readCompleted);
            Assert.Empty(_tooltipResults);
            Assert.Empty(_iconResults);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Empty(snapshot);
        }

        [Fact]
        public void Execute_ExceptionWhenDisposingBecomesTrueDuringRead_NoReportNoUpdate()
        {
            var disposing = false;
            var exception = new InvalidOperationException("Hardware failure");
            var monitorService = CreateMonitorService(_ =>
            {
                disposing = true;
                throw exception;
            });
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            cycle.Execute(CancellationToken.None, () => disposing);

            Assert.Empty(_tooltipResults);
            Assert.Empty(_iconResults);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Empty(snapshot);
        }

        [Fact]
        public void Execute_OperationCanceledExceptionWithNonCancelledToken_ReportsErrorAndUpdatesUnavailable()
        {
            var exception = new OperationCanceledException("Canceled without token");
            var monitorService = CreateMonitorService(_ => throw exception);
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            clock.Advance(TimeSpan.FromMinutes(10));
            cycle.Execute(CancellationToken.None, () => false);

            Assert.Single(_tooltipResults);
            Assert.Single(_iconResults);
            Assert.Equal("Test GPU: Temp unavailable", _tooltipResults[0]);
            Assert.Equal("--", _iconResults[0]);
            Assert.Single(_reportedErrors);
            Assert.Same(exception, _reportedErrors[0]);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Null(snapshot[0].TemperatureCelsius);
        }

        [Fact]
        public void Execute_ExceptionThrownAndTokenCancelledBeforeHandling_NoReportNoUpdate()
        {
            var cts = new CancellationTokenSource();
            var exception = new InvalidOperationException("Hardware failure");
            var monitorService = CreateMonitorService(_ =>
            {
                cts.Cancel();
                throw exception;
            });
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            cycle.Execute(cts.Token, () => false);

            Assert.Empty(_tooltipResults);
            Assert.Empty(_iconResults);
            Assert.Empty(_reportedErrors);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Empty(snapshot);
        }

        [Fact]
        public void Execute_CancellationDuringErrorReporting_NoUpdate()
        {
            var cts = new CancellationTokenSource();
            var exception = new InvalidOperationException("Hardware failure");
            var monitorService = CreateMonitorService(_ => throw exception);

            Exception? reportedEx = null;
            _reportError = ex =>
            {
                reportedEx = ex;
                cts.Cancel();
            };

            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            cycle.Execute(cts.Token, () => false);

            Assert.NotNull(reportedEx);
            Assert.Same(exception, reportedEx);
            Assert.Empty(_tooltipResults);
            Assert.Empty(_iconResults);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Empty(snapshot);
        }

        [Fact]
        public void Execute_ReportErrorThrows_StillUpdatesDisplayToUnavailable()
        {
            var exception = new InvalidOperationException("Hardware failure");
            var reportErrorException = new InvalidOperationException("Reporting failed");
            var monitorService = CreateMonitorService(_ => throw exception);

            Exception? reportedEx = null;
            _reportError = ex =>
            {
                reportedEx = ex;
                throw reportErrorException;
            };

            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            var cycle = CreateCycle(monitorService, historyBuffer);

            clock.Advance(TimeSpan.FromMinutes(10));
            cycle.Execute(CancellationToken.None, () => false);

            Assert.Single(_tooltipResults);
            Assert.Single(_iconResults);
            Assert.Equal("Test GPU: Temp unavailable", _tooltipResults[0]);
            Assert.Equal("--", _iconResults[0]);
            Assert.NotNull(reportedEx);
            Assert.Same(exception, reportedEx);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Null(snapshot[0].TemperatureCelsius);
        }

        [Fact]
        public void Execute_SuccessfulRead_DisplayUpdateThrows_HistoryRecorded()
        {
            var reading = CreateReading(65.5);
            var monitorService = CreateMonitorService(_ => (true, reading, null));
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);

            _updateIcon = _ => throw new InvalidOperationException("UI update failed");
            var cycle = CreateCycle(monitorService, historyBuffer);

            clock.Advance(TimeSpan.FromMinutes(10));
            cycle.Execute(CancellationToken.None, () => false);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Equal(65.5, snapshot[0].TemperatureCelsius);
            Assert.Equal(TimeSpan.FromMinutes(10), snapshot[0].MonotonicTimestamp);
            Assert.Single(_reportedErrors);
        }

        [Fact]
        public void Execute_FailedRead_DisplayUpdateThrows_HistoryRecorded()
        {
            var monitorService = CreateMonitorService(_ => (false, null, "Device not found"));
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);

            _updateIcon = _ => throw new InvalidOperationException("UI update failed");
            var cycle = CreateCycle(monitorService, historyBuffer);

            clock.Advance(TimeSpan.FromMinutes(10));
            cycle.Execute(CancellationToken.None, () => false);

            var snapshot = historyBuffer.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Null(snapshot[0].TemperatureCelsius);
            Assert.Equal(TimeSpan.FromMinutes(10), snapshot[0].MonotonicTimestamp);
            Assert.Single(_reportedErrors);
        }

        [Fact]
        public void Constructor_NullMonitorService_ThrowsArgumentNullException()
        {
            var updateDisplay = new Action<string, bool, TemperatureReading?, string?>(
                (deviceName, success, reading, error) =>
                {
                    var displayUpdater = new MonitoringDisplayUpdater(_dispatcher, _updateTooltip, _updateIcon, _reportError);
                    displayUpdater.Update(deviceName, success, reading, error);
                });
            var historyBuffer = new TemperatureHistoryBuffer(new StopwatchClock());
            Assert.Throws<ArgumentNullException>(() => new MonitoringReadCycle(
                null!,
                updateDisplay,
                _reportError,
                "provider",
                "device",
                "Test GPU",
                historyBuffer));
        }

        [Fact]
        public void Constructor_NullUpdateDisplay_ThrowsArgumentNullException()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var historyBuffer = new TemperatureHistoryBuffer(new StopwatchClock());
            Assert.Throws<ArgumentNullException>(() => new MonitoringReadCycle(
                monitorService,
                null!,
                _reportError,
                "provider",
                "device",
                "Test GPU",
                historyBuffer));
        }

        [Fact]
        public void Constructor_NullReportError_ThrowsArgumentNullException()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var updateDisplay = new Action<string, bool, TemperatureReading?, string?>(
                (deviceName, success, reading, error) =>
                {
                    var displayUpdater = new MonitoringDisplayUpdater(_dispatcher, _updateTooltip, _updateIcon, _reportError);
                    displayUpdater.Update(deviceName, success, reading, error);
                });
            var historyBuffer = new TemperatureHistoryBuffer(new StopwatchClock());
            Assert.Throws<ArgumentNullException>(() => new MonitoringReadCycle(
                monitorService,
                updateDisplay,
                null!,
                "provider",
                "device",
                "Test GPU",
                historyBuffer));
        }

        [Fact]
        public void Constructor_NullProviderId_ThrowsArgumentNullException()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var updateDisplay = new Action<string, bool, TemperatureReading?, string?>(
                (deviceName, success, reading, error) =>
                {
                    var displayUpdater = new MonitoringDisplayUpdater(_dispatcher, _updateTooltip, _updateIcon, _reportError);
                    displayUpdater.Update(deviceName, success, reading, error);
                });
            var historyBuffer = new TemperatureHistoryBuffer(new StopwatchClock());
            Assert.Throws<ArgumentNullException>(() => new MonitoringReadCycle(
                monitorService,
                updateDisplay,
                _reportError,
                null!,
                "device",
                "Test GPU",
                historyBuffer));
        }

        [Fact]
        public void Constructor_NullDeviceId_ThrowsArgumentNullException()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var updateDisplay = new Action<string, bool, TemperatureReading?, string?>(
                (deviceName, success, reading, error) =>
                {
                    var displayUpdater = new MonitoringDisplayUpdater(_dispatcher, _updateTooltip, _updateIcon, _reportError);
                    displayUpdater.Update(deviceName, success, reading, error);
                });
            var historyBuffer = new TemperatureHistoryBuffer(new StopwatchClock());
            Assert.Throws<ArgumentNullException>(() => new MonitoringReadCycle(
                monitorService,
                updateDisplay,
                _reportError,
                "provider",
                null!,
                "Test GPU",
                historyBuffer));
        }

        [Fact]
        public void Constructor_NullDeviceName_ThrowsArgumentNullException()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var updateDisplay = new Action<string, bool, TemperatureReading?, string?>(
                (deviceName, success, reading, error) =>
                {
                    var displayUpdater = new MonitoringDisplayUpdater(_dispatcher, _updateTooltip, _updateIcon, _reportError);
                    displayUpdater.Update(deviceName, success, reading, error);
                });
            var historyBuffer = new TemperatureHistoryBuffer(new StopwatchClock());
            Assert.Throws<ArgumentNullException>(() => new MonitoringReadCycle(
                monitorService,
                updateDisplay,
                _reportError,
                "provider",
                "device",
                null!,
                historyBuffer));
        }

        [Fact]
        public void Constructor_NullHistoryBuffer_ThrowsArgumentNullException()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var updateDisplay = new Action<string, bool, TemperatureReading?, string?>(
                (deviceName, success, reading, error) =>
                {
                    var displayUpdater = new MonitoringDisplayUpdater(_dispatcher, _updateTooltip, _updateIcon, _reportError);
                    displayUpdater.Update(deviceName, success, reading, error);
                });
            Assert.Throws<ArgumentNullException>(() => new MonitoringReadCycle(
                monitorService,
                updateDisplay,
                _reportError,
                "provider",
                "device",
                "Test GPU",
                null!));
        }
    }
}