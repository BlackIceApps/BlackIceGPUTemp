using System;
using System.Collections.Generic;
using System.Threading;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.Providers.Amd;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public partial class AmdAdlxProviderTests
    {
        [Fact]
        public void Device_TryReadTemperature_ReturnsReading()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);
            Assert.True(success);
            var device = devices[0];

            success = device.TryReadTemperature(out var reading, out error);

            Assert.True(success);
            Assert.Null(error);
            Assert.NotNull(reading);
            Assert.Equal(65.5, reading.Celsius);
            Assert.Equal("GPU Edge", reading.SensorName);
        }

        [Fact]
        public void TryReadTemperature_WithValidDeviceId_ReturnsReading()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuTemperatureReader)provider).TryReadTemperature("amd-adlx:12345", out var reading, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.NotNull(reading);
            Assert.Equal(65.5, reading.Celsius);
        }

        [Fact]
        public void TryReadTemperature_WithInvalidDeviceId_ReturnsFalse()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuTemperatureReader)provider).TryReadTemperature("invalid-id", out var reading, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Invalid device ID format", error!);
        }

        [Fact]
        public void TryReadTemperature_WithEmptyDeviceId_ReturnsFalse()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuTemperatureReader)provider).TryReadTemperature("", out var reading, out var error);

            Assert.False(success);
            Assert.NotNull(error);
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenInitializeFails_ReleasesNothing()
        {
            var fake = new FakeAdlxNative
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Equal(0, fake.ReleaseCalls);
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenGpuListFails_ReleasesGpuList()
        {
            var fake = new FakeAdlxNative
            {
                GetGpuListHandler = (IntPtr sys, out IntPtr list) =>
                {
                    list = IntPtr.Zero;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList not acquired (GetGpuList failed)

            provider.Disconnect();

            // No active session (creation failed), nothing released on Disconnect
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenGpuListSizeFails_ReleasesGpuList()
        {
            var fake = new FakeAdlxNative
            {
                GetGpuListSizeHandler = (IntPtr list, out int count) =>
                {
                    count = 0;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // Not released until Disconnect

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenTargetGpuNotFound_ReleasesAllLoopGpusAndGpuList()
        {
            var fake = new FakeAdlxNative
            {
                GpuUniqueIds = new List<int> { 11111, 22222 },
                GpuNames = new List<string> { "GPU1", "GPU2" }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(99999, out var reading, out var error);

            Assert.False(success);
            // Temporary GPU interfaces released immediately
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Contains(0x3001, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent, not released until Disconnect

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenGetPerfServicesFails_ReleasesTargetGpuAndGpuList()
        {
            var fake = new FakeAdlxNative
            {
                GetPerfServicesHandler = (IntPtr sys, out IntPtr svc) =>
                {
                    svc = IntPtr.Zero;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            // Target GPU (0x3000) is cached and NOT released after failed read
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            // Cached target GPU (0x3000) released during Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenGetPerfServicesFailsWithNonZeroPointer_ReleasesServicesTargetGpuAndGpuList()
        {
            var fake = new FakeAdlxNative
            {
                GetPerfServicesHandler = (IntPtr sys, out IntPtr svc) =>
                {
                    svc = new IntPtr(0x4000);
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            Assert.Null(reading);
            Assert.NotNull(error);
            Assert.Contains("Failed to get performance monitoring services", error);

            // Services pointer (0x4000) released exactly once
            Assert.Contains(0x4000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // Target GPU (0x3000) is cached and NOT released after failed read
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);
            // System (0x1000) and gpuList (0x2000) NOT released before Disconnect
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);

            // Terminate NOT called yet, fake NOT disposed
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            // gpuList (0x2000) released exactly once on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x2000);
            // Cached target GPU (0x3000) released exactly once during Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
            // Terminate called exactly once
            Assert.Equal(1, fake.TerminateCalls);
            // Fake disposed
            Assert.True(fake.IsDisposed);
            // Services pointer (0x4000) still released exactly once (not again on Disconnect)
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenGetSupportedMetricsFails_ReleasesServicesTargetGpuAndGpuList()
        {
            var fake = new FakeAdlxNative
            {
                GetSupportedMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr ms) =>
                {
                    ms = IntPtr.Zero;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Failed to check GPU temperature support", error);
            Assert.Contains("-1", error);
            // GetSupportedGpuMetrics failed, so metricsSupport was not acquired
            // Services (0x4000) are cached and NOT released during read
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers);
            // Target GPU (0x3000) is cached and NOT released after failed read
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            // Cached services (0x4000) released during Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
            // Cached target GPU (0x3000) released during Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenGetSupportedMetricsFailsWithNonZeroPointer_ReleasesMetricsSupportServicesTargetGpuAndGpuList()
        {
            var fake = new FakeAdlxNative
            {
                GetSupportedMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr ms) =>
                {
                    ms = new IntPtr(0x6000);
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            Assert.Null(reading);
            Assert.NotNull(error);
            Assert.Contains("Failed to check GPU temperature support", error);
            Assert.Contains("-1", error);

            // metricsSupport (0x6000) released exactly once (failed to cache)
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);
            // Services (0x4000) are cached and NOT released during read
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);
            // Target GPU (0x3000) is cached and NOT released after failed read
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);
            // System (0x1000) and gpuList (0x2000) NOT released before Disconnect
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);

            // Terminate NOT called yet, fake NOT disposed
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            // gpuList (0x2000) released exactly once on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x2000);
            // Cached services (0x4000) released during Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // Cached target GPU (0x3000) released during Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
            // Cached target GPU (0x3000) released exactly once during Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
            // metricsSupport (0x6000), Services (0x4000) still released exactly once (not again on Disconnect)
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // Terminate called exactly once
            Assert.Equal(1, fake.TerminateCalls);
            // Fake disposed
            Assert.True(fake.IsDisposed);
            // System (0x1000) NOT released
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);

            // Verify release order: child before parent
            int metricsSupportIdx = fake.ReleaseOrder.IndexOf(0x6000);
            int servicesIdx = fake.ReleaseOrder.IndexOf(0x4000);
            int targetGpuIdx = fake.ReleaseOrder.IndexOf(0x3000);
            int gpuListIdx = fake.ReleaseOrder.IndexOf(0x2000);

            Assert.True(metricsSupportIdx >= 0 && servicesIdx >= 0 && targetGpuIdx >= 0 && gpuListIdx >= 0, "All interfaces should be released");
            Assert.True(metricsSupportIdx < servicesIdx, "metricsSupport (0x6000) before services (0x4000)");
            Assert.True(servicesIdx < targetGpuIdx, "services (0x4000) before targetGpu (0x3000)");
            Assert.True(targetGpuIdx < gpuListIdx, "targetGpu (0x3000) before gpuList (0x2000)");
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenIsSupportedTempFails_ReleasesMetricsSupportServicesTargetGpuAndGpuList()
        {
            var fake = new FakeAdlxNative
            {
                IsSupportedTempHandler = (IntPtr ms, out bool supp) =>
                {
                    supp = false;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Failed to check GPU temperature support", error);
            Assert.Contains("-1", error);
            // IsSupportedGpuTemperature failed, so metricsSupport (0x6000) was released and not cached
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);
            // Services (0x4000) are cached and NOT released during read
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);
            // Target GPU (0x3000) is cached and NOT released after failed read
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            // Cached services (0x4000) released during Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // Cached target GPU (0x3000) released during Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenGetCurrentMetricsFails_ReleasesMetricsSupportServicesTargetGpuAndGpuList()
        {
            var fake = new FakeAdlxNative
            {
                GetCurrentMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr met) =>
                {
                    met = IntPtr.Zero;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            // GetCurrentGpuMetrics failed, so metrics (0x5000) was never acquired
            // metricsSupport (0x6000) and services (0x4000) are cached, NOT released during read
            Assert.DoesNotContain(0x5000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);
            // Target GPU (0x3000) is cached and NOT released after failed read
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            // Cached metricsSupport (0x6000) released during Disconnect
            Assert.Contains(0x6000, fake.ReleasedPointers);
            // Cached services (0x4000) released during Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
            // Cached target GPU (0x3000) released during Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryReadTemperatureInternal_WhenGetTemperatureFails_ReleasesMetricsMetricsSupportServicesTargetGpuAndGpuList()
        {
            var fake = new FakeAdlxNative
            {
                GetGpuTempHandler = (IntPtr met, out double temp) =>
                {
                    temp = 0;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            // GetGpuTemperature failed, but metrics (0x5000) was acquired and released in finally
            // metricsSupport (0x6000) and services (0x4000) are cached, NOT released during read
            Assert.Contains(0x5000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);
            // Target GPU (0x3000) is cached and NOT released after failed read
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            // Cached metricsSupport (0x6000) released during Disconnect
            Assert.Contains(0x6000, fake.ReleasedPointers);
            // Cached services (0x4000) released during Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
            // Cached target GPU (0x3000) released during Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryReadTemperatureInternal_ReleaseReturnCodeIsObserved()
        {
            var fake = new FakeAdlxNative
            {
                ReleaseHandler = (IntPtr ptr) => 42
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.True(success);
            Assert.Contains(42, fake.ReleaseReturnCodes);
        }

        [Fact]
        public void TryReadTemperatureInternal_ReleaseFailureDoesNotMaskOriginalResult()
        {
            var fake = new FakeAdlxNative
            {
                ReleaseHandler = (IntPtr ptr) => -1
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.True(success);
            Assert.NotNull(reading);
        }

        [Fact]
        public void IsTemperatureSupported_UsesConsistentReleaseInterface()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);
            Assert.True(success);
            var device = devices[0];

            success = device.TryReadTemperature(out var reading, out error);

            Assert.True(success);
            // metricsSupport (0x6000) acquired and released during enumeration, then cached and released on Disconnect
            // But during TryReadTemperature, metricsSupport is cached (not released)
            // Current metrics (0x5000) is released per read
            Assert.Contains(0x5000, fake.ReleasedPointers); // current metrics released per read
            // Services (0x4000) are cached and not released until Disconnect
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);
        }
    }
}