using System;
using System.Threading;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.Providers.Amd;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public partial class AmdAdlxProviderTests
    {
        [Fact]
        public void Implements_IGpuProvider_CanBeUsedAsAggregateInterface()
        {
            var provider = new AmdAdlxProvider(() => new FakeAdlxNative());

            // Should be assignable to IGpuProvider (aggregate interface)
            IGpuProvider aggregateProvider = provider;

            // Should have Id and DisplayName from shared metadata interface
            Assert.Equal("amd-adlx", aggregateProvider.Id);
            Assert.Equal("AMD ADLX", aggregateProvider.DisplayName);

            // Should be able to call Probe (from IGpuProviderProbe)
            var probeResult = ((IGpuProviderProbe)aggregateProvider).TryProbe(out var probeError);
            Assert.True(probeResult);
            Assert.Null(probeError);

            // Should be able to call EnumerateDevices (from IGpuDeviceEnumerator)
            bool success = ((IGpuDeviceEnumerator)aggregateProvider).TryEnumerateDevices(out var devices, out var error);
            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal("amd-adlx:12345", devices[0].Id);
        }

        [Fact]
        public void LazyConnection_ProbeCreatesSession_ReusedByEnumerateAndRead()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            // First operation: Probe (lazy creates session)
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError);
            Assert.True(probeResult);
            Assert.Null(probeError);
            Assert.Equal(1, fake.InitializeCalls);

            // Second operation: EnumerateDevices (reuses session)
            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);
            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(1, fake.InitializeCalls); // No new Initialize

            // Third operation: TryReadTemperature (reuses session)
            success = ((IGpuTemperatureReader)provider).TryReadTemperature("amd-adlx:12345", out var reading, out error);
            Assert.True(success);
            Assert.NotNull(reading);
            Assert.Equal(1, fake.InitializeCalls); // Still no new Initialize
            Assert.Equal(0, fake.TerminateCalls); // Session not terminated
        }

        [Fact]
        public void LazyConnection_EnumerateCreatesSession_ReusedByProbeAndRead()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            // First operation: EnumerateDevices (lazy creates session)
            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);
            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(1, fake.InitializeCalls);

            // Second operation: Probe (reuses session)
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError);
            Assert.True(probeResult);
            Assert.Null(probeError);
            Assert.Equal(1, fake.InitializeCalls);

            // Third operation: TryReadTemperature (reuses session)
            success = ((IGpuTemperatureReader)provider).TryReadTemperature("amd-adlx:12345", out _, out _);
            Assert.True(success);
            Assert.Equal(1, fake.InitializeCalls);
            Assert.Equal(0, fake.TerminateCalls);
        }

        [Fact]
        public void LazyConnection_ReadCreatesSession_ReusedByProbeAndEnumerate()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            // First operation: TryReadTemperature (lazy creates session)
            bool success = ((IGpuTemperatureReader)provider).TryReadTemperature("amd-adlx:12345", out _, out _);
            Assert.True(success);
            Assert.Equal(1, fake.InitializeCalls);

            // Second operation: Probe (reuses session)
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError);
            Assert.True(probeResult);
            Assert.Null(probeError);
            Assert.Equal(1, fake.InitializeCalls);

            // Third operation: EnumerateDevices (reuses session)
            success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);
            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(1, fake.InitializeCalls);
            Assert.Equal(0, fake.TerminateCalls);
        }

        [Fact]
        public void Connect_Explicit_IsIdempotent()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            Assert.True(provider.Connect(out _));
            Assert.True(provider.Connect(out _));
            Assert.Equal(1, fake.InitializeCalls);
        }

        [Fact]
        public void Disconnect_ClosesSession_PendingRetryOnNextOperation()
        {
            // Terminate succeeds, Dispose throws -> retained in _pendingDisposeNative
            var fake = new DisposeThenSucceedsFake
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = new IntPtr(0x1000);
                    return 0;
                },
                TerminateHandler = () => 0,
            };
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // Lazy connect via Probe
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError);
            Assert.True(probeResult);
            Assert.Null(probeError);
            Assert.Equal(1, fake.InitializeCalls);

            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.Equal(1, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed); // Dispose threw, retained

            // Next explicit Connect retries Dispose, succeeds
            var connectResult = provider.Connect(out var error);
            Assert.True(connectResult);
            Assert.Null(error);
            Assert.Equal(1, fake.TerminateCalls);
            Assert.Equal(2, fake.DisposeCallCount);
            Assert.True(fake.IsDisposed);
            Assert.Equal(1, fake2.InitializeCalls);
            Assert.Equal(0, fake2.TerminateCalls);
            Assert.False(fake2.IsDisposed);
            Assert.Equal(2, factoryCallCount);
        }

        [Fact]
        public void Cancellation_DoesNotCloseSharedSession()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            // Lazy connect
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError);
            Assert.True(probeResult);
            Assert.Null(probeError);

            var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.Throws<OperationCanceledException>(() => ((IGpuProviderProbe)provider).TryProbe(out _, cts.Token));

            // Session should still be active
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake.TerminateCalls);

            // Next operation should work
            var result = ((IGpuProviderProbe)provider).TryProbe(out probeError);
            Assert.True(result);
            Assert.Null(probeError);
        }

        [Fact]
        public void Disconnect_NormalClose_ReleasesResourcesOnce()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            // Create persistent session via lazy operation
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError);
            Assert.True(probeResult);
            Assert.Null(probeError);

            // Session is active
            Assert.Equal(1, fake.InitializeCalls);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            // Disconnect: should terminate and dispose
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
            // gpuList (0x2000) released exactly once
            Assert.Single(fake.ReleasedPointers, p => p == 0x2000);
            // System (0x1000) NOT released via Release (managed by ADLX)
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            // Cleanup order: gpuList released before Terminate
            int gpuListReleaseIdx = fake.Events.IndexOf("Release:0x2000");
            int terminateIdx = fake.Events.IndexOf("Terminate");
            Assert.True(gpuListReleaseIdx >= 0, "gpuList should be released");
            Assert.True(terminateIdx >= 0, "Terminate should be called");
            Assert.True(gpuListReleaseIdx < terminateIdx, "gpuList released before Terminate");

            // Second Disconnect is idempotent
            int releaseCount = fake.ReleasedPointers.Count;
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls); // No additional Terminate
            Assert.Single(fake.ReleasedPointers, p => p == 0x2000); // gpuList still released only once
            Assert.Equal(releaseCount, fake.ReleasedPointers.Count); // Total release count unchanged
            // No additional resource releases
        }

        [Fact]
        public void Implements_IGpuProviderLifecycle_CanConnectAndDisconnect()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            // Verify interface implementation
            IGpuProviderLifecycle lifecycle = provider;
            Assert.NotNull(lifecycle);

            // Connect creates session
            Assert.True(lifecycle.Connect(out var error));
            Assert.Null(error);
            Assert.Equal(1, fake.InitializeCalls);

            // Second Connect is idempotent
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(1, fake.InitializeCalls);

            // Disconnect terminates and disposes
            lifecycle.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);

            // Second Disconnect is idempotent
            lifecycle.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);
        }

        [Fact]
        public void Implements_IGpuProviderLifecycle_Disconnect_PreventsAutoReconnectOnProbe()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            IGpuProviderLifecycle lifecycle = provider;

            // Connect
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(1, fake.InitializeCalls);

            // Disconnect
            lifecycle.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);

            // Probe after Disconnect should NOT reinitialize
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError, CancellationToken.None);
            Assert.False(probeResult);
            Assert.Contains("disconnected", probeError, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, fake.InitializeCalls); // No new initialization
        }

        [Fact]
        public void Implements_IGpuProviderLifecycle_Disconnect_PreventsAutoReconnectOnEnumerateDevices()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            IGpuProviderLifecycle lifecycle = provider;

            // Connect
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(1, fake.InitializeCalls);

            // Disconnect
            lifecycle.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);

            // EnumerateDevices after Disconnect should NOT reinitialize
            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error, CancellationToken.None);
            Assert.False(success); // Should fail because disconnected
            Assert.NotNull(error);
            Assert.Contains("disconnected", error, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(devices);
            Assert.Equal(1, fake.InitializeCalls); // No new initialization
        }

        [Fact]
        public void Implements_IGpuProviderLifecycle_Disconnect_PreventsAutoReconnectOnTryReadTemperature()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            IGpuProviderLifecycle lifecycle = provider;

            // Connect
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(1, fake.InitializeCalls);

            // Disconnect
            lifecycle.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);

            // TryReadTemperature after Disconnect should NOT reinitialize
            bool result = provider.TryReadTemperature("amd-adlx:12345", out var reading, out var error, CancellationToken.None);
            Assert.False(result);
            Assert.Contains("disconnected", error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, fake.InitializeCalls); // No new initialization
        }

        [Fact]
        public void Implements_IGpuProviderLifecycle_ConnectAfterDisconnect_Reinitializes()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            IGpuProviderLifecycle lifecycle = provider;

            // Connect
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(1, fake.InitializeCalls);

            // Disconnect
            lifecycle.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);

            // Connect again - should reinitialize
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(2, fake.InitializeCalls);
        }

        [Fact]
        public void Implements_IGpuProviderLifecycle_MultipleConnectWithoutDisconnect_Idempotent()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            IGpuProviderLifecycle lifecycle = provider;

            // First Connect
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(1, fake.InitializeCalls);

            // Second Connect - should be idempotent
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(1, fake.InitializeCalls);

            // Third Connect - should be idempotent
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(1, fake.InitializeCalls);

            // Disconnect
            lifecycle.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);

            // Connect after Disconnect - should reinitialize
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(2, fake.InitializeCalls);
        }

        [Fact]
        public void Implements_IGpuProviderLifecycle_DisconnectBeforeConnect_PreventsAutoReconnectOnProbe()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            IGpuProviderLifecycle lifecycle = provider;

            // Disconnect BEFORE any Connect
            lifecycle.Disconnect();

            // Probe should NOT reinitialize
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError, CancellationToken.None);
            Assert.False(probeResult);
            Assert.Contains("disconnected", probeError, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, fake.InitializeCalls); // No initialization at all
        }

        [Fact]
        public void Implements_IGpuProviderLifecycle_DisconnectBeforeConnect_PreventsAutoReconnectOnEnumerateDevices()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            IGpuProviderLifecycle lifecycle = provider;

            // Disconnect BEFORE any Connect
            lifecycle.Disconnect();

            // EnumerateDevices should NOT reinitialize
            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error, CancellationToken.None);
            Assert.False(success); // Should fail because disconnected
            Assert.NotNull(error);
            Assert.Contains("disconnected", error, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(devices);
            Assert.Equal(0, fake.InitializeCalls); // No initialization at all
        }

        [Fact]
        public void Implements_IGpuProviderLifecycle_DisconnectBeforeConnect_PreventsAutoReconnectOnTryReadTemperature()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            IGpuProviderLifecycle lifecycle = provider;

            // Disconnect BEFORE any Connect
            lifecycle.Disconnect();

            // TryReadTemperature should NOT reinitialize
            bool result = provider.TryReadTemperature("amd-adlx:12345", out var reading, out var error, CancellationToken.None);
            Assert.False(result);
            Assert.Contains("disconnected", error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, fake.InitializeCalls); // No initialization at all
        }

        [Fact]
        public void Implements_IGpuProviderLifecycle_ConnectAfterEarlyDisconnect_Reinitializes()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            IGpuProviderLifecycle lifecycle = provider;

            // Disconnect BEFORE any Connect
            lifecycle.Disconnect();

            // Connect should now work and initialize
            Assert.True(lifecycle.Connect(out _));
            Assert.Equal(1, fake.InitializeCalls);
        }

        [Fact]
        public void Dispose_EndsActiveSession_ReleasesResources()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            // Create active session via lazy operation
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError);
            Assert.True(probeResult);
            Assert.Equal(1, fake.InitializeCalls);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            // Dispose should terminate and dispose the session
            provider.Dispose();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
            Assert.Contains(0x2000, fake.ReleasedPointers); // gpuList released
        }

        [Fact]
        public void Dispose_MultipleCalls_DoesNotRunCleanupAgain()
        {
            var fake = new DisposeSequenceFake();
            var provider = new AmdAdlxProvider(() => fake);

            ((IGpuProviderProbe)provider).TryProbe(out _);
            provider.Dispose();

            int terminateCallsAfterFirst = fake.TerminateCalls;
            int disposeCallCountAfterFirst = fake.DisposeCallCount;
            int releasedCountAfterFirst = fake.ReleasedPointers.Count;

            // Second Dispose should be idempotent
            provider.Dispose();

            Assert.Equal(terminateCallsAfterFirst, fake.TerminateCalls);
            Assert.Equal(disposeCallCountAfterFirst, fake.DisposeCallCount);
            Assert.Equal(releasedCountAfterFirst, fake.ReleasedPointers.Count);
        }

        [Fact]
        public void Dispose_AfterDispose_ConnectFailsWithError()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            ((IGpuProviderProbe)provider).TryProbe(out _);
            provider.Dispose();

            var connectResult = provider.Connect(out var error);
            Assert.False(connectResult);
            Assert.NotNull(error);
            Assert.Contains("disposed", error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, fake.InitializeCalls); // No new initialization
        }

        [Fact]
        public void Disconnect_NormalClose_StillAllowsConnect()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            ((IGpuProviderProbe)provider).TryProbe(out _);
            provider.Disconnect();

            // Disconnect is not terminal - Connect should work
            var connectResult = provider.Connect(out var error);
            Assert.True(connectResult);
            Assert.Null(error);
            Assert.Equal(2, fake.InitializeCalls); // New session created
        }

        [Fact]
        public void Dispose_HandlesPendingCleanup_EvenAfterFailedSessionCleanup()
        {
            // Scenario: Terminate succeeds, Dispose throws -> retained in _pendingCleanup
            // Then final Dispose() should attempt to handle the pending Dispose
            var fake = new DisposeThrowsOnceThenSucceedsFake
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = new IntPtr(0x1000);
                    return 0;
                }
            };
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // Create session
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError);
            Assert.True(probeResult);
            Assert.Equal(1, fake.InitializeCalls);

            // Disconnect: Terminate succeeds, Dispose throws -> retained for retry
            provider.Disconnect();
            Assert.Equal(1, fake.TerminateCalls);
            Assert.Equal(1, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed);

            // Now final Dispose() should retry Dispose and succeed
            provider.Dispose();

            Assert.Equal(1, fake.TerminateCalls); // Terminate not retried
            Assert.Equal(2, fake.DisposeCallCount); // Dispose retried and succeeded
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void Dispose_HandlesPendingCleanup_TerminateFailedThenSucceeded_DisposeThrows()
        {
            // Scenario: Terminate fails on Disconnect, then succeeds on retry, but Dispose throws
            // Final Dispose should handle the pending Dispose
            var fake = new TerminateFailsThenSucceedsThenDisposeThrowsFake
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = new IntPtr(0x1000);
                    return 0;
                }
            };
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // Create session
            var probeResult = ((IGpuProviderProbe)provider).TryProbe(out var probeError);
            Assert.True(probeResult);
            Assert.Equal(1, fake.InitializeCalls);

            // Disconnect: Terminate fails -> retained for retry
            provider.Disconnect();
            Assert.Equal(1, fake.TerminateCalls); // First Terminate call (failed)
            Assert.Equal(0, fake.DisposeCallCount); // Dispose not called because Terminate failed
            Assert.False(fake.IsDisposed);

            // Final Dispose() should retry Terminate (succeeds) then Dispose (throws) -> retains
            provider.Dispose();
            Assert.Equal(2, fake.TerminateCalls); // Terminate retried and succeeded
            Assert.Equal(1, fake.DisposeCallCount); // Dispose retried and threw
            Assert.False(fake.IsDisposed);
        }
    }
}