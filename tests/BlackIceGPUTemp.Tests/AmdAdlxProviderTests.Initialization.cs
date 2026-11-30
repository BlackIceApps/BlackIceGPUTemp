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
        public void FactoryThrowsException_Probe_ReturnsError()
        {
            var provider = new AmdAdlxProvider(() => throw new InvalidOperationException("Factory failed"));

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result);
            Assert.Contains("Factory failed", error);
        }

        [Fact]
        public void InitializeThrowsException_Probe_ReturnsError()
        {
            var fake = new FakeAdlxNative
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
                    throw new InvalidOperationException("Initialize failed");
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result);
            Assert.Contains("Initialize failed", error);
        }

        [Fact]
        public void InitializeThrowsException_TryEnumerateDevices_ReturnsError()
        {
            var fake = new FakeAdlxNative
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
                    throw new InvalidOperationException("Initialize failed");
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Initialize failed", error);
            Assert.Empty(devices);
        }

        [Fact]
        public void InitializeThrowsException_TryReadTemperatureInternal_ReturnsError()
        {
            var fake = new FakeAdlxNative
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
                    throw new InvalidOperationException("Initialize failed");
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = provider.TryReadTemperatureInternal(12345, out var reading, out var error);

            Assert.False(success);
            Assert.Contains("Initialize failed", error);
        }

        [Fact]
        public void Initialize_ReturnsNonZero_ReturnsErrorCode()
        {
            var fake = new FakeAdlxNative
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = new IntPtr(0x1000);
                    return -5;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.Contains("Result code: -5", error);
        }

        [Fact]
        public void Initialize_ZeroWithNullSystem_GetGpuListNotCalled()
        {
            var fake = new FakeAdlxNative
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
                    return 0;
                },
                GetGpuListHandler = (IntPtr sys, out IntPtr list) =>
                {
                    list = IntPtr.Zero;
                    throw new InvalidOperationException("GetGpuList should not be called");
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result);
            Assert.Equal("ADLX initialization succeeded but returned a null system interface.", error);
        }

        [Fact]
        public void Initialize_ZeroWithNullSystem_TerminateFailure_RetainsNative()
        {
            var fake = new TerminateFailingFake 
            { 
                ThrowOnTerminate = true,
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
                    return 0;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result);
            Assert.Equal(1, fake.TerminateCalls); // Terminate called during CleanupRef after failed init
            Assert.False(fake.IsDisposed);
            Assert.Equal("ADLX initialization succeeded but returned a null system interface.", error);

            // Disconnect triggers Terminate which throws
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls); // No active session, Disconnect does nothing
            Assert.False(fake.IsDisposed); // Terminate threw, Dispose not called

            // Next Probe should NOT auto-reconnect
            var result2 = ((IGpuProviderProbe)provider).TryProbe(out error);

            Assert.False(result2);
            Assert.Contains("disconnected", error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, fake.TerminateCalls); // No retry on Probe
            Assert.False(fake.IsDisposed);

            // Explicit Connect should retry Terminate
            var connectResult = provider.Connect(out error);
            Assert.False(connectResult); // Retry Terminate still throws
            Assert.Contains("Retry Terminate failed with HRESULT: 0x", error);
            Assert.Equal(2, fake.TerminateCalls); // Retry called
            Assert.False(fake.IsDisposed);
        }

        [Fact]
        public void Initialize_ZeroWithNullSystem_TerminateErrorHResult_RetainsNative()
        {
            var fake = new TerminateFailingFake 
            { 
                TerminateHResult = -1,
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
                    return 0;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result);
            Assert.Equal(1, fake.TerminateCalls); // Terminate called during CleanupRef after failed init
            Assert.False(fake.IsDisposed);
            Assert.Equal("ADLX initialization succeeded but returned a null system interface.", error);

            // Disconnect triggers Terminate which fails with error HRESULT
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls); // No active session, Disconnect does nothing
            Assert.False(fake.IsDisposed); // Terminate failed, Dispose not called

            // Next Probe should NOT auto-reconnect
            var result2 = ((IGpuProviderProbe)provider).TryProbe(out error);

            Assert.False(result2);
            Assert.Contains("disconnected", error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, fake.TerminateCalls); // No retry on Probe
            Assert.False(fake.IsDisposed);

            // Explicit Connect should retry Terminate
            var connectResult = provider.Connect(out error);
            Assert.False(connectResult); // Retry Terminate still fails
            Assert.Contains("Retry Terminate failed with HRESULT: 0x", error);
            Assert.Equal(2, fake.TerminateCalls); // Retry called
            Assert.False(fake.IsDisposed);
        }

        [Fact]
        public void Initialize_ZeroWithNullSystem_TerminateSuccess_AllowsNewInit()
        {
            var fake = new FakeAdlxNative
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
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

            var result1 = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result1);
            Assert.Equal(1, fake.TerminateCalls); // Terminate called during CleanupRef after failed init
            Assert.True(fake.IsDisposed); // CleanupRef succeeded completely
            Assert.Equal("ADLX initialization succeeded but returned a null system interface.", error);

            // Disconnect - no active session, does nothing
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);

            // Explicit Connect creates new session
            var connectResult = provider.Connect(out error);
            Assert.True(connectResult);
            Assert.Null(error);
            Assert.Equal(1, fake2.InitializeCalls); // New session created
            Assert.Equal(0, fake2.TerminateCalls); // New session not terminated yet
            Assert.False(fake2.IsDisposed); // New session stays active
            Assert.Equal(2, factoryCallCount);

            // Explicitly disconnect the new session
            provider.Disconnect();

            Assert.Equal(1, fake2.TerminateCalls);
            Assert.True(fake2.IsDisposed);
        }

        [Fact]
        public void PendingDispose_RetryDispose_Succeeds_ClearsReferencesAndAllowsNewInit()
        {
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

            // First call: monitoring succeeds, Terminate succeeds, Dispose throws -> retained in _pendingDisposeNative
            var result1 = ((IGpuProviderProbe)provider).TryProbe(out var error);
            Assert.True(result1);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation
            Assert.Equal(0, fake.DisposeCallCount); // Dispose not called after normal operation
            Assert.False(fake.IsDisposed);

            // Disconnect triggers Terminate (success) then Dispose (throws)
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.Equal(1, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed); // Dispose threw, retained

            // Explicit Connect retries Dispose (succeeds), creates new session
            var connectResult = provider.Connect(out error);
            Assert.True(connectResult);
            Assert.Null(error);
            Assert.Equal(1, fake.TerminateCalls); // Terminate not retried
            Assert.Equal(2, fake.DisposeCallCount); // Dispose retried and succeeded
            Assert.True(fake.IsDisposed);
            Assert.Equal(1, fake2.InitializeCalls); // New session created
            Assert.Equal(0, fake2.TerminateCalls); // New session not terminated yet
            Assert.False(fake2.IsDisposed); // New session stays active
            Assert.Equal(2, factoryCallCount);

            // Explicitly disconnect the new session
            provider.Disconnect();

            Assert.Equal(1, fake2.TerminateCalls);
            Assert.True(fake2.IsDisposed);
        }

        [Fact]
        public void PendingDispose_RetryDispose_Fails_RetainsReferencesAndDoesNotInitNew()
        {
            var fake = new DisposeFailsAndRetainsFake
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

            // First call: monitoring succeeds, Terminate succeeds, Dispose throws -> retained in _pendingDisposeNative
            var result1 = ((IGpuProviderProbe)provider).TryProbe(out var error);
            Assert.True(result1);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation
            Assert.Equal(0, fake.DisposeCallCount); // Dispose not called after normal operation
            Assert.False(fake.IsDisposed);

            // Disconnect triggers Terminate (success) then Dispose (throws)
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.Equal(1, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed); // Dispose threw, retained

            // Explicit Connect retries Dispose (still fails)
            var connectResult = provider.Connect(out error);
            Assert.False(connectResult);
            Assert.NotNull(error);
            Assert.Equal(1, fake.TerminateCalls); // Terminate not retried
            Assert.Equal(2, fake.DisposeCallCount); // Dispose retried and threw again
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls); // New session NOT created
            Assert.Equal(1, factoryCallCount);

            // Second Connect attempt - Dispose throws again
            connectResult = provider.Connect(out error);
            Assert.False(connectResult);
            Assert.NotNull(error);
            Assert.Equal(1, fake.TerminateCalls);
            Assert.Equal(3, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls);
            Assert.Equal(1, factoryCallCount);
        }

        // Regression tests for Initialize failure with Dispose behavior

        [Fact]
        public void Initialize_Fails_DisposeSucceeds_NoPendingCleanup()
        {
            // Arrange: Fake where Initialize fails but Dispose succeeds
            var fake = new FakeAdlxNative
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
                    return -1; // Failure
                }
            };

            // Act: Create session directly
            var result = AdlxSession.Create(() => fake);

            // Assert: Error is set, session is null, cleanup result has no pending dispose
            Assert.Null(result.Session);
            Assert.NotNull(result.Error);
            Assert.Contains("Result code: -1", result.Error);
            Assert.Null(result.CleanupResult.PendingDisposeNative);
            Assert.Null(result.CleanupResult.PendingDisposeDisposable);
            Assert.Null(result.CleanupResult.PendingNative);
            Assert.Null(result.CleanupResult.PendingDisposable);

            // Verify Dispose was called and succeeded (no exception thrown)
            Assert.True(fake.IsDisposed);
            Assert.Equal(0, fake.TerminateCalls); // Initialize failed, so Terminate not called
        }

        [Fact]
        public void Initialize_Fails_DisposeThrows_PendingCleanupContainsObjects()
        {
            // Arrange: Fake where Initialize fails AND Dispose throws
            var fake = new DisposeFailsAndRetainsFake
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
                    return -1; // Failure
                }
            };

            // Act: Create session directly
            var result = AdlxSession.Create(() => fake);

            // Assert: Error is set, session is null, cleanup result HAS pending dispose
            Assert.Null(result.Session);
            Assert.NotNull(result.Error);
            Assert.Contains("Result code: -1", result.Error);
            
            // PendingDisposeNative and PendingDisposeDisposable should be set
            Assert.NotNull(result.CleanupResult.PendingDisposeNative);
            Assert.NotNull(result.CleanupResult.PendingDisposeDisposable);
            Assert.Same(fake, result.CleanupResult.PendingDisposeNative);
            Assert.Same(fake, result.CleanupResult.PendingDisposeDisposable);
            
            // PendingNative and PendingDisposable should be null (not Terminate pending)
            Assert.Null(result.CleanupResult.PendingNative);
            Assert.Null(result.CleanupResult.PendingDisposable);

            // Verify Dispose was called but threw (not marked as disposed)
            Assert.Equal(1, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake.TerminateCalls); // Initialize failed, so Terminate not called
        }
    }
}