using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.Providers.Amd;
using BlackIceGPUTemp.Monitoring.Providers.Amd.Native;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public partial class AmdAdlxProviderTests
    {
        [Fact]
        public void GetPerformanceMonitoringServices_ErrorWithNonZeroPointer_ReleasesPointerOnce_NotCached()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 },
                GetPerfServicesHandler = (IntPtr sys, out IntPtr svc) =>
                {
                    svc = new IntPtr(0x4000); // Non-zero pointer on failure
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);
            Assert.False(success);
            Assert.Equal("Failed to get performance monitoring services.", error);
            Assert.Null(reading);

            // Services pointer (0x4000) released exactly once despite failure
            Assert.Contains(0x4000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);

            provider.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
            // Services still released exactly once (not again on Disconnect)
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
        }

        [Fact]
        public void GetSupportedGpuMetrics_ErrorWithNonZeroPointer_ReleasesPointerOnce_NotCached()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 },
                GetSupportedMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr ms) =>
                {
                    ms = new IntPtr(0x6000); // Non-zero pointer on failure
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);
            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Failed to check GPU temperature support", error);
            Assert.Contains("-1", error);
            Assert.Null(reading);

            // MetricsSupport pointer (0x6000) released exactly once despite failure
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);

            provider.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
            // MetricsSupport still released exactly once (not again on Disconnect)
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);
        }

        [Fact]
        public void GetSupportedGpuMetrics_CancellationAfterPointerAcquired_ReleasesPointerOnce()
        {
            var firstCall = true;
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 },
                GetSupportedMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr ms) =>
                {
                    ms = new IntPtr(0x6000); // Acquire pointer
                    if (firstCall)
                    {
                        firstCall = false;
                        throw new OperationCanceledException(); // Then cancel
                    }
                    return 0;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();

            // First read - cancelled after GetSupportedGpuMetrics acquires pointer
            Assert.Throws<OperationCanceledException>(() => provider.TryReadTemperatureInternal(12345, out _, out _, cts.Token));

            // MetricsSupport pointer (0x6000) released exactly once after failed acquisition
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);

            // Second read without cancellation should succeed and populate cache
            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);
            Assert.True(success);
            Assert.NotNull(reading);
            Assert.Equal(65.5, reading!.Celsius);

            // GetSupportedGpuMetrics called twice (once before cancellation, once on successful retry)
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(2, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(1, fake.IsSupportedGpuTemperatureCallCount);

            provider.Disconnect();

            // MetricsSupport pointer (0x6000) released twice total:
            // once after cancelled first acquisition, once during Disconnect for cached pointer
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x6000));
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void GetSupportedGpuMetrics_ExceptionAfterPointerAcquired_ReleasesPointerOnce()
        {
            var threw = false;
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 },
                GetSupportedMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr ms) =>
                {
                    ms = new IntPtr(0x6000); // Acquire pointer
                    if (!threw)
                    {
                        threw = true;
                        throw new InvalidOperationException("Simulated exception"); // Then throw
                    }
                    return 0;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // First read - exception after GetSupportedGpuMetrics acquires pointer
            // Exception is caught and converted to failure result
            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);
            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Exception during temperature read", error);
            Assert.Null(reading);

            // MetricsSupport pointer (0x6000) released exactly once after failed acquisition
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);

            // Second read without exception should succeed and populate cache
            // (threw is now true, so handler returns success)
            success = provider.TryReadTemperatureInternal(12345, out reading, out error);
            Assert.True(success);
            Assert.NotNull(reading);
            Assert.Equal(65.5, reading!.Celsius);

            // GetSupportedGpuMetrics called twice (once failed, once succeeded)
            Assert.Equal(2, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(1, fake.IsSupportedGpuTemperatureCallCount);

            provider.Disconnect();

            // MetricsSupport pointer (0x6000) released twice total:
            // once after failed first acquisition, once during Disconnect for cached pointer
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x6000));
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void GetPerformanceMonitoringServices_ExceptionAfterPointerAcquired_ReleasesPointerOnce()
        {
            var threw = false;
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 },
                GetPerfServicesHandler = (IntPtr sys, out IntPtr svc) =>
                {
                    svc = new IntPtr(0x4000); // Acquire pointer
                    if (!threw)
                    {
                        threw = true;
                        throw new InvalidOperationException("Simulated exception"); // Then throw
                    }
                    return 0;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // First read - exception after GetPerformanceMonitoringServices acquires pointer
            // Exception is caught and converted to failure result
            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);
            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Exception during temperature read", error);
            Assert.Null(reading);

            // Services pointer (0x4000) released exactly once after failed acquisition
            Assert.Contains(0x4000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);

            // Second read without exception should succeed and populate cache
            // (threw is now true, so handler returns success)
            success = provider.TryReadTemperatureInternal(12345, out reading, out error);
            Assert.True(success);
            Assert.NotNull(reading);
            Assert.Equal(65.5, reading!.Celsius);

            // GetPerformanceMonitoringServices called twice (once failed, once succeeded)
            Assert.Equal(2, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(1, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(1, fake.IsSupportedGpuTemperatureCallCount);

            provider.Disconnect();

            // Services pointer (0x4000) released twice total:
            // once after failed first acquisition, once during Disconnect for cached pointer
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x4000));
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }
    }
}