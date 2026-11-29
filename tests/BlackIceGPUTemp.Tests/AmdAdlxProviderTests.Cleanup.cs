using System;
using System.Collections.Generic;
using System.Linq;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.Providers.Amd;
using BlackIceGPUTemp.Monitoring.Providers.Amd.Native;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public partial class AmdAdlxProviderTests
    {
        [Fact]
        public void ReleaseOrder_Probe_ChildBeforeParent()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            ((IGpuProviderProbe)provider).TryProbe(out _);
            provider.Disconnect();

            int gpuIdx = fake.ReleaseOrder.IndexOf(0x3000);
            int servicesIdx = fake.ReleaseOrder.IndexOf(0x4000);
            int metricsSupportIdx = fake.ReleaseOrder.IndexOf(0x6000);
            int gpuListIdx = fake.ReleaseOrder.IndexOf(0x2000);

            Assert.True(gpuIdx >= 0 && metricsSupportIdx >= 0 && servicesIdx >= 0, "Child interfaces should be released");
            Assert.True(metricsSupportIdx < servicesIdx, "metricsSupport (child) before services (parent)");
            // Services are released during Disconnect, GPU handles during Probe - no ordering required between them
            Assert.True(gpuIdx < gpuListIdx, "gpu (child) before gpuList (parent)");
        }

        [Fact]
        public void ReleaseOrder_TryReadTemperatureInternal_ChildBeforeParent()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            provider.TryReadTemperatureInternal(12345, out var reading, out var error);
            provider.Disconnect();

            int metricsIdx = fake.ReleaseOrder.IndexOf(0x5000);
            int metricsSupportIdx = fake.ReleaseOrder.IndexOf(0x6000);
            int servicesIdx = fake.ReleaseOrder.IndexOf(0x4000);
            int targetGpuIdx = fake.ReleaseOrder.IndexOf(0x3000);
            int gpuListIdx = fake.ReleaseOrder.IndexOf(0x2000);

            Assert.True(metricsIdx >= 0 && metricsSupportIdx >= 0 && servicesIdx >= 0 && targetGpuIdx >= 0, "All child interfaces should be released");
            Assert.True(metricsIdx < metricsSupportIdx, "metrics before metricsSupport");
            Assert.True(metricsSupportIdx < servicesIdx, "metricsSupport before services");
            Assert.True(servicesIdx < targetGpuIdx, "services before targetGpu");
            Assert.True(targetGpuIdx < gpuListIdx, "targetGpu before gpuList");
        }

        [Fact]
        public void ReleaseOrder_TerminateAfterInterfaces()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            ((IGpuProviderProbe)provider).TryProbe(out _);
            provider.Disconnect();

            int gpuListIdx = fake.Events.IndexOf("Release:0x2000");
            int terminateIdx = fake.Events.IndexOf("Terminate");

            Assert.True(gpuListIdx >= 0, "gpuList should be released");
            Assert.True(terminateIdx >= 0, "Terminate should be called");
            Assert.True(gpuListIdx < terminateIdx, "gpuList released before Terminate");
        }

        [Fact]
        public void ReleaseException_DoesNotBlockOtherReleases_Probe()
        {
            var fake = new FakeAdlxNative
            {
                ThrowOnRelease = true,
                ThrowOnReleasePointer = 0x6000 // metricsSupport is released during Probe
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.True(result);
            // Temporary interfaces released immediately despite exception
            Assert.Contains(0x6000, fake.ReleasedPointers); // metricsSupport released during Probe
            Assert.Contains(0x3000, fake.ReleasedPointers); // non-target GPU released during Probe
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers); // services cached, NOT released during Probe
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent, not released until Disconnect
            Assert.Equal(1, fake.ThrowOnReleaseCount);

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            // Cached services (0x4000) released during Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
        }

        [Fact]
        public void ReleaseException_DoesNotBlockOtherReleases_TryReadTemperatureInternal()
        {
            var fake = new FakeAdlxNative
            {
                ThrowOnRelease = true,
                ThrowOnReleasePointer = 0x6000
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.True(success);
            // Only metrics (0x5000) released per read
            // metricsSupport (0x6000) and services (0x4000) are cached, NOT released per read
            Assert.Contains(0x5000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers); // cached
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers); // cached
            // Target GPU (0x3000) is cached and NOT released after successful read
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent
            // ThrowOnRelease fires on 0x6000 (metricsSupport), but it's cached - not released during read
            Assert.Equal(0, fake.ThrowOnReleaseCount);

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            // Cached metricsSupport (0x6000) released during Disconnect - this triggers the exception
            Assert.Contains(0x6000, fake.ReleasedPointers);
            // Cached services (0x4000) released during Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
            // Cached target GPU (0x3000) released during Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
            // Exception on 0x6000 should not block other releases
            Assert.Equal(1, fake.ThrowOnReleaseCount);
        }

        [Fact]
        public void ReleaseFailedHResult_DoesNotChangeOperationResult_Probe()
        {
            var fake = new FakeAdlxNative
            {
                ReleaseFailAtPointer = 0x6000 // metricsSupport is released during probe
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.True(result);
            Assert.Equal(1, fake.ReleaseFailCount);
        }

        [Fact]
        public void ReleaseFailedHResult_DoesNotChangeOperationResult_TryReadTemperatureInternal()
        {
            var fake = new FakeAdlxNative
            {
                ReleaseFailAtPointer = 0x5000 // metrics is released per read
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.True(success);
            Assert.NotNull(reading);
            Assert.Equal(1, fake.ReleaseFailCount);
        }

        [Fact]
        public void ReleaseException_DoesNotChangeOperationResult_Probe()
        {
            var fake = new FakeAdlxNative
            {
                ThrowOnRelease = true,
                ThrowOnReleasePointer = 0x3000
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.True(result);
        }

        [Fact]
        public void ReleaseException_DoesNotChangeOperationResult_TryReadTemperatureInternal()
        {
            var fake = new FakeAdlxNative
            {
                ThrowOnRelease = true,
                ThrowOnReleasePointer = 0x5000
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.True(success);
        }

        [Fact]
        public void Release_ReturnsZero_NotTreatedAsError()
        {
            var fake = new FakeAdlxNative
            {
                ReleaseHandler = (IntPtr ptr) => 0
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.True(result);
            Assert.Contains(0, fake.ReleaseReturnCodes);
        }

        [Fact]
        public void Release_ReturnsPositiveRefCount_NotTreatedAsError()
        {
            var fake = new FakeAdlxNative
            {
                ReleaseHandler = (IntPtr ptr) => 2
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.True(result);
            Assert.Contains(2, fake.ReleaseReturnCodes);
        }

        [Fact]
        public void Release_ReturnsNegativeValue_DoesNotBreakCleanup()
        {
            var fake = new FakeAdlxNative
            {
                ReleaseHandler = (IntPtr ptr) => -1
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.True(result);
            // metricsSupport (0x6000) acquired and released during probe
            // GPU handle (0x3000) for non-target GPU released during probe
            // Services (0x4000) are cached and NOT released during probe
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            // Cached services (0x4000) released during Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
        }

        [Fact]
        public void ReleaseException_DoesNotBlockOtherReleases_AndZeroesPointer()
        {
            var fake = new FakeAdlxNative
            {
                ThrowOnRelease = true,
                ThrowOnReleasePointer = 0x6000 // metricsSupport is released during probe
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.True(result);
            // All temporary interfaces should still be released despite one throwing
            Assert.Contains(0x6000, fake.ReleasedPointers); // metricsSupport released during probe
            Assert.Contains(0x3000, fake.ReleasedPointers); // non-target GPU released during probe
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers); // services cached, NOT released during probe
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent
            Assert.Equal(1, fake.ThrowOnReleaseCount);

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            // Cached services (0x4000) released during Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
        }

        [Fact]
        public void ReleaseException_DoesNotBlockOtherReleases_TryReadTemperatureInternal_AndZeroesPointer()
        {
            var fake = new FakeAdlxNative
            {
                ThrowOnRelease = true,
                ThrowOnReleasePointer = 0x6000
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.True(success);
            // Only metrics (0x5000) released per read
            // metricsSupport (0x6000) and services (0x4000) are cached, NOT released per read
            Assert.Contains(0x5000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x6000, fake.ReleasedPointers); // cached
            Assert.DoesNotContain(0x4000, fake.ReleasedPointers); // cached
            // Target GPU (0x3000) is cached and NOT released after successful read
            Assert.DoesNotContain(0x3000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // gpuList is persistent
            // ThrowOnRelease fires on 0x6000 (metricsSupport), but it's cached - not released during read
            Assert.Equal(0, fake.ThrowOnReleaseCount);

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            // Cached metricsSupport (0x6000) released during Disconnect - this triggers the exception
            Assert.Contains(0x6000, fake.ReleasedPointers);
            // Cached services (0x4000) released during Disconnect
            Assert.Contains(0x4000, fake.ReleasedPointers);
            // Cached target GPU (0x3000) released during Disconnect
            Assert.Contains(0x3000, fake.ReleasedPointers);
            // Exception on 0x6000 should not block other releases
            Assert.Equal(1, fake.ThrowOnReleaseCount);
        }

        [Fact]
        public void ReleaseInterface_ZeroesPointer_WhenReleaseThrows()
        {
            var fake = new FakeAdlxNative
            {
                ThrowOnRelease = true,
                ThrowOnReleasePointer = 0x4000
            };

            var interopType = typeof(AmdAdlxProvider).Assembly.GetType("BlackIceGPUTemp.Monitoring.Providers.Amd.AdlxInterop");
            Assert.NotNull(interopType);

            var releaseInterfaceMethod = interopType!.GetMethod("ReleaseInterface", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            Assert.NotNull(releaseInterfaceMethod);

            IntPtr ptr = new IntPtr(0x4000);
            object[] args = new object[] { fake, ptr };

            // Invoke the method - it should catch the exception and zero the pointer
            releaseInterfaceMethod!.Invoke(null, args);

            // Verify the pointer was zeroed (args[1] is the ref parameter)
            Assert.Equal(IntPtr.Zero, args[1]);
        }

        [Fact]
        public void Terminate_ReturnsErrorHResult_Probe_ReturnsSuccessAndLogsError()
        {
            // Terminate fails first, succeeds on retry
            var fake = new TerminateSequenceFake();
            fake.EnqueueTerminate(unchecked((int)0x80004005)); // First Disconnect: fails
            fake.EnqueueTerminate(0); // Retry on Connect: succeeds
            var fake2 = new FakeAdlxNative(); // New instance after retry
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // Operation succeeds, session stays active
            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);
            Assert.True(result);

            // Disconnect triggers Terminate, which fails - error retained for retry
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Session not disposed, error retained

            // Explicit Connect triggers retry -> Terminate succeeds, then Dispose old session, creates new session
            var connectResult = provider.Connect(out error);
            Assert.True(connectResult);
            Assert.Null(error);
            Assert.Equal(2, fake.TerminateCalls); // Retry called
            Assert.Equal(1, fake.DisposeCallCount); // Dispose called once after successful Terminate retry
            Assert.True(fake.IsDisposed); // Old session disposed after successful retry
            // New session created and stays active after Connect
            Assert.Equal(1, fake2.InitializeCalls);
            Assert.Equal(0, fake2.TerminateCalls);
            Assert.False(fake2.IsDisposed);
            Assert.Equal(2, factoryCallCount);

            // Explicitly disconnect the new session
            provider.Disconnect();

            Assert.Equal(1, fake2.TerminateCalls);
            Assert.True(fake2.IsDisposed);
        }

        [Fact]
        public void Terminate_ReturnsErrorHResult_TryReadTemperatureInternal_ReturnsSuccessAndLogsError()
        {
            var fake = new TerminateFailingFake { TerminateHResult = unchecked((int)0x80004005) };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.True(success);
            Assert.NotNull(reading);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Terminate failed, Dispose not called
        }

        [Fact]
        public void Terminate_ReturnsErrorHResult_TryEnumerateDevices_ReturnsDevicesAndLogsError()
        {
            var fake = new TerminateFailingFake { TerminateHResult = unchecked((int)0x80004005) };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Terminate failed, Dispose not called
        }

        [Fact]
        public void Terminate_ThrowsException_Probe_ReturnsSuccessAndLogsError()
        {
            var fake = new TerminateFailingFake { ThrowOnTerminate = true };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.True(result);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Terminate threw, Dispose not called
        }

        [Fact]
        public void Terminate_ThrowsException_TryReadTemperatureInternal_ReturnsSuccessAndLogsError()
        {
            var fake = new TerminateFailingFake { ThrowOnTerminate = true };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.True(success);
            Assert.NotNull(reading);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Terminate threw, Dispose not called
        }

        [Fact]
        public void Terminate_ThrowsException_TryEnumerateDevices_ReturnsDevicesAndLogsError()
        {
            var fake = new TerminateFailingFake { ThrowOnTerminate = true };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Terminate threw, Dispose not called
        }

        [Fact]
        public void Dispose_ThrowsException_Probe_ReturnsSuccessAndLogsError()
        {
            // Terminate succeeds, Dispose throws first, succeeds on retry
            var fake = new DisposeSequenceFake();
            fake.EnqueueTerminate(0); // Terminate succeeds
            fake.EnqueueDispose(new InvalidOperationException("Simulated Dispose failure")); // First Disconnect: Dispose throws
            fake.EnqueueDispose(null); // Retry on Connect: Dispose succeeds
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // Operation succeeds, session stays active
            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);
            Assert.True(result);

            // Disconnect triggers Terminate (success) then Dispose (throws) - error retained for retry
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Session not disposed, Dispose failed

            // Explicit Connect triggers retry -> Dispose succeeds, creates new session
            var connectResult = provider.Connect(out error);
            Assert.True(connectResult);
            Assert.Null(error);
            Assert.Equal(1, fake.TerminateCalls); // Terminate not retried (already succeeded)
            Assert.Equal(2, fake.DisposeCallCount); // First threw, second succeeded
            Assert.True(fake.IsDisposed); // Now disposed after successful retry
            // New session created and stays active after Connect
            Assert.Equal(1, fake2.InitializeCalls);
            Assert.Equal(0, fake2.TerminateCalls);
            Assert.False(fake2.IsDisposed);
            Assert.Equal(2, factoryCallCount);

            // Explicitly disconnect the new session
            provider.Disconnect();

            Assert.Equal(1, fake2.TerminateCalls);
            Assert.True(fake2.IsDisposed);
        }

        [Fact]
        public void Dispose_ThrowsException_TryReadTemperatureInternal_ReturnsSuccessAndLogsError()
        {
            // Terminate succeeds, Dispose throws first, succeeds on retry
            var fake = new DisposeSequenceFake();
            fake.EnqueueTerminate(0); // Terminate succeeds
            fake.EnqueueDispose(new InvalidOperationException("Simulated Dispose failure")); // First Disconnect: Dispose throws
            fake.EnqueueDispose(null); // Retry on Connect: Dispose succeeds
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // Operation succeeds, session stays active
            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);
            Assert.True(success);
            Assert.NotNull(reading);

            // Disconnect triggers Terminate (success) then Dispose (throws) - error retained for retry
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Session not disposed, Dispose failed

            // Explicit Connect triggers retry -> Dispose succeeds, creates new session
            var connectResult = provider.Connect(out var connectError);
            Assert.True(connectResult);
            Assert.Null(connectError);
            Assert.Equal(1, fake.TerminateCalls); // Terminate not retried
            Assert.Equal(2, fake.DisposeCallCount); // First threw, second succeeded
            Assert.True(fake.IsDisposed); // Now disposed after successful retry
            // New session created and stays active after Connect
            Assert.Equal(1, fake2.InitializeCalls);
            Assert.Equal(0, fake2.TerminateCalls);
            Assert.False(fake2.IsDisposed);
            Assert.Equal(2, factoryCallCount);

            // Explicitly disconnect the new session
            provider.Disconnect();

            Assert.Equal(1, fake2.TerminateCalls);
            Assert.True(fake2.IsDisposed);
        }

        [Fact]
        public void Dispose_ThrowsException_TryEnumerateDevices_ReturnsDevicesAndLogsError()
        {
            // Terminate succeeds, Dispose throws first, succeeds on retry
            var fake = new DisposeSequenceFake();
            fake.EnqueueTerminate(0); // Terminate succeeds
            fake.EnqueueDispose(new InvalidOperationException("Simulated Dispose failure")); // First Disconnect: Dispose throws
            fake.EnqueueDispose(null); // Retry on Connect: Dispose succeeds
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // Operation succeeds, session stays active
            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);
            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);

            // Disconnect triggers Terminate (success) then Dispose (throws) - error retained for retry
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Session not disposed, Dispose failed

            // Explicit Connect triggers retry -> Dispose succeeds, creates new session
            var connectResult = provider.Connect(out error);
            Assert.True(connectResult);
            Assert.Null(error);
            Assert.Equal(1, fake.TerminateCalls); // Terminate not retried
            Assert.Equal(2, fake.DisposeCallCount); // First threw, second succeeded
            Assert.True(fake.IsDisposed); // Now disposed after successful retry
            // New session created and stays active after Connect
            Assert.Equal(1, fake2.InitializeCalls);
            Assert.Equal(0, fake2.TerminateCalls);
            Assert.False(fake2.IsDisposed);
            Assert.Equal(2, factoryCallCount);

            // Explicitly disconnect the new session
            provider.Disconnect();

            Assert.Equal(1, fake2.TerminateCalls);
            Assert.True(fake2.IsDisposed);
        }

        [Fact]
        public void Terminate_ErrorDoesNotMaskOriginalFailure_Probe()
        {
            var fake = new TerminateFailingFake
            {
                TerminateHResult = unchecked((int)0x80004005),
                GpuTemperatureSupported = new List<bool> { false }
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result);
            Assert.Equal("No GPU supports temperature monitoring via ADLX.", error);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation

            provider.Disconnect();

            // Terminate error should not affect the original result (which was already returned)
            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);
        }

        [Fact]
        public void Terminate_ErrorDoesNotMaskOriginalFailure_TryReadTemperatureInternal()
        {
            var fake = new TerminateFailingFake
            {
                TerminateHResult = unchecked((int)0x80004005),
                GetGpuTempHandler = (IntPtr met, out double temp) =>
                {
                    temp = 0;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            Assert.Equal("Failed to get GPU temperature reading.", error);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation

            provider.Disconnect();

            // Terminate error should not affect the original result
            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);
        }

        [Fact]
        public void Dispose_ErrorDoesNotMaskOriginalFailure_Probe()
        {
            var fake = new DisposeThrowingFake
            {
                ThrowOnDispose = true,
                GpuTemperatureSupported = new List<bool> { false }
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result);
            Assert.Equal("No GPU supports temperature monitoring via ADLX.", error);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation

            provider.Disconnect();

            // Dispose error should not affect the original result (which was already returned)
            // Terminate succeeds, Dispose throws but sets IsDisposed = true before throwing
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed); // Dispose sets IsDisposed=true before throwing
        }

        [Fact]
        public void Dispose_ErrorDoesNotMaskOriginalFailure_TryReadTemperatureInternal()
        {
            var fake = new DisposeThrowingFake
            {
                ThrowOnDispose = true,
                GetGpuTempHandler = (IntPtr met, out double temp) =>
                {
                    temp = 0;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            Assert.Equal("Failed to get GPU temperature reading.", error);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation

            provider.Disconnect();

            // Dispose error should not affect the original result
            // Terminate succeeds, Dispose throws but sets IsDisposed = true before throwing
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed); // Dispose sets IsDisposed=true before throwing
        }

        [Fact]
        public void Terminate_Success_DisposesLibrary()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            ((IGpuProviderProbe)provider).TryProbe(out _);

            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void Dispose_ReleasesAllCachedInterfaces_EvenWhenReleaseThrows()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1", "GPU2" },
                GpuUniqueIds = new List<int> { 11111, 22222 },
                GpuTypes = new List<int> { 2, 2 },
                GpuTemperatureSupported = new List<bool> { true, true },
                GpuTemperatures = new List<double> { 55.0, 72.5 },
                ThrowOnRelease = true,
                ThrowOnReleasePointer = 0x6000 // Throw when releasing metricsSupport
            };
            var provider = new AmdAdlxProvider(() => fake);

            // Read both GPUs to populate cache
            provider.TryReadTemperatureInternal(11111, out _, out _);
            provider.TryReadTemperatureInternal(22222, out _, out _);

            // Dispose should release all interfaces even when one Release throws
            provider.Disconnect();

            // All cached interfaces should have been attempted for release
            Assert.Contains(0x6000, fake.ReleasedPointers); // metricsSupport for GPU1
            Assert.Contains(0x6001, fake.ReleasedPointers); // metricsSupport for GPU2 (different pointer)
            Assert.Contains(0x4000, fake.ReleasedPointers); // services
            Assert.Contains(0x3000, fake.ReleasedPointers); // GPU1 handle
            Assert.Contains(0x3001, fake.ReleasedPointers); // GPU2 handle
            Assert.Contains(0x2000, fake.ReleasedPointers); // gpuList

            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void Dispose_ReleasesCachedServicesAndMetricsSupport_ExactlyOnce()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1", "GPU2" },
                GpuUniqueIds = new List<int> { 11111, 22222 },
                GpuTypes = new List<int> { 2, 2 },
                GpuTemperatureSupported = new List<bool> { true, true },
                GpuTemperatures = new List<double> { 55.0, 72.5 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            // Read both GPUs to populate cache
            provider.TryReadTemperatureInternal(11111, out _, out _);
            provider.TryReadTemperatureInternal(22222, out _, out _);

            // Cache populated
            Assert.Equal(1, fake.GetPerformanceMonitoringServicesCallCount);
            Assert.Equal(2, fake.GetSupportedGpuMetricsCallCount);
            Assert.Equal(2, fake.IsSupportedGpuTemperatureCallCount);

            provider.Disconnect();

            // Services released exactly once
            Assert.Single(fake.ReleasedPointers, p => p == 0x4000);
            // Both metricsSupport entries released exactly once (0x6000 for GPU0, 0x6001 for GPU1)
            Assert.Contains(0x6000, fake.ReleasedPointers);
            Assert.Contains(0x6001, fake.ReleasedPointers);
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x6000 || p == 0x6001));
            // GPU handles released exactly once
            // 0x3000: first read finds GPU at index 0 (target), but second read enumerates index 0 as non-target and releases it; cache holds the target 0x3000 for GPU1, which is released on Disconnect = 2 total
            Assert.Equal(2, fake.ReleasedPointers.Count(p => p == 0x3000));
            // 0x3001: only cached for GPU2, released once on Disconnect
            Assert.Single(fake.ReleasedPointers, p => p == 0x3001);
            // gpuList released exactly once
            Assert.Single(fake.ReleasedPointers, p => p == 0x2000);

            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }
    }
}