using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.Providers.Amd;
using BlackIceGPUTemp.Monitoring.Providers.Amd.Native;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public partial class AmdAdlxProviderTests
    {
        [Fact]
        public void TryReadTemperatureInternal_RepeatedReads_SameGpu_EnumeratesOnce()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "AMD Radeon RX 7900 XTX" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // First read
            bool success1 = provider.TryReadTemperatureInternal(12345, out var reading1, out var error1);
            Assert.True(success1);
            Assert.Null(error1);
            Assert.NotNull(reading1);
            Assert.Equal(65.5, reading1!.Celsius);

            // Second read
            bool success2 = provider.TryReadTemperatureInternal(12345, out var reading2, out var error2);
            Assert.True(success2);
            Assert.Null(error2);
            Assert.NotNull(reading2);
            Assert.Equal(65.5, reading2!.Celsius);

            // With cache, enumeration happens only on first read
            Assert.Equal(1, fake.GetGpuListSizeCallCount);
            Assert.Equal(1, fake.GetGpuAtCallCount);
            Assert.Equal(1, fake.GetGpuUniqueIdCallCount);

            // GetPerformanceMonitoringServices called once (cached session-wide)
            // GetSupportedGpuMetrics called once (cached per GPU)
            // IsSupportedGpuTemperature called once (cached per GPU)
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(1, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(1, fake.IsSupportedGpuTemperatureCallCount);
            // GetCurrentGpuMetrics and GetGpuTemperature called per read
            Assert.Equal(2, fake.GetCurrentGpuMetricsCallCount);
            Assert.Equal(2, fake.GetGpuTemperatureCallCount);

            // GPU handle (0x3000) is cached and NOT released after reads
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);

            // metrics (0x5000) released per read
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x5000));
            // metricsSupport (0x6000) and services (0x4000) NOT released per read (cached)
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);

            // Persistent session resources not released yet
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers); // system
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x2000);
            // Cached metricsSupport released on Disconnect
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);
            // Cached services released on Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // Cached GPU handle released exactly once during Disconnect (session cleanup)
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void TryReadTemperatureInternal_RepeatedReads_SameGpu_DocumentsCurrentApiCallCounts()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "AMD Radeon RX 7900 XTX" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // First read
            bool success1 = provider.TryReadTemperatureInternal(12345, out var reading1, out var error1);
            Assert.True(success1);
            Assert.Null(error1);
            Assert.NotNull(reading1);
            Assert.Equal(65.5, reading1.Celsius);

            // Second read
            bool success2 = provider.TryReadTemperatureInternal(12345, out var reading2, out var error2);
            Assert.True(success2);
            Assert.Null(error2);
            Assert.NotNull(reading2);
            Assert.Equal(65.5, reading2.Celsius);

            // Verify API call counts after two reads (with caching)
            Assert.Equal(1, fake.GetGpuListSizeCallCount);
            Assert.Equal(1, fake.GetGpuAtCallCount);
            Assert.Equal(1, fake.GetGpuUniqueIdCallCount);
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount); // cached session-wide
            Assert.Equal(1, fake.GetSupportedGpuMetricsCallCount); // cached per GPU
            Assert.Equal(1, fake.IsSupportedGpuTemperatureCallCount); // cached per GPU
            Assert.Equal(2, fake.GetCurrentGpuMetricsCallCount); // per read
            Assert.Equal(2, fake.GetGpuTemperatureCallCount); // per read

            // Verify temporary interfaces released after each read
            // metrics (0x5000) released per read (2 total)
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x5000)); // metrics
            // metricsSupport (0x6000) and services (0x4000) are cached, NOT released per read
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers); // metricsSupport
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers); // services

            // GPU handle (0x3000) is cached and NOT released after reads
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);

            // Persistent session resources not released yet
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers); // system
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x2000);
            // Cached metricsSupport released on Disconnect
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);
            // Cached services released on Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // Cached GPU handle released exactly once during Disconnect (session cleanup)
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void RepeatedReads_ReuseCachedGpuAndPerformanceInterfaces_ButAcquireFreshMetrics()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "AMD Radeon RX 7900 XTX" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // First read
            bool success1 = provider.TryReadTemperatureInternal(12345, out var reading1, out var error1);
            Assert.True(success1);
            Assert.Null(error1);
            Assert.NotNull(reading1);
            Assert.Equal(65.5, reading1.Celsius);

            // Second read
            bool success2 = provider.TryReadTemperatureInternal(12345, out var reading2, out var error2);
            Assert.True(success2);
            Assert.Null(error2);
            Assert.NotNull(reading2);
            Assert.Equal(65.5, reading2.Celsius);

            // Verify native call counters after two reads
            Assert.Equal(1, fake.GetGpuListSizeCallCount);
            Assert.Equal(1, fake.GetGpuAtCallCount);
            Assert.Equal(1, fake.GetGpuUniqueIdCallCount);
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(1, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(1, fake.IsSupportedGpuTemperatureCallCount);
            Assert.Equal(2, fake.GetCurrentGpuMetricsCallCount);
            Assert.Equal(2, fake.GetGpuTemperatureCallCount);

            // Disconnect and verify resource lifecycle
            provider.Disconnect();

            // GPU handle released on session close
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
            // metricsSupport released on session close
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);
            // performanceMonitoringServices released on session close
            Assert.Contains(0x4000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // metrics interface released after each read (2 total)
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x5000));
            // gpuList released on session close
            Assert.Contains(0x2000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x2000);

            // No double-release of any resource except metrics (0x5000) which is released once per read
            var releaseCounts = new Dictionary<int, int>();
            foreach (var ptr in fake.ReleasedPointers)
            {
                if (!releaseCounts.ContainsKey(ptr))
                    releaseCounts[ptr] = 0;
                releaseCounts[ptr]++;
            }
            foreach (var kvp in releaseCounts)
            {
                if (kvp.Key == 0x5000)
                {
                    Assert.Equal(2, kvp.Value);
                }
                else
                {
                    Assert.Equal(1, kvp.Value);
                }
            }

            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void TryReadTemperatureInternal_MultipleGpus_ReadsCorrectGpuByUniqueId()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU First", "GPU Second" },
                GpuUniqueIds = new List<int> { 11111, 22222 },
                GpuTypes = new List<int> { 2, 2 },
                GpuTemperatureSupported = new List<bool> { true, true },
                GpuTemperatures = new List<double> { 55.0, 72.5 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // Read temperature of second GPU (UniqueId = 22222)
            bool success = provider.TryReadTemperatureInternal(22222, out var reading, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.NotNull(reading);
            Assert.Equal(72.5, reading.Celsius); // Temperature from second GPU

            // Non-target GPU handle (0x3000 for index 0) released during enumeration
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);

            // Target GPU handle (0x3001 for index 1) is cached and NOT released after read
            Assert.DoesNotContain(0x3001, fake.ReleasedPointers);

            // Persistent session resources not released yet
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x2000);
            // Cached target GPU handle released exactly once during Disconnect
            Assert.Contains(0x3001, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3001);
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void TryReadTemperatureInternal_DifferentGpus_UseSeparateCacheEntries()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU First", "GPU Second" },
                GpuUniqueIds = new List<int> { 11111, 22222 },
                GpuTypes = new List<int> { 2, 2 },
                GpuTemperatureSupported = new List<bool> { true, true },
                GpuTemperatures = new List<double> { 55.0, 72.5 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // Read first GPU (UniqueId = 11111)
            bool success1 = provider.TryReadTemperatureInternal(11111, out var reading1, out var error1);
            Assert.True(success1);
            Assert.Null(error1);
            Assert.NotNull(reading1);
            Assert.Equal(55.0, reading1!.Celsius);

            // Read second GPU (UniqueId = 22222)
            bool success2 = provider.TryReadTemperatureInternal(22222, out var reading2, out var error2);
            Assert.True(success2);
            Assert.Null(error2);
            Assert.NotNull(reading2);
            Assert.Equal(72.5, reading2!.Celsius);

            // Read first GPU again - should use cache, no re-enumeration
            bool success3 = provider.TryReadTemperatureInternal(11111, out var reading3, out var error3);
            Assert.True(success3);
            Assert.Null(error3);
            Assert.NotNull(reading3);
            Assert.Equal(55.0, reading3!.Celsius);

            // Read second GPU again - should use cache, no re-enumeration
            bool success4 = provider.TryReadTemperatureInternal(22222, out var reading4, out var error4);
            Assert.True(success4);
            Assert.Null(error4);
            Assert.NotNull(reading4);
            Assert.Equal(72.5, reading4!.Celsius);

            // Enumeration happened only once per unique GPU on first access
            // First read (11111): GetGpuAt called once (index 0 = target), returns immediately
            // Second read (22222): GetGpuAt called twice (index 0 = non-target released, index 1 = target)
            Assert.Equal(2, fake.GetGpuListSizeCallCount);
            Assert.Equal(3, fake.GetGpuAtCallCount);
            Assert.Equal(3, fake.GetGpuUniqueIdCallCount);

            // GetPerformanceMonitoringServices called once (shared session-wide)
            // GetSupportedGpuMetrics called twice (one per GPU)
            // IsSupportedGpuTemperature called twice (one per GPU)
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(2, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(2, fake.IsSupportedGpuTemperatureCallCount);
            // GetCurrentGpuMetrics and GetGpuTemperature called per read (4 total reads)
            Assert.Equal(4, fake.GetCurrentGpuMetricsCallCount);
            Assert.Equal(4, fake.GetGpuTemperatureCallCount);

            // First read (11111): target found at index 0, loop exits early - no non-target GPU enumerated
            // Second read (22222): index 0 (0x3000) non-target released, index 1 (0x3001) target cached
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
            // 0x3001 was never non-target, so not released during enumeration
            Assert.DoesNotContain(0x3001, fake.ReleasedPointers);

            // metrics released per read (4 total) - 0x5000 for GPU0, 0x5001 for GPU1 (2 reads each)
            Assert.Equal(4, fake.ReleasedPointers.Count(p => p == 0x5000 || p == 0x5001));
            // metricsSupport (0x6000, 0x6001) and services (0x4000) NOT released per read (cached)
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x6001, fake.ReleasedPointers);
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);

            // Persistent session resources not released yet
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x2000);
            // Cached metricsSupport released on Disconnect (2 entries: 0x6000 for GPU0, 0x6001 for GPU1)
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Contains(0x6001, fake.ReleasedPointers);
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x6000 || p == 0x6001));
            // Cached services released on Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // Both cached GPU handles released exactly once during Disconnect
            // 0x3000 was released once during enumeration + once on Disconnect = 2 total
            // 0x3001 was only released on Disconnect = 1 total
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x3000));
            Assert.Equal(1, fake.ReleasedPointers.Count(p => p == 0x3001));
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void TryReadTemperatureInternal_AfterReconnect_UsesNewFakeInstance()
        {
            var fake1 = new FakeAdlxNative
            {
                GpuNames = new List<string> { "AMD Radeon RX 7900 XTX" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 60.0 }
            };
            var fake2 = new FakeAdlxNative
            {
                GpuNames = new List<string> { "AMD Radeon RX 7900 XTX" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 70.0 } // Different temperature to verify new instance
            };

            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake1 : fake2;
            });

            // First read using first session
            bool success1 = provider.TryReadTemperatureInternal(12345, out var reading1, out var error1);
            Assert.True(success1);
            Assert.Null(error1);
            Assert.NotNull(reading1);
            Assert.Equal(60.0, reading1.Celsius);
            Assert.Equal(1, fake1.InitializeCalls);
            Assert.Equal(0, fake2.InitializeCalls);

            // Disconnect first session
            provider.Disconnect();
            Assert.Equal(1, fake1.TerminateCalls);
            Assert.True(fake1.IsDisposed);

            // Connect creates new session with new FakeAdlxNative
            bool connectResult = provider.Connect(out var connectError);
            Assert.True(connectResult);
            Assert.Null(connectError);
            Assert.Equal(2, factoryCallCount);
            Assert.Equal(1, fake2.InitializeCalls); // New instance initialized

            // Second read using new session - new session enumerates once and caches
            bool success2 = provider.TryReadTemperatureInternal(12345, out var reading2, out var error2);
            Assert.True(success2);
            Assert.Null(error2);
            Assert.NotNull(reading2);
            Assert.Equal(70.0, reading2.Celsius); // Temperature from new fake instance

            // Second read uses fake2's enumeration (first read with new session)
            Assert.Equal(1, fake2.GetGpuListSizeCallCount);
            Assert.Equal(1, fake2.GetGpuAtCallCount);
            Assert.Equal(1, fake2.GetGpuUniqueIdCallCount);
            Assert.Equal(1, fake2.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(1, fake2.GetSupportedGpuMetricsCallCount);
            Assert.Equal(1, fake2.IsSupportedGpuTemperatureCallCount);
            Assert.Equal(1, fake2.GetCurrentGpuMetricsCallCount);
            Assert.Equal(1, fake2.GetGpuTemperatureCallCount);

            // fake1's resources not touched after disconnect
            Assert.Equal(1, fake1.GetGpuListSizeCallCount);
            Assert.Equal(1, fake1.GetGpuAtCallCount);
            Assert.Equal(1, fake1.GetGpuUniqueIdCallCount);

            // Repeat read with new session - should use cache, no re-enumeration
            bool success3 = provider.TryReadTemperatureInternal(12345, out var reading3, out var error3);
            Assert.True(success3);
            Assert.Null(error3);
            Assert.NotNull(reading3);
            Assert.Equal(70.0, reading3!.Celsius);

            // Still only one enumeration for fake2
            Assert.Equal(1, fake2.GetGpuListSizeCallCount);
            Assert.Equal(1, fake2.GetGpuAtCallCount);
            Assert.Equal(1, fake2.GetGpuUniqueIdCallCount);
            Assert.Equal(1, fake2.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(1, fake2.GetSupportedGpuMetricsCallCount);
            Assert.Equal(1, fake2.IsSupportedGpuTemperatureCallCount);
            // Only GetCurrentGpuMetrics and GetGpuTemperature called for the second read
            Assert.Equal(2, fake2.GetCurrentGpuMetricsCallCount);
            Assert.Equal(2, fake2.GetGpuTemperatureCallCount);

            provider.Disconnect();

            Assert.Equal(1, fake2.TerminateCalls);
            Assert.True(fake2.IsDisposed);
        }

        [Fact]
        public void AdlxSession_Cache_StoresAndRetrievesGpuHandle()
        {
            var fake = new FakeAdlxNative();
            var result = AdlxSession.Create(() => fake);
            var session = result.Session;
            var error = result.Error;
            Assert.NotNull(session);
            Assert.Null(error);

            IntPtr gpuHandle = new IntPtr(0x3000);
            bool cached = session.TryCacheGpu(12345, gpuHandle);
            Assert.True(cached);

            bool retrieved = session.TryGetCachedGpu(12345, out IntPtr retrievedHandle);
            Assert.True(retrieved);
            Assert.Equal(gpuHandle, retrievedHandle);

            session.Dispose();
        }

        [Fact]
        public void AdlxSession_Cache_RejectsDuplicateUniqueId()
        {
            var fake = new FakeAdlxNative();
            var result = AdlxSession.Create(() => fake);
            var session = result.Session;
            var error = result.Error;
            Assert.NotNull(session);
            Assert.Null(error);

            IntPtr firstHandle = new IntPtr(0x3000);
            IntPtr secondHandle = new IntPtr(0x3001);

            bool firstCached = session.TryCacheGpu(12345, firstHandle);
            Assert.True(firstCached);

            bool secondCached = session.TryCacheGpu(12345, secondHandle);
            Assert.False(secondCached);

            bool retrieved = session.TryGetCachedGpu(12345, out IntPtr retrievedHandle);
            Assert.True(retrieved);
            Assert.Equal(firstHandle, retrievedHandle);

            session.Dispose();
        }

        [Fact]
        public void AdlxSession_Cache_ReleasesCachedHandlesOnDispose_BeforeGpuList()
        {
            var fake = new FakeAdlxNative();
            var result = AdlxSession.Create(() => fake);
            var session = result.Session;
            var error = result.Error;
            Assert.NotNull(session);
            Assert.Null(error);

            IntPtr gpuHandle1 = new IntPtr(0x3000);
            IntPtr gpuHandle2 = new IntPtr(0x3001);

            session.TryCacheGpu(11111, gpuHandle1);
            session.TryCacheGpu(22222, gpuHandle2);

            session.Dispose();

            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Contains(0x3001, fake.ReleasedPointers);
            Assert.Contains(0x2000, fake.ReleasedPointers);

            int gpu1Idx = fake.ReleaseOrder.IndexOf(0x3000);
            int gpu2Idx = fake.ReleaseOrder.IndexOf(0x3001);
            int gpuListIdx = fake.ReleaseOrder.IndexOf(0x2000);

            Assert.True(gpu1Idx >= 0 && gpu2Idx >= 0 && gpuListIdx >= 0);
            Assert.True(gpu1Idx < gpuListIdx, "Cached GPU handles should be released before gpuList");
            Assert.True(gpu2Idx < gpuListIdx, "Cached GPU handles should be released before gpuList");
        }

        [Fact]
        public void AdlxSession_Cache_ReleasesEachHandleExactlyOnce()
        {
            var fake = new FakeAdlxNative();
            var result = AdlxSession.Create(() => fake);
            var session = result.Session;
            var error = result.Error;
            Assert.NotNull(session);
            Assert.Null(error);

            IntPtr gpuHandle = new IntPtr(0x3000);
            session.TryCacheGpu(12345, gpuHandle);

            session.Dispose();

            int count = fake.ReleasedPointers.Count(p => p == 0x3000);
            Assert.Equal(1, count);
        }

        [Fact]
        public void AdlxSession_Cache_AfterDispose_CannotGetOrCache()
        {
            var fake = new FakeAdlxNative();
            var result = AdlxSession.Create(() => fake);
            var session = result.Session;
            var error = result.Error;
            Assert.NotNull(session);
            Assert.Null(error);

            IntPtr gpuHandle = new IntPtr(0x3000);
            session.TryCacheGpu(12345, gpuHandle);

            session.Dispose();

            bool retrieved = session.TryGetCachedGpu(12345, out IntPtr retrievedHandle);
            Assert.False(retrieved);
            Assert.Equal(IntPtr.Zero, retrievedHandle);

            bool cached = session.TryCacheGpu(12345, gpuHandle);
            Assert.False(cached);
        }

        [Fact]
        public void AdlxSession_Cache_RejectsInvalidUniqueIdAndZeroHandle()
        {
            var fake = new FakeAdlxNative();
            var result = AdlxSession.Create(() => fake);
            var session = result.Session;
            var error = result.Error;
            Assert.NotNull(session);
            Assert.Null(error);

            bool resultZeroId = session.TryCacheGpu(0, new IntPtr(0x3000));
            Assert.False(resultZeroId);

            bool resultNegativeId = session.TryCacheGpu(-1, new IntPtr(0x3000));
            Assert.False(resultNegativeId);

            bool resultZeroHandle = session.TryCacheGpu(12345, IntPtr.Zero);
            Assert.False(resultZeroHandle);

            session.Dispose();
        }

        [Fact]
        public void AdlxSession_Cache_RejectedHandleNotReleasedBySession()
        {
            var fake = new FakeAdlxNative();
            var result = AdlxSession.Create(() => fake);
            var session = result.Session;
            var error = result.Error;
            Assert.NotNull(session);
            Assert.Null(error);

            IntPtr firstHandle = new IntPtr(0x3000);
            IntPtr secondHandle = new IntPtr(0x3001);

            session.TryCacheGpu(12345, firstHandle);
            bool secondCached = session.TryCacheGpu(12345, secondHandle);
            Assert.False(secondCached);

            session.Dispose();

            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x3001, fake.ReleasedPointers);
        }

        [Fact]
        public void AdlxSession_Cache_RejectsCacheOnDisposedSession()
        {
            var fake = new FakeAdlxNative();
            var result = AdlxSession.Create(() => fake);
            var session = result.Session;
            var error = result.Error;
            Assert.NotNull(session);
            Assert.Null(error);

            session.Dispose();

            bool cached = session.TryCacheGpu(12345, new IntPtr(0x3000));
            Assert.False(cached);
        }

        [Fact]
        public void AdlxSession_Cache_RejectsGetOnDisposedSession()
        {
            var fake = new FakeAdlxNative();
            var result = AdlxSession.Create(() => fake);
            var session = result.Session;
            var error = result.Error;
            Assert.NotNull(session);
            Assert.Null(error);

            session.TryCacheGpu(12345, new IntPtr(0x3000));
            session.Dispose();

            bool retrieved = session.TryGetCachedGpu(12345, out IntPtr handle);
            Assert.False(retrieved);
            Assert.Equal(IntPtr.Zero, handle);
        }

        [Fact]
        public void TryReadTemperatureInternal_TwoGpus_SeparateMetricsSupportCacheEntries()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU First", "GPU Second" },
                GpuUniqueIds = new List<int> { 11111, 22222 },
                GpuTypes = new List<int> { 2, 2 },
                GpuTemperatureSupported = new List<bool> { true, true },
                GpuTemperatures = new List<double> { 55.0, 72.5 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // Read first GPU
            bool success1 = provider.TryReadTemperatureInternal(11111, out var reading1, out var error1);
            Assert.True(success1);
            Assert.NotNull(reading1);
            Assert.Equal(55.0, reading1!.Celsius);

            // Read second GPU
            bool success2 = provider.TryReadTemperatureInternal(22222, out var reading2, out var error2);
            Assert.True(success2);
            Assert.NotNull(reading2);
            Assert.Equal(72.5, reading2!.Celsius);

            // Each GPU has its own metricsSupport cached
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount); // shared
            Assert.Equal(2, fake.GetSupportedGpuMetricsCallCount); // one per GPU
            Assert.Equal(2, fake.IsSupportedGpuTemperatureCallCount); // one per GPU
            Assert.Equal(2, fake.GetCurrentGpuMetricsCallCount);
            Assert.Equal(2, fake.GetGpuTemperatureCallCount);

            // metrics released per read (2 total) - 0x5000 for GPU0, 0x5001 for GPU1
            Assert.Contains(0x5000, fake.ReleasedPointers);
            Assert.Contains(0x5001, fake.ReleasedPointers);
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x5000 || p == 0x5001));
            // metricsSupport NOT released per read (cached)
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x6001, fake.ReleasedPointers);
            // services NOT released per read (cached)
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);

            provider.Disconnect();

            // Both metricsSupport entries released on Disconnect (0x6000 for GPU0, 0x6001 for GPU1)
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Contains(0x6001, fake.ReleasedPointers);
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x6000 || p == 0x6001));
            // Services released once on Disconnect
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // Both GPU handles released on Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Contains(0x3001, fake.ReleasedPointers);
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void TryReadTemperatureInternal_MultipleGpus_SharePerfServices()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU A", "GPU B", "GPU C" },
                GpuUniqueIds = new List<int> { 100, 200, 300 },
                GpuTypes = new List<int> { 2, 2, 2 },
                GpuTemperatureSupported = new List<bool> { true, true, true },
                GpuTemperatures = new List<double> { 50.0, 60.0, 70.0 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // Read all three GPUs
            provider.TryReadTemperatureInternal(100, out _, out _);
            provider.TryReadTemperatureInternal(200, out _, out _);
            provider.TryReadTemperatureInternal(300, out _, out _);

            // Perf services called only once (shared across GPUs)
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            // MetricsSupport called once per GPU
            Assert.Equal(3, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(3, fake.IsSupportedGpuTemperatureCallCount);
            // Current metrics and temperature called per read
            Assert.Equal(3, fake.GetCurrentGpuMetricsCallCount);
            Assert.Equal(3, fake.GetGpuTemperatureCallCount);

            // metrics released per read (3 total) - 0x5000, 0x5001, 0x5002
            Assert.Contains(0x5000, fake.ReleasedPointers);
            Assert.Contains(0x5001, fake.ReleasedPointers);
            Assert.Contains(0x5002, fake.ReleasedPointers);
            Assert.Equal(3, fake.ReleasedPointers.Count(p => p >= 0x5000 && p <= 0x5002));
            // metricsSupport NOT released per read (cached)
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x6001, fake.ReleasedPointers);
            Assert.DoesNotContain(0x6002, fake.ReleasedPointers);
            // services NOT released per read (cached)
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);

            provider.Disconnect();

            // Services released once
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // Three metricsSupport entries released (0x6000, 0x6001, 0x6002)
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Contains(0x6001, fake.ReleasedPointers);
            Assert.Contains(0x6002, fake.ReleasedPointers);
            Assert.Equal(3, fake.ReleasedPointers.Count(p => p >= 0x6000 && p <= 0x6002));
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void TryEnumerateDevices_PopulatesCache_ReusedByRead()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "AMD Radeon RX 7900 XTX" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // First enumerate devices (populates session services cache, but NOT metricsSupport)
            bool enumSuccess = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var enumError);
            Assert.True(enumSuccess);
            Assert.Null(enumError);
            Assert.Single(devices);

            // Verify session services cache was populated during enumeration
            // metricsSupport is NOT cached during enumeration (released in finally)
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(1, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(1, fake.IsSupportedGpuTemperatureCallCount);

            // Now read temperature - should reuse session services, but fetch and cache metricsSupport
            bool readSuccess = provider.TryReadTemperatureInternal(12345, out var reading, out var readError);
            Assert.True(readSuccess);
            Assert.NotNull(reading);
            Assert.Equal(65.5, reading!.Celsius);

            // GetPerformanceMonitoringServices remains 1 (cached session-wide)
            // GetSupportedGpuMetrics called again for caching (now 2)
            // IsSupportedGpuTemperature called again for caching (now 2)
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(2, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(2, fake.IsSupportedGpuTemperatureCallCount);
            // Only GetCurrentGpuMetrics and GetGpuTemperature called for the read
            Assert.Equal(1, fake.GetCurrentGpuMetricsCallCount);
            Assert.Equal(1, fake.GetGpuTemperatureCallCount);

            provider.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void TryReadTemperatureInternal_CachesTemperatureNotSupported()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU NoTemp" },
                GpuUniqueIds = new List<int> { 99999 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { false },
                GpuTemperatures = new List<double> { 0.0 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // First read - temperature not supported
            bool success1 = provider.TryReadTemperatureInternal(99999, out var reading1, out var error1);
            Assert.False(success1);
            Assert.Equal("GPU temperature monitoring is not supported.", error1);
            Assert.Null(reading1);

            // Second read - should use cached "not supported" result
            bool success2 = provider.TryReadTemperatureInternal(99999, out var reading2, out var error2);
            Assert.False(success2);
            Assert.Equal("GPU temperature monitoring is not supported.", error2);

            // IsSupportedGpuTemperature called only once (cached the false result)
            Assert.Equal(1, fake.IsSupportedGpuTemperatureCallCount);
            // GetSupportedGpuMetrics called only once
            Assert.Equal(1, fake.GetSupportedGpuMetricsCallCount);
            // GetCurrentGpuMetrics and GetGpuTemperature NOT called when not supported
            Assert.Equal(0, fake.GetCurrentGpuMetricsCallCount);
            Assert.Equal(0, fake.GetGpuTemperatureCallCount);

            provider.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void TryReadTemperatureInternal_GetPerfServicesFails_ReleasesServicesAndDoesNotCache()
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
                    svc = IntPtr.Zero;
                    return -1; // Fail to get services
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);
            Assert.False(success);
            Assert.Equal("Failed to get performance monitoring services.", error);
            Assert.Null(reading);

            // Services not cached, nothing to release
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);

            provider.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void TryReadTemperatureInternal_GetPerfServicesFailsWithNonZeroPointer_ReleasesServices()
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
        public void TryReadTemperatureInternal_GetSupportedMetricsFails_ReleasesMetricsSupportAndDoesNotCache()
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

            // MetricsSupport not cached, nothing to release
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers);

            provider.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void TryReadTemperatureInternal_GetSupportedMetricsFailsWithNonZeroPointer_ReleasesMetricsSupport()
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

            // MetricsSupport pointer (0x6000) released exactly once despite failure
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);

            provider.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
            // MetricsSupport still released exactly once (not again on Disconnect)
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);
        }
    }
}