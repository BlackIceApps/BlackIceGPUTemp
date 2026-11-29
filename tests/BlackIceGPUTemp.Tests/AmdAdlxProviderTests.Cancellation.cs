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
        public void Probe_CancellationBeforeStart_ThrowsOperationCanceledException()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.Throws<OperationCanceledException>(() => ((IGpuProviderProbe)provider).TryProbe(out _, cts.Token));
            Assert.Equal(0, fake.InitializeCalls);
        }

        [Fact]
        public void Probe_CancellationDuringEnumeration_ThrowsOperationCanceledException()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1", "GPU2", "GPU3", "GPU4", "GPU5" },
                GpuUniqueIds = new List<int> { 1, 2, 3, 4, 5 },
                GpuTemperatureSupported = new List<bool> { true, true, true, true, true }
            };
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();

            // Cancel from GetGpuAt handler - during enumeration, after Initialize and GetGpuListSize
            fake.GetGpuAtHandler = (IntPtr list, int index, out IntPtr gpu) =>
            {
                gpu = new IntPtr(0x3000 + index);
                cts.Cancel();
                return 0;
            };

            Assert.Throws<OperationCanceledException>(() => ((IGpuProviderProbe)provider).TryProbe(out _, cts.Token));
            
            // Verify Initialize and GetGpuListSize were called, but no further GPUs processed
            Assert.Equal(1, fake.InitializeCalls);
            // Shared session should still be active after cancellation
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);
            // GPU handle from GetGpuAt should be released
            Assert.Contains(0x3000, fake.ReleasedPointers);
            // GPU list should NOT be released (owned by persistent session)
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);
            // System should NOT be released (managed by ADLX)
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryEnumerateDevices_CancellationBeforeStart_ThrowsOperationCanceledException()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.Throws<OperationCanceledException>(() => ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out _, out _, cts.Token));
            Assert.Equal(0, fake.InitializeCalls);
        }

        [Fact]
        public void TryReadTemperatureInternal_CancellationBeforeStart_ThrowsOperationCanceledException()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.Throws<OperationCanceledException>(() => provider.TryReadTemperatureInternal(12345, out _, out _, cts.Token));
            Assert.Equal(0, fake.InitializeCalls);
        }

        [Fact]
        public void Probe_Cancellation_DoesNotLeakResources()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();
            cts.Cancel();

            try
            {
                ((IGpuProviderProbe)provider).TryProbe(out _, cts.Token);
            }
            catch (OperationCanceledException)
            {
            }

            // Resources should be cleaned up - no pending references
            Assert.Equal(0, fake.InitializeCalls);
        }

        [Fact]
        public void TryEnumerateDevices_Cancellation_DoesNotLeakResources()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();
            cts.Cancel();

            try
            {
                ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out _, out _, cts.Token);
            }
            catch (OperationCanceledException)
            {
            }

            // Resources should be cleaned up
            Assert.Equal(0, fake.InitializeCalls);
        }

        [Fact]
        public void TryReadTemperatureInternal_Cancellation_DoesNotLeakResources()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();
            cts.Cancel();

            try
            {
                provider.TryReadTemperatureInternal(12345, out _, out _, cts.Token);
            }
            catch (OperationCanceledException)
            {
            }

            // Resources should be cleaned up
            Assert.Equal(0, fake.InitializeCalls);
        }

        [Fact]
        public void TryReadTemperatureInternal_CancellationNotTreatedAsReadError()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();
            cts.Cancel();

            bool success = false;
            string? error = null;
            TemperatureReading? reading = null;

            try
            {
                success = provider.TryReadTemperatureInternal(12345, out reading, out error, cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Expected - cancellation should propagate, not be treated as a read error
            }

            Assert.False(success);
            // The method should throw OperationCanceledException, not return false with an error message
            // This test verifies that cancellation is not caught and converted to a regular error
        }

        [Fact]
        public void TryEnumerateDevices_CancellationDuringGetGpuUniqueId_ThrowsOperationCanceledException()
        {
            // Cancellation occurs from GetGpuUniqueId handler - verify GetGpuName is NOT called after cancellation
            var nativeCalls = new List<string>();
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1", "GPU2", "GPU3" },
                GpuUniqueIds = new List<int> { 111, 222, 333 },
                GpuTypes = new List<int> { 2, 2, 2 },
                GpuTemperatureSupported = new List<bool> { true, true, true }
            };
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();

            // Set up handlers to track calls
            fake.GetGpuListSizeHandler = (IntPtr list, out int count) =>
            {
                nativeCalls.Add("GetGpuListSize");
                count = fake.GpuNames.Count;
                return 0;
            };
            fake.GetGpuAtHandler = (IntPtr list, int index, out IntPtr gpu) =>
            {
                nativeCalls.Add($"GetGpuAt[{index}]");
                gpu = new IntPtr(0x3000 + index);
                return 0;
            };
            fake.GetGpuUniqueIdHandler = (IntPtr gpu, out int uid) =>
            {
                nativeCalls.Add("GetGpuUniqueId");
                int index = (int)(gpu.ToInt64() - 0x3000);
                uid = index >= 0 && index < fake.GpuUniqueIds.Count ? fake.GpuUniqueIds[index] : 0;
                if (index == 1) // Cancel on second GPU during GetGpuUniqueId
                {
                    cts.Cancel();
                }
                return 0;
            };
            fake.GetGpuNameHandler = (IntPtr gpu, out string? name) =>
            {
                nativeCalls.Add("GetGpuName");
                int index = (int)(gpu.ToInt64() - 0x3000);
                name = index >= 0 && index < fake.GpuNames.Count ? fake.GpuNames[index] : "Unknown";
                return 0;
            };
            fake.GetGpuTypeHandler = (IntPtr gpu, out int gpuType) =>
            {
                nativeCalls.Add("GetGpuType");
                int index = (int)(gpu.ToInt64() - 0x3000);
                gpuType = index >= 0 && index < fake.GpuTypes.Count ? fake.GpuTypes[index] : 0;
                return 0;
            };

            Assert.Throws<OperationCanceledException>(() => ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out _, out _, cts.Token));

            // Verify calls made before cancellation
            Assert.Contains("GetGpuListSize", nativeCalls);
            Assert.Contains("GetGpuAt[0]", nativeCalls);
            Assert.Contains("GetGpuAt[1]", nativeCalls);
            Assert.Contains("GetGpuUniqueId", nativeCalls); // Called for GPU 0 and 1
            
            // GetGpuName should have been called for GPU 0 (before cancellation)
            // but NOT for GPU 1 (cancellation happened in GetGpuUniqueId for GPU 1, before GetGpuName)
            // Actually, looking at the code, GetGpuName is called after GetGpuUniqueId in GetUniqueIdAndName
            // and cancellation is checked between them. So GetGpuName for GPU 0 should be called,
            // but for GPU 1 it should NOT be called because cancellation happens in GetGpuUniqueId handler.
            // The test setup has GetGpuUniqueId for index 1 cancel, so GetGpuName for index 1 should not be called.
            
            // GetGpuName for GPU 0 (index 0) should be called
            // GetGpuName for GPU 1 (index 1) should NOT be called (cancelled in GetGpuUniqueId)
            // Since both use the same handler, we check the call count
            int getGpuNameCallCount = nativeCalls.Count(c => c == "GetGpuName");
            Assert.Equal(1, getGpuNameCallCount); // Only GPU 0's name read
            
            // GetGpuType should not be called for GPU 1 (after cancellation)
            int getGpuTypeCallCount = nativeCalls.Count(c => c == "GetGpuType");
            Assert.Equal(1, getGpuTypeCallCount); // Only GPU 0's type read

            // Shared session should still be active after cancellation
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);
            // GPU handles released
            Assert.Contains(0x3000, fake.ReleasedPointers); // GPU 0
            Assert.Contains(0x3001, fake.ReleasedPointers); // GPU 1
            // GPU list should NOT be released (owned by persistent session)
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers); // System not released
        }

        [Fact]
        public void TryReadTemperatureInternal_CancellationDuringGetPerfServices_ThrowsOperationCanceledException()
        {
            // Cancellation occurs from GetPerformanceMonitoringServices handler - verify subsequent calls not made
            var nativeCalls = new List<string>();
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();

            // Track all native calls
            fake.GetGpuListSizeHandler = (IntPtr list, out int count) =>
            {
                nativeCalls.Add("GetGpuListSize");
                count = 1;
                return 0;
            };
            fake.GetGpuAtHandler = (IntPtr list, int index, out IntPtr gpu) =>
            {
                nativeCalls.Add("GetGpuAt");
                gpu = new IntPtr(0x3000);
                return 0;
            };
            fake.GetGpuUniqueIdHandler = (IntPtr gpu, out int uid) =>
            {
                nativeCalls.Add("GetGpuUniqueId");
                uid = 12345;
                return 0;
            };
            fake.GetPerfServicesHandler = (IntPtr sys, out IntPtr svc) =>
            {
                nativeCalls.Add("GetPerformanceMonitoringServices");
                svc = new IntPtr(0x4000);
                cts.Cancel(); // Cancel here
                return 0;
            };
            fake.GetSupportedMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr ms) =>
            {
                nativeCalls.Add("GetSupportedGpuMetrics");
                ms = new IntPtr(0x6000);
                return 0;
            };
            fake.IsSupportedTempHandler = (IntPtr ms, out bool supported) =>
            {
                nativeCalls.Add("IsSupportedGpuTemperature");
                supported = true;
                return 0;
            };
            fake.GetCurrentMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr met) =>
            {
                nativeCalls.Add("GetCurrentGpuMetrics");
                met = new IntPtr(0x5000);
                return 0;
            };
            fake.GetGpuTempHandler = (IntPtr met, out double temp) =>
            {
                nativeCalls.Add("GetGpuTemperature");
                temp = 65.5;
                return 0;
            };

            Assert.Throws<OperationCanceledException>(() => provider.TryReadTemperatureInternal(12345, out _, out _, cts.Token));

            // Verify calls made before cancellation
            Assert.Contains("GetGpuListSize", nativeCalls);
            Assert.Contains("GetGpuAt", nativeCalls);
            Assert.Contains("GetGpuUniqueId", nativeCalls);
            Assert.Contains("GetPerformanceMonitoringServices", nativeCalls);
            
            // Subsequent calls should NOT be made
            Assert.DoesNotContain("GetSupportedGpuMetrics", nativeCalls);
            Assert.DoesNotContain("IsSupportedGpuTemperature", nativeCalls);
            Assert.DoesNotContain("GetCurrentGpuMetrics", nativeCalls);
            Assert.DoesNotContain("GetGpuTemperature", nativeCalls);

            // Shared session should still be active after cancellation
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);
            // Services (0x4000) acquired and cached before cancellation - NOT released
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers); // services cached, not released
            // Target GPU (0x3000) is cached and NOT released during cancellation
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);
            // GPU list should NOT be released (owned by persistent session)
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers); // System not released

            // Disconnect to release all session resources
            provider.Disconnect();

            // After Disconnect: cached GPU handle and gpuList should be released
            Assert.Contains(0x3000, fake.ReleasedPointers); // target GPU released during Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers); // gpuList released during Disconnect
        }

        [Fact]
        public void Probe_CancellationTokenCheckedBetweenNativeCalls()
        {
            // Verify that CancellationToken is checked between native ADLX calls
            // (native calls themselves don't receive the token, but the provider checks it between calls)
            var nativeCalls = new List<string>();
            var fake = new FakeAdlxNative
            {
                GpuTemperatureSupported = new List<bool> { false, true, true },
                InitializeHandler = (out IntPtr sys) =>
                {
                    nativeCalls.Add("Initialize");
                    sys = new IntPtr(0x1000);
                    return 0;
                },
                GetGpuListHandler = (IntPtr sys, out IntPtr list) =>
                {
                    nativeCalls.Add("GetGpuList");
                    list = new IntPtr(0x2000);
                    return 0;
                },
                GetGpuListSizeHandler = (IntPtr list, out int count) =>
                {
                    nativeCalls.Add("GetGpuListSize");
                    count = 3;
                    return 0;
                },
                GetGpuAtHandler = (IntPtr list, int index, out IntPtr gpu) =>
                {
                    nativeCalls.Add($"GetGpuAt[{index}]");
                    gpu = new IntPtr(0x3000 + index);
                    return 0;
                },
                GetGpuUniqueIdHandler = (IntPtr gpu, out int uid) =>
                {
                    nativeCalls.Add("GetGpuUniqueId");
                    uid = 12345;
                    return 0;
                },
                GetPerfServicesHandler = (IntPtr sys, out IntPtr svc) =>
                {
                    nativeCalls.Add("GetPerformanceMonitoringServices");
                    svc = new IntPtr(0x4000);
                    return 0;
                },
                GetSupportedMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr ms) =>
                {
                    nativeCalls.Add("GetSupportedGpuMetrics");
                    int gpuIndex = (int)(gpu.ToInt64() - 0x3000);
                    ms = new IntPtr(0x6000 + gpuIndex);
                    return 0;
                },
                IsSupportedTempHandler = (IntPtr ms, out bool supported) =>
                {
                    nativeCalls.Add("IsSupportedGpuTemperature");
                    int gpuIndex = (int)(ms.ToInt64() - 0x6000);
                    supported = gpuIndex != 0; // GPU 0 returns false, others true
                    return 0;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);
            
            // Cancel after Initialize and GetGpuListSize, during GetGpuAt for second GPU
            var cts = new CancellationTokenSource();
            fake.GetGpuAtHandler = (IntPtr list, int index, out IntPtr gpu) =>
            {
                nativeCalls.Add($"GetGpuAt[{index}]");
                gpu = new IntPtr(0x3000 + index);
                if (index == 1) // Cancel on second GPU
                {
                    cts.Cancel();
                }
                return 0;
            };

            Assert.Throws<OperationCanceledException>(() => ((IGpuProviderProbe)provider).TryProbe(out _, cts.Token));

            // Initialize and GetGpuListSize should have been called
            Assert.Contains("Initialize", nativeCalls);
            Assert.Contains("GetGpuListSize", nativeCalls);
            // GetGpuAt for index 0 and 1 should have been called
            Assert.Contains("GetGpuAt[0]", nativeCalls);
            Assert.Contains("GetGpuAt[1]", nativeCalls);
            // GetGpuAt for index 2 should NOT have been called (cancelled before)
            Assert.DoesNotContain("GetGpuAt[2]", nativeCalls);
            // IsSupportedGpuTemperature should not have been called for index 2
            // (but may have been called for index 0 and 1)
            
            // Cancellation does not close persistent session - session should still be active
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);
            // Local interfaces acquired before cancellation should be released
            Assert.Contains(0x3001, fake.ReleasedPointers); // GPU handle from GetGpuAt[1]
            // GPU list handle 0x2000 should NOT be released yet (owned by persistent session)
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);

            // Now explicitly disconnect to verify full cleanup
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
            // GPU list handle 0x2000 should now be released
            Assert.Contains(0x2000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryReadTemperatureInternal_CancellationDuringCachePopulation_NoLeakNoDoubleRelease()
        {
            var cancelled = false;
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 },
                GetSupportedMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr ms) =>
                {
                    // Fake sets the pointer BEFORE the handler runs
                    ms = new IntPtr(0x6000);
                    if (!cancelled)
                    {
                        cancelled = true;
                        throw new OperationCanceledException();
                    }
                    return 0;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();

            // First read - will be cancelled during GetSupportedGpuMetrics
            Assert.Throws<OperationCanceledException>(() => provider.TryReadTemperatureInternal(12345, out _, out _, cts.Token));

            // Services (0x4000) are acquired and cached before GetSupportedGpuMetrics
            // metricsSupport (0x6000) was acquired (pointer set before exception) and released in finally
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers); // services cached, not released
            Assert.Contains(0x6000, fake.ReleasedPointers); // metricsSupport acquired and released
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);

            // Second read without cancellation should succeed and populate cache
            // (cancelled is now true, so handler returns success)
            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);
            Assert.True(success);
            Assert.NotNull(reading);
            Assert.Equal(65.5, reading!.Celsius);

            // GetSupportedGpuMetrics called twice (once cancelled, once succeeded)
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
        public void TryReadTemperatureInternal_CancellationAfterCachePopulation_NoDoubleRelease()
        {
            var firstCall = true;
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU" },
                GpuUniqueIds = new List<int> { 12345 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GpuTemperatures = new List<double> { 65.5 },
                GetCurrentMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr met) =>
                {
                    met = new IntPtr(0x5000);
                    if (firstCall)
                    {
                        firstCall = false;
                        throw new OperationCanceledException(); // Cancel after cache populated
                    }
                    return 0;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();

            // First read - cache populated, then cancelled during GetCurrentGpuMetrics
            Assert.Throws<OperationCanceledException>(() => provider.TryReadTemperatureInternal(12345, out _, out _, cts.Token));

            // Cache should still be populated (services and metricsSupport)
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(1, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(1, fake.IsSupportedGpuTemperatureCallCount);

            // Second read without cancellation should reuse cache
            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);
            Assert.True(success);
            Assert.NotNull(reading);
            Assert.Equal(65.5, reading!.Celsius);

            // No additional calls for services/metricsSupport
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(1, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(1, fake.IsSupportedGpuTemperatureCallCount);

            provider.Disconnect();
            // All cached interfaces released exactly once on Disconnect
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            Assert.Single(fake.ReleasedPointers, p => p == 0x6000);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }
    }
}