using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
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
        public void AdlxNative_Terminate_ReturnsZero_IsInitializedBecomesFalse()
        {
            int freeCallCount = 0;
            var native = new AdlxNative(
                new IntPtr(0x1234),
                _ => { freeCallCount++; return true; },
                true,
                () => 0);

            int result = native.Terminate();

            Assert.Equal(0, result);
            native.Dispose();
            Assert.Equal(1, freeCallCount);
            Assert.True(native.IsDisposed);
        }

        [Fact]
        public void AdlxNative_Terminate_ReturnsOrphanObjects_IsInitializedBecomesFalse()
        {
            int freeCallCount = 0;
            var native = new AdlxNative(
                new IntPtr(0x1234),
                _ => { freeCallCount++; return true; },
                true,
                () => 0xB);

            int result = native.Terminate();

            Assert.Equal(0xB, result);
            native.Dispose();
            Assert.Equal(1, freeCallCount);
            Assert.True(native.IsDisposed);
        }

        [Fact]
        public void AdlxNative_Terminate_ReturnsOtherError_IsInitializedRemainsTrue_ThrowsOnDispose()
        {
            int freeCallCount = 0;
            var native = new AdlxNative(
                new IntPtr(0x1234),
                _ => { freeCallCount++; return true; },
                true,
                () => -1);

            int result = native.Terminate();

            Assert.Equal(-1, result);
            Assert.Throws<InvalidOperationException>(() => native.Dispose());
            Assert.Equal(0, freeCallCount);
            Assert.False(native.IsDisposed);
            Assert.Equal(new IntPtr(0x1234), native.LibHandle);
        }

        [Fact]
        public void AdlxNative_Dispose_WhenInitialized_ThrowsInvalidOperationException_DoesNotCallFreeLibrary()
        {
            int freeCallCount = 0;
            var native = new AdlxNative(new IntPtr(0x1234), _ => { freeCallCount++; return true; }, true);

            Assert.Throws<InvalidOperationException>(() => native.Dispose());

            Assert.Equal(0, freeCallCount);
            Assert.False(native.IsDisposed);
            Assert.Equal(new IntPtr(0x1234), native.LibHandle);
        }

        [Fact]
        public void AdlxNative_Dispose_WhenNotInitialized_SuccessfulFree_CallsFreeLibraryOnce()
        {
            int freeCallCount = 0;
            var native = new AdlxNative(new IntPtr(0x1234), _ => { freeCallCount++; return true; }, false);

            native.Dispose();

            Assert.Equal(1, freeCallCount);
            Assert.True(native.IsDisposed);
            Assert.Equal(IntPtr.Zero, native.LibHandle);
        }

        [Fact]
        public void AdlxNative_Dispose_WhenNotInitialized_FailedFree_RetainsHandleAndAllowsRetry()
        {
            int freeCallCount = 0;
            bool freeResult = false;
            var native = new AdlxNative(new IntPtr(0x1234), _ => { freeCallCount++; return freeResult; }, false);

            var ex = Assert.Throws<System.ComponentModel.Win32Exception>(() => native.Dispose());

            Assert.Equal(1, freeCallCount);
            Assert.False(native.IsDisposed);
            Assert.Equal(new IntPtr(0x1234), native.LibHandle);
            Assert.Contains("Failed to free ADLX library", ex.Message);
        }

        [Fact]
        public void AdlxNative_Dispose_WhenNotInitialized_FreeLibraryThrows_RetainsHandleAndState()
        {
            int freeCallCount = 0;
            var native = new AdlxNative(new IntPtr(0x1234), _ => { freeCallCount++; throw new InvalidOperationException("Simulated FreeLibrary failure"); }, false);

            var ex = Assert.Throws<InvalidOperationException>(() => native.Dispose());

            Assert.Equal(1, freeCallCount);
            Assert.False(native.IsDisposed);
            Assert.Equal(new IntPtr(0x1234), native.LibHandle);
            Assert.Equal("Simulated FreeLibrary failure", ex.Message);
        }

        [Fact]
        public void AdlxNative_Finalizer_FreesLibrary_WhenNotInitialized()
        {
            var counter = CreateAdlxNativeForFinalizerTest(false, _ => true);

            // Force GC - finalizer should run and free the library
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.Equal(1, counter.Count);
        }

        [Fact]
        public void AdlxNative_Finalizer_DoesNotFreeLibrary_WhenInitialized()
        {
            var counter = CreateAdlxNativeForFinalizerTest(true, _ => true);

            // Force GC - finalizer should run but NOT free the library
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.Equal(0, counter.Count);
        }

        [Fact]
        public void AdlxNative_Dispose_WhenInitialized_ThrowsInvalidOperationException()
        {
            int freeCallCount = 0;
            var native = new AdlxNative(
                new IntPtr(0x1234),
                _ => { freeCallCount++; return true; },
                true);

            var ex = Assert.Throws<InvalidOperationException>(() => native.Dispose());

            Assert.Contains("ADLX is still initialized", ex.Message);
            Assert.Contains("Terminate", ex.Message);
            Assert.Equal(0, freeCallCount);
            Assert.False(native.IsDisposed);
            Assert.Equal(new IntPtr(0x1234), native.LibHandle);
        }

        [Fact]
        public void AdlxNative_Dispose_WhenInitialized_AfterException_TerminateThenDispose_FreesLibraryOnce()
        {
            int freeCallCount = 0;
            var native = new AdlxNative(
                new IntPtr(0x1234),
                _ => { freeCallCount++; return true; },
                true,
                () => 0);

            // First Dispose throws
            Assert.Throws<InvalidOperationException>(() => native.Dispose());
            Assert.Equal(0, freeCallCount);
            Assert.False(native.IsDisposed);
            Assert.Equal(new IntPtr(0x1234), native.LibHandle);

            // Terminate succeeds
            int terminateResult = native.Terminate();
            Assert.Equal(0, terminateResult);

            // Second Dispose succeeds and frees library
            native.Dispose();
            Assert.Equal(1, freeCallCount);
            Assert.True(native.IsDisposed);
            Assert.Equal(IntPtr.Zero, native.LibHandle);

            // Third Dispose is no-op
            native.Dispose();
            Assert.Equal(1, freeCallCount);
            Assert.True(native.IsDisposed);
        }

        [Fact]
        public void AdlxNative_Dispose_FinalizerPath_WhenInitialized_DoesNotThrow()
        {
            int freeCallCount = 0;
            var native = new AdlxNative(
                new IntPtr(0x1234),
                _ => { freeCallCount++; return true; },
                true);

            // Directly invoke the finalizer path - should not throw
            var disposeMethod = typeof(AdlxNative).GetMethod("Dispose", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.NotNull(disposeMethod);

            disposeMethod!.Invoke(native, new object[] { false });

            // Should not have thrown, should not have freed library, should not be disposed
            Assert.Equal(0, freeCallCount);
            Assert.False(native.IsDisposed);
            Assert.Equal(new IntPtr(0x1234), native.LibHandle);
        }

        [Fact]
        public void AdlxNative_Dispose_SuppressesFinalizer()
        {
            var counter = CreateDisposedAdlxNative();

            // Force GC - finalizer should not run because it was suppressed
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            // FreeLibrary should have been called once by Dispose, not again by finalizer
            Assert.Equal(1, counter.Count);
        }

        [Fact]
        public void AdlxNative_Finalizer_IgnoresFreeLibraryFailure()
        {
            var counter = CreateAdlxNativeForFinalizerTest(false, _ =>
            {
                throw new InvalidOperationException("Simulated FreeLibrary failure in finalizer");
            });

            // Force GC - finalizer should run but not throw
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            // Finalizer should not throw, even though FreeLibrary threw
            Assert.Equal(1, counter.Count);
        }
    }
}