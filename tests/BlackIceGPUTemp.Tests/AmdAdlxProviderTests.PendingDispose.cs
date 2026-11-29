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
        public void RetryTerminate_FailsThenSucceedsButDisposeThrows_RetainsReferencesAndRetriesDisposeOnNextCall()
        {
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

            // First operation creates session, monitoring succeeds
            var result1 = ((IGpuProviderProbe)provider).TryProbe(out var error);
            Assert.True(result1);
            Assert.Equal(1, fake.InitializeCalls);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.Equal(0, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed);

            // Disconnect triggers Terminate (fails) -> PendingNative set, Dispose NOT called yet
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls); // First Terminate call (failed)
            Assert.Equal(0, fake.DisposeCallCount); // Dispose not called because Terminate failed
            Assert.False(fake.IsDisposed);

            // First Connect retries Terminate (succeeds), retries Dispose (throws) -> Connect fails
            var connectResult = provider.Connect(out error);
            Assert.False(connectResult); // Cleanup incomplete, Connect fails
            Assert.NotNull(error);
            Assert.Equal(2, fake.TerminateCalls); // Terminate retried and succeeded
            Assert.Equal(1, fake.DisposeCallCount); // Dispose retried and threw
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls); // New session NOT created yet
            Assert.Equal(1, factoryCallCount);

            // Second Connect retries Dispose (succeeds), creates new session
            connectResult = provider.Connect(out error);
            Assert.True(connectResult);
            Assert.Null(error);
            Assert.Equal(2, fake.TerminateCalls); // Terminate not retried again
            Assert.Equal(2, fake.DisposeCallCount); // Dispose retried and succeeded
            Assert.True(fake.IsDisposed);
            Assert.Equal(1, fake2.InitializeCalls); // New session created
            Assert.Equal(0, fake2.TerminateCalls); // New session not terminated yet
            Assert.False(fake2.IsDisposed);
            Assert.Equal(2, factoryCallCount);

            // Explicitly disconnect the new session
            provider.Disconnect();

            Assert.Equal(1, fake2.TerminateCalls);
            Assert.True(fake2.IsDisposed);
        }

        [Fact]
        public void RetryTerminate_FailsThenSucceedsButDisposeThrowsTwice_RetainsReferencesAndDoesNotInitNew()
        {
            var fake = new TerminateFailsThenSucceedsThenDisposeThrowsTwiceFake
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

            // First operation creates session, monitoring succeeds
            var result1 = ((IGpuProviderProbe)provider).TryProbe(out var error);
            Assert.True(result1);
            Assert.Equal(1, fake.InitializeCalls);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.Equal(0, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed);

            // Disconnect triggers Terminate (fails) -> PendingNative set, Dispose NOT called yet
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls); // First Terminate call (failed)
            Assert.Equal(0, fake.DisposeCallCount); // Dispose not called because Terminate failed
            Assert.False(fake.IsDisposed);

            // First Connect retries Terminate (succeeds), retries Dispose (throws) -> Connect fails
            var connectResult = provider.Connect(out error);
            Assert.False(connectResult); // Cleanup incomplete, Connect fails
            Assert.NotNull(error);
            Assert.Equal(2, fake.TerminateCalls); // Terminate retried and succeeded
            Assert.Equal(1, fake.DisposeCallCount); // Dispose retried and threw
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls); // New session NOT created
            Assert.Equal(1, factoryCallCount);

            // Second Connect attempt - Dispose throws again
            connectResult = provider.Connect(out error);
            Assert.False(connectResult);
            Assert.NotNull(error);
            Assert.Equal(2, fake.TerminateCalls); // Terminate not retried (already succeeded)
            Assert.Equal(2, fake.DisposeCallCount); // Dispose retried and threw again
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls);
            Assert.Equal(1, factoryCallCount);
        }

        [Fact]
        public void Initialize_ReturnsErrorCode_ThenDisposeThrows_RetainsReferencesAndRetriesOnNextCall()
        {
            var fake = new DisposeThrowsOnceThenSucceedsFake
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = new IntPtr(0x1000);
                    return -5;
                }
            };
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // First operation: Initialize fails, Dispose throws (Terminate not called since Initialize failed)
            var result1 = ((IGpuProviderProbe)provider).TryProbe(out var error);
            Assert.False(result1);
            Assert.Equal(1, fake.DisposeCallCount); // Dispose called to clean up failed init
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called when Initialize fails

            // Explicit Connect retries Dispose (succeeds), creates new session
            var connectResult = provider.Connect(out error);
            Assert.True(connectResult);
            Assert.Null(error);
            Assert.Equal(2, fake.DisposeCallCount); // Dispose retried and succeeded
            Assert.True(fake.IsDisposed);
            Assert.Equal(1, fake2.InitializeCalls); // New session created
            Assert.Equal(0, fake2.TerminateCalls); // New session NOT terminated after Connect (stays active)
            Assert.False(fake2.IsDisposed); // New session stays active
            Assert.Equal(2, factoryCallCount);

            // Explicitly disconnect the new session
            provider.Disconnect();

            Assert.Equal(1, fake2.TerminateCalls);
            Assert.True(fake2.IsDisposed);
        }

        [Fact]
        public void Initialize_ThrowsException_ThenDisposeThrows_RetainsReferencesAndRetriesOnNextCall()
        {
            var fake = new DisposeThrowsOnceThenSucceedsFake
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = IntPtr.Zero;
                    throw new InvalidOperationException("Initialize failed");
                }
            };
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // First operation: Initialize throws, Dispose throws (Terminate not called since Initialize failed)
            var result1 = ((IGpuProviderProbe)provider).TryProbe(out var error);
            Assert.False(result1);
            Assert.Contains("Initialize failed", error);
            Assert.Equal(1, fake.DisposeCallCount); // Dispose called to clean up failed init
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called when Initialize fails

            // Explicit Connect retries Dispose (succeeds), creates new session
            var connectResult = provider.Connect(out error);
            Assert.True(connectResult);
            Assert.Null(error);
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
        public void SessionCreation_NotInitialized_DisposeThrows_RetainsReferencesAndRetriesOnNextCall()
        {
            var fake = new DisposeThrowsOnceThenSucceedsFake
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = new IntPtr(0x1000);
                    return -5;
                }
            };
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // First operation: Initialize fails with error code, Dispose throws (Terminate not called since not initialized)
            var result1 = ((IGpuProviderProbe)provider).TryProbe(out var error);
            Assert.False(result1);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.Equal(1, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed);

            // Explicit Connect retries Dispose (succeeds), creates new session
            var connectResult = provider.Connect(out error);
            Assert.True(connectResult);
            Assert.Null(error);
            Assert.Equal(0, fake.TerminateCalls); // Terminate not called since not initialized
            Assert.Equal(2, fake.DisposeCallCount);
            Assert.True(fake.IsDisposed);
            Assert.Equal(1, fake2.InitializeCalls);
            Assert.Equal(0, fake2.TerminateCalls); // New session not terminated yet
            Assert.False(fake2.IsDisposed); // New session stays active
            Assert.Equal(2, factoryCallCount);

            // Explicitly disconnect the new session
            provider.Disconnect();

            Assert.Equal(1, fake2.TerminateCalls);
            Assert.True(fake2.IsDisposed);
        }

        [Fact]
        public void SessionCreation_NotInitialized_DisposeThrowsTwice_RetainsReferencesAndDoesNotInitNew()
        {
            var fake = new DisposeFailsAndRetainsFake
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = new IntPtr(0x1000);
                    return -5;
                }
            };
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            // First operation: Initialize fails with error code, Dispose throws
            var result1 = ((IGpuProviderProbe)provider).TryProbe(out var error);
            Assert.False(result1);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.Equal(1, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed);

            // Explicit Connect retries Dispose (throws again)
            var connectResult = provider.Connect(out error);
            Assert.False(connectResult);
            Assert.NotNull(error);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.Equal(2, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls); // New session NOT created
            Assert.Equal(1, factoryCallCount);

            // Second Connect attempt - Dispose throws again
            connectResult = provider.Connect(out error);
            Assert.False(connectResult);
            Assert.NotNull(error);
            Assert.Equal(0, fake.TerminateCalls);
            Assert.Equal(3, fake.DisposeCallCount);
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls);
            Assert.Equal(1, factoryCallCount);
        }
    }
}