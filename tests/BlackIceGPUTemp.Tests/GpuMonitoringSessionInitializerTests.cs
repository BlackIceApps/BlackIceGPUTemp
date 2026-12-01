using System;
using System.Collections.Generic;
using System.Threading;
using BlackIceGPUTemp.Application;
using BlackIceGPUTemp.Monitoring;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.History;
using BlackIceGPUTemp.Monitoring.Runtime;
using BlackIceGPUTemp.Tray;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public class GpuMonitoringSessionInitializerTests
    {
        private sealed class FakeLifecycle : IGpuProviderLifecycle
        {
            public int ConnectCallCount { get; private set; }
            public int DisconnectCallCount { get; private set; }
            public bool ConnectResult { get; set; } = true;
            public string? ConnectError { get; set; }

            public bool Connect(out string? error)
            {
                ConnectCallCount++;
                error = ConnectError;
                return ConnectResult;
            }

            public void Disconnect()
            {
                DisconnectCallCount++;
            }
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

        private HardwareMonitorService CreateMonitorService(Func<CancellationToken, (bool success, TemperatureReading? reading, string? error)> readFunc)
        {
            var device = new FakeGpuDevice(readFunc);
            return new HardwareMonitorService(device);
        }

        private TemperatureReading CreateReading(double celsius = 65.5)
        {
            return new TemperatureReading(celsius, "GPU Core", DateTimeOffset.UtcNow);
        }

        private GpuMonitoringSessionInitializer CreateInitializer(
            MonitoringLifecycleOwner? lifecycleOwner = null,
            TemperatureHistoryBuffer? historyBuffer = null,
            Action<string, bool, TemperatureReading?, string?>? updateDisplay = null,
            Action<Exception>? reportReadError = null,
            Action<IGpuProviderLifecycle?, string>? safeDisconnect = null)
        {
            var clock = new FakeClock();
            var owner = lifecycleOwner ?? new MonitoringLifecycleOwner();
            var buffer = historyBuffer ?? new TemperatureHistoryBuffer(clock);
            var update = updateDisplay ?? ((d, s, r, e) => { });
            var report = reportReadError ?? (ex => { });
            var disconnect = safeDisconnect ?? ((l, m) => l?.Disconnect());

            return new GpuMonitoringSessionInitializer(owner, buffer, update, report, disconnect);
        }

        private GpuMonitoringInitializationResult CreateSuccessResult(
            HardwareMonitorService monitorService,
            IGpuProviderLifecycle? lifecycle = null)
        {
            return new GpuMonitoringInitializationResult(
                monitorService,
                "test-provider",
                "test-device",
                "Test GPU",
                lifecycle);
        }

        [Fact]
        public void TryInitializeSession_Success_ReturnsSessionWithCorrectData()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var lifecycle = new FakeLifecycle();
            var result = CreateSuccessResult(monitorService, lifecycle);
            var initializer = CreateInitializer();

            var session = initializer.TryInitializeSession(result, CancellationToken.None, () => false);

            Assert.NotNull(session);
            Assert.Same(monitorService, session.MonitorService);
            Assert.Equal("test-provider", session.ProviderId);
            Assert.Equal("test-device", session.DeviceId);
            Assert.Equal("Test GPU", session.DeviceName);
            Assert.NotNull(session.ReadCycle);
            Assert.True(lifecycle.DisconnectCallCount == 0);
        }

        [Fact]
        public void TryInitializeSession_Success_RegistersProviderLifecycle()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var lifecycle = new FakeLifecycle();
            var result = CreateSuccessResult(monitorService, lifecycle);
            var owner = new MonitoringLifecycleOwner();
            var initializer = CreateInitializer(lifecycleOwner: owner);

            var session = initializer.TryInitializeSession(result, CancellationToken.None, () => false);

            Assert.NotNull(session);
            var taken = owner.StopAndTake();
            Assert.Same(lifecycle, taken);
        }

        [Fact]
        public void TryInitializeSession_CancellationBeforeSession_DisconnectsProviderAndReturnsNull()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var lifecycle = new FakeLifecycle();
            var result = CreateSuccessResult(monitorService, lifecycle);
            var cts = new CancellationTokenSource();
            cts.Cancel();
            var initializer = CreateInitializer();

            var session = initializer.TryInitializeSession(result, cts.Token, () => false);

            Assert.Null(session);
            Assert.Equal(1, lifecycle.DisconnectCallCount);
        }

        [Fact]
        public void TryInitializeSession_DisposingBeforeSession_DisconnectsProviderAndReturnsNull()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var lifecycle = new FakeLifecycle();
            var result = CreateSuccessResult(monitorService, lifecycle);
            var initializer = CreateInitializer();

            var session = initializer.TryInitializeSession(result, CancellationToken.None, () => true);

            Assert.Null(session);
            Assert.Equal(1, lifecycle.DisconnectCallCount);
        }

        [Fact]
        public void TryInitializeSession_RegistrationFails_DisconnectsProviderAndReturnsNull()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var lifecycle1 = new FakeLifecycle();
            var lifecycle2 = new FakeLifecycle();
            var result = CreateSuccessResult(monitorService, lifecycle2);
            var owner = new MonitoringLifecycleOwner();

            owner.TryRegister(lifecycle1);

            var initializer = CreateInitializer(lifecycleOwner: owner);

            var session = initializer.TryInitializeSession(result, CancellationToken.None, () => false);

            Assert.Null(session);
            Assert.Equal(1, lifecycle2.DisconnectCallCount);
        }

        [Fact]
        public void TryInitializeSession_NullProviderLifecycle_RegistersNullAndReturnsSession()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var result = CreateSuccessResult(monitorService, null);
            var initializer = CreateInitializer();

            var session = initializer.TryInitializeSession(result, CancellationToken.None, () => false);

            Assert.NotNull(session);
            Assert.Equal("test-provider", session.ProviderId);
        }

        [Fact]
        public void TryInitializeSession_CancellationBeforeRegistration_DisconnectsProviderOnce()
        {
            var monitorService = CreateMonitorService(_ => (true, CreateReading(), null));
            var lifecycle = new FakeLifecycle();
            var result = CreateSuccessResult(monitorService, lifecycle);
            var owner = new MonitoringLifecycleOwner();
            var initializer = CreateInitializer(lifecycleOwner: owner);

            var cts = new CancellationTokenSource();
            cts.Cancel();

            var session = initializer.TryInitializeSession(result, cts.Token, () => false);

            Assert.Null(session);
            Assert.Equal(1, lifecycle.DisconnectCallCount);
        }

        [Fact]
        public void TryInitializeSession_PassesCorrectParametersToReadCycle()
        {
            var expectedReading = CreateReading(65.5);
            var monitorService = CreateMonitorService(_ => (true, expectedReading, null));
            var lifecycle = new FakeLifecycle();
            var result = CreateSuccessResult(monitorService, lifecycle);
            var clock = new FakeClock();
            var historyBuffer = new TemperatureHistoryBuffer(clock);
            string? capturedDeviceName = null;
            bool? capturedSuccess = null;
            TemperatureReading? capturedReading = null;
            string? capturedError = null;
            int updateDisplayCallCount = 0;
            var initializer = CreateInitializer(
                historyBuffer: historyBuffer,
                updateDisplay: (deviceName, success, reading, error) =>
                {
                    capturedDeviceName = deviceName;
                    capturedSuccess = success;
                    capturedReading = reading;
                    capturedError = error;
                    updateDisplayCallCount++;
                },
                reportReadError: ex => { },
                safeDisconnect: (l, m) => { });

            var session = initializer.TryInitializeSession(result, CancellationToken.None, () => false);

            Assert.NotNull(session);
            clock.Advance(TimeSpan.FromMinutes(10));
            session.ReadCycle.Execute(CancellationToken.None, () => false);

            Assert.Equal(1, updateDisplayCallCount);
            Assert.Equal("Test GPU", capturedDeviceName);
            Assert.True(capturedSuccess);
            Assert.Same(expectedReading, capturedReading);
            Assert.Null(capturedError);
        }

        [Fact]
        public void Constructor_NullLifecycleOwner_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => new GpuMonitoringSessionInitializer(
                null!,
                new TemperatureHistoryBuffer(new StopwatchClock()),
                (d, s, r, e) => { },
                ex => { },
                (l, m) => { }));
        }

        [Fact]
        public void Constructor_NullHistoryBuffer_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => new GpuMonitoringSessionInitializer(
                new MonitoringLifecycleOwner(),
                null!,
                (d, s, r, e) => { },
                ex => { },
                (l, m) => { }));
        }

        [Fact]
        public void Constructor_NullUpdateDisplay_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => new GpuMonitoringSessionInitializer(
                new MonitoringLifecycleOwner(),
                new TemperatureHistoryBuffer(new StopwatchClock()),
                null!,
                ex => { },
                (l, m) => { }));
        }

        [Fact]
        public void Constructor_NullReportReadError_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => new GpuMonitoringSessionInitializer(
                new MonitoringLifecycleOwner(),
                new TemperatureHistoryBuffer(new StopwatchClock()),
                (d, s, r, e) => { },
                null!,
                (l, m) => { }));
        }

        [Fact]
        public void Constructor_NullSafeDisconnect_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => new GpuMonitoringSessionInitializer(
                new MonitoringLifecycleOwner(),
                new TemperatureHistoryBuffer(new StopwatchClock()),
                (d, s, r, e) => { },
                ex => { },
                null!));
        }
    }
}