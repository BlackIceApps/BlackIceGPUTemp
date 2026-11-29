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
        public void Terminate_OrphanObjects_DisposesLibrary()
        {
            var fake = new TerminateFailingFake { TerminateHResult = 0xB };
            var provider = new AmdAdlxProvider(() => fake);

            ((IGpuProviderProbe)provider).TryProbe(out _);

            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
        }

        [Fact]
        public void Terminate_OtherError_RetainsNativeAndDoesNotDispose()
        {
            var fake = new TerminateFailingFake { TerminateHResult = -1 };
            var provider = new AmdAdlxProvider(() => fake);

            ((IGpuProviderProbe)provider).TryProbe(out _);

            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);
        }

        [Fact]
        public void Terminate_Exception_RetainsNativeAndDoesNotDispose()
        {
            var fake = new TerminateFailingFake { ThrowOnTerminate = true };
            var provider = new AmdAdlxProvider(() => fake);

            ((IGpuProviderProbe)provider).TryProbe(out _);

            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);
        }

        [Fact]
        public void NextCall_RetriesTerminate_OnErrorHResult_ReturnsErrorAndDoesNotInit()
        {
            var fake = new TerminateFailingFake { TerminateHResult = unchecked((int)0x80004005) };
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            ((IGpuProviderProbe)provider).TryProbe(out _);

            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation
            Assert.False(fake.IsDisposed);

            // Disconnect triggers Terminate which fails
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Terminate failed, Dispose not called

            // Next Probe should NOT auto-reconnect (explicit disconnect blocks auto-reconnect)
            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result);
            Assert.Contains("disconnected", error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, fake.TerminateCalls); // No retry on Probe
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls);

            // Explicit Connect should retry Terminate
            var connectResult = provider.Connect(out error);
            Assert.False(connectResult); // Retry Terminate still fails
            Assert.Contains("Retry Terminate failed with HRESULT: 0x", error);
            Assert.Equal(2, fake.TerminateCalls); // Retry called
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls);
            Assert.Equal(1, factoryCallCount);
        }

        [Fact]
        public void NextCall_RetriesTerminate_OnException_ReturnsErrorAndDoesNotInit()
        {
            var fake = new TerminateFailingFake { ThrowOnTerminate = true };
            var fake2 = new TerminateFailingFake { ThrowOnTerminate = true };
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            ((IGpuProviderProbe)provider).TryProbe(out _);

            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation
            Assert.False(fake.IsDisposed);

            // Disconnect triggers Terminate which throws
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Terminate threw, Dispose not called

            // Next Probe should NOT auto-reconnect
            var result = ((IGpuProviderProbe)provider).TryProbe(out var error);

            Assert.False(result);
            Assert.Contains("disconnected", error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, fake.TerminateCalls); // No retry on Probe
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls);

            // Explicit Connect should retry Terminate
            var connectResult = provider.Connect(out error);
            Assert.False(connectResult); // Retry Terminate still throws
            Assert.Contains("Retry Terminate failed with HRESULT: 0x", error);
            Assert.Equal(2, fake.TerminateCalls); // Retry called
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls);
            Assert.Equal(1, factoryCallCount);
        }

        [Fact]
        public void RetryTerminate_ThrowsException_RetainsNativeAndDoesNotDispose()
        {
            var fake = new TerminateFailingFake { ThrowOnTerminate = true };
            var fake2 = new FakeAdlxNative();
            var factoryCallCount = 0;
            var provider = new AmdAdlxProvider(() =>
            {
                factoryCallCount++;
                return factoryCallCount == 1 ? fake : fake2;
            });

            ((IGpuProviderProbe)provider).TryProbe(out _);

            Assert.Equal(0, fake.TerminateCalls); // Terminate not called after normal operation
            Assert.False(fake.IsDisposed);

            // Disconnect triggers Terminate which throws
            provider.Disconnect();

            Assert.Equal(1, fake.TerminateCalls);
            Assert.False(fake.IsDisposed); // Terminate threw, Dispose not called

            // Explicit Connect should retry Terminate
            var connectResult = provider.Connect(out var error);
            Assert.False(connectResult); // Retry Terminate still throws
            Assert.Contains("Retry Terminate failed with HRESULT: 0x", error);
            Assert.Equal(2, fake.TerminateCalls); // Retry called
            Assert.False(fake.IsDisposed);
            Assert.Equal(0, fake2.InitializeCalls);
            Assert.Equal(1, factoryCallCount);
        }
    }
}