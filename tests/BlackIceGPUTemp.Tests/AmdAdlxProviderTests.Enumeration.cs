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
        public void TryEnumerateDevices_ReturnsValidDevices()
        {
            var fake = new FakeAdlxNative();
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            var device = devices[0];
            Assert.Equal("amd-adlx:12345", device.Id);
            Assert.Equal("AMD Radeon RX 7900 XTX", device.Name);
            Assert.Equal(GpuVendor.Amd, device.Vendor);
            Assert.Equal(GpuKind.Discrete, device.Kind);
        }

        [Fact]
        public void TryEnumerateDevices_GpuKindIntegrated_MapsCorrectly()
        {
            var fake = new FakeAdlxNative
            {
                GpuTypes = new List<int> { 1 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(GpuKind.Integrated, devices[0].Kind);
        }

        [Fact]
        public void TryEnumerateDevices_GpuKindDiscrete_MapsCorrectly()
        {
            var fake = new FakeAdlxNative
            {
                GpuTypes = new List<int> { 2 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(GpuKind.Discrete, devices[0].Kind);
        }

        [Fact]
        public void TryEnumerateDevices_GpuKindUnknown_MapsCorrectly()
        {
            var fake = new FakeAdlxNative
            {
                GpuTypes = new List<int> { 0 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(GpuKind.Unknown, devices[0].Kind);
        }

        [Fact]
        public void TryEnumerateDevices_GpuTypeReadError_DefaultsToUnknown()
        {
            var fake = new FakeAdlxNative
            {
                GetGpuTypeHandler = (IntPtr gpu, out int gpuType) =>
                {
                    gpuType = 0;
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(GpuKind.Unknown, devices[0].Kind);
        }

        [Fact]
        public void TryEnumerateDevices_GpuTypeUnknownValue_DefaultsToUnknown()
        {
            var fake = new FakeAdlxNative
            {
                GpuTypes = new List<int> { 99 }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(GpuKind.Unknown, devices[0].Kind);
        }

        [Fact]
        public void TryEnumerateDevices_GpuTypeReadThrowsException_DefaultsToUnknown()
        {
            var fake = new FakeAdlxNative
            {
                GetGpuTypeHandler = (IntPtr gpu, out int gpuType) =>
                {
                    gpuType = 0;
                    throw new InvalidOperationException("Simulated GetGpuType failure");
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
            Assert.Equal(GpuKind.Unknown, devices[0].Kind);
        }

        [Fact]
        public void TryEnumerateDevices_MultipleGpus_DifferentTypes()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "Integrated GPU", "Discrete GPU" },
                GpuUniqueIds = new List<int> { 11111, 22222 },
                GpuTypes = new List<int> { 1, 2 },
                GpuTemperatureSupported = new List<bool> { true, true }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Equal(2, devices.Count);
            Assert.Equal(GpuKind.Integrated, devices[0].Kind);
            Assert.Equal(GpuKind.Discrete, devices[1].Kind);
        }

        [Fact]
        public void TryEnumerateDevices_WhenInitializeFailsWithNullSystem_ReleasesNothing()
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

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Empty(devices);
            Assert.Equal(1, fake.InitializeCalls);
            Assert.Equal(0, fake.ReleaseCalls);
        }

        [Fact]
        public void TryEnumerateDevices_WhenInitializeFailsWithNonZeroSystem_ZeroesSystem()
        {
            var fake = new FakeAdlxNative
            {
                InitializeHandler = (out IntPtr sys) =>
                {
                    sys = new IntPtr(0x1000);
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Empty(devices);
            Assert.Equal(1, fake.InitializeCalls);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryEnumerateDevices_WhenGpuListFails_ReleasesGpuList()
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

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Empty(devices);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
        }

        [Fact]
        public void EnumerateDevices_WhenGetGpuAtReturnsErrorWithNonZeroPointer_ReleasesGpuPointerOnce()
        {
            var fake = new FakeAdlxNative
            {
                GetGpuAtHandler = (IntPtr gpuList, int index, out IntPtr gpu) =>
                {
                    gpu = new IntPtr(0x3000);
                    return -1;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Failed to get GPU at index 0", error);
            Assert.Contains("-1", error);
            Assert.Empty(devices);

            Assert.Contains(0x3000, fake.ReleasedPointers);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);

            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);

            provider.Disconnect();

            Assert.Contains(0x2000, fake.ReleasedPointers);
            Assert.Equal(1, fake.TerminateCalls);
            Assert.True(fake.IsDisposed);
            Assert.Single(fake.ReleasedPointers, p => p == 0x3000);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryEnumerateDevices_WhenGpuListSizeFails_ReleasesGpuList()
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

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Empty(devices);
            // Temporary interfaces released immediately, gpuList (0x2000) is persistent session resource
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers); // Not released until Disconnect

            provider.Disconnect();

            // gpuList released on Disconnect
            Assert.Contains(0x2000, fake.ReleasedPointers);
            Assert.DoesNotContain(0x1000, fake.ReleasedPointers);
        }

        [Fact]
        public void TryEnumerateDevices_ReleaseFailureDoesNotMaskOriginalResult()
        {
            var fake = new FakeAdlxNative
            {
                ReleaseHandler = (IntPtr ptr) => -1
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Single(devices);
        }

        [Fact]
        public void TryEnumerateDevices_NoTemperatureSupported_ReturnsEmptyWithSuccess()
        {
            // When no GPU supports temperature monitoring, enumeration succeeds but returns empty list
            var fake = new FakeAdlxNative
            {
                GpuTemperatureSupported = new List<bool> { false }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success);
            Assert.Null(error);
            Assert.Empty(devices);
        }

        [Fact]
        public void TryEnumerateDevices_AdlxError_GetGpuListSizeFails_ReturnsFalseWithError()
        {
            var fake = new FakeAdlxNative
            {
                GetGpuListSizeHandler = (IntPtr list, out int count) =>
                {
                    count = 0;
                    return -1; // ADLX error code
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Failed to get GPU list size", error);
            Assert.Contains("-1", error);
            Assert.Empty(devices);
        }

        [Fact]
        public void TryEnumerateDevices_AdlxError_GetGpuAtFails_ReturnsFalseWithError()
        {
            // GetGpuAt fails for first GPU - enumeration should fail completely
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1", "GPU2" },
                GpuUniqueIds = new List<int> { 111, 222 },
                GpuTypes = new List<int> { 2, 2 },
                GpuTemperatureSupported = new List<bool> { true, true },
                GetGpuAtHandler = (IntPtr list, int index, out IntPtr gpu) =>
                {
                    gpu = IntPtr.Zero;
                    return -1; // Fail first GPU
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Failed to get GPU at index 0", error);
            Assert.Contains("-1", error);
            Assert.Empty(devices);
        }

        [Fact]
        public void TryEnumerateDevices_AdlxError_GetGpuUniqueIdFails_ReturnsFalseWithError()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1" },
                GpuUniqueIds = new List<int> { 111 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GetGpuUniqueIdHandler = (IntPtr gpu, out int uid) =>
                {
                    uid = 0;
                    return -1; // Fail to get unique ID
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Failed to get unique ID or name for GPU at index 0", error);
            Assert.Contains("-1", error);
            Assert.Empty(devices);
        }

        [Fact]
        public void TryEnumerateDevices_AdlxError_GetGpuNameFails_ReturnsFalseWithError()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1" },
                GpuUniqueIds = new List<int> { 111 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GetGpuNameHandler = (IntPtr gpu, out string? name) =>
                {
                    name = null;
                    return -1; // Fail to get name
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Failed to get unique ID or name for GPU at index 0", error);
            Assert.Contains("-1", error);
            Assert.Empty(devices);
        }

        [Fact]
        public void TryEnumerateDevices_AdlxError_IsTemperatureSupportedFails_ReturnsFalseWithError()
        {
            // API error during IsTemperatureSupported should fail enumeration
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1" },
                GpuUniqueIds = new List<int> { 111 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { true },
                GetSupportedMetricsHandler = (IntPtr svc, IntPtr gpu, out IntPtr ms) =>
                {
                    ms = IntPtr.Zero;
                    return -1; // API error getting supported metrics
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Failed to check temperature support for GPU at index 0", error);
            Assert.Contains("-1", error);
            Assert.Empty(devices);
        }

        [Fact]
        public void TryEnumerateDevices_GpuWithoutTemperatureSupport_ReturnsEmptyListWithSuccess()
        {
            // When GPU doesn't support temperature (valid result, not error), enumeration succeeds with empty list
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1" },
                GpuUniqueIds = new List<int> { 111 },
                GpuTypes = new List<int> { 2 },
                GpuTemperatureSupported = new List<bool> { false } // Not supported, not an error
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.True(success); // Enumeration succeeded
            Assert.Null(error);
            Assert.Empty(devices); // But no devices support temperature
        }

        [Fact]
        public void TryEnumerateDevices_ErrorAfterSuccessfulGpu_ReturnsEmptyList()
        {
            // First GPU succeeds, second GPU fails - should return empty list, not partial
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1", "GPU2" },
                GpuUniqueIds = new List<int> { 111, 222 },
                GpuTypes = new List<int> { 2, 2 },
                GpuTemperatureSupported = new List<bool> { true, true },
                GetGpuAtHandler = (IntPtr list, int index, out IntPtr gpu) =>
                {
                    gpu = new IntPtr(0x3000 + index);
                    if (index == 1)
                    {
                        return -1; // Second GPU fails
                    }
                    return 0;
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Failed to get GPU at index 1", error);
            Assert.Empty(devices); // Must be empty, not partial
        }

        [Fact]
        public void TryEnumerateDevices_ExceptionDuringEnumeration_ReturnsFalseWithError()
        {
            var fake = new FakeAdlxNative
            {
                GetGpuListSizeHandler = (IntPtr list, out int count) =>
                {
                    count = 1;
                    throw new InvalidOperationException("Simulated ADLX exception");
                }
            };
            var provider = new AmdAdlxProvider(() => fake);

            bool success = ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var error);

            Assert.False(success);
            Assert.NotNull(error);
            Assert.Contains("Exception during GPU enumeration", error);
            Assert.Contains("InvalidOperationException", error);
            Assert.Empty(devices);
        }

        [Fact]
        public void TryEnumerateDevices_CancellationDuringEnumeration_ThrowsOperationCanceledException()
        {
            var fake = new FakeAdlxNative
            {
                GpuNames = new List<string> { "GPU1", "GPU2", "GPU3" },
                GpuUniqueIds = new List<int> { 111, 222, 333 },
                GpuTypes = new List<int> { 2, 2, 2 },
                GpuTemperatureSupported = new List<bool> { true, true, true }
            };
            var provider = new AmdAdlxProvider(() => fake);
            var cts = new CancellationTokenSource();

            // Cancel on second GPU during GetGpuAt
            fake.GetGpuAtHandler = (IntPtr list, int index, out IntPtr gpu) =>
            {
                gpu = new IntPtr(0x3000 + index);
                if (index == 1)
                {
                    cts.Cancel();
                }
                return 0;
            };

            Assert.Throws<OperationCanceledException>(() => ((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out _, out _, cts.Token));

            // Shared session should still be active after cancellation
            Assert.Equal(0, fake.TerminateCalls);
            Assert.False(fake.IsDisposed);
            // GPU handles acquired before cancellation should be released
            Assert.Contains(0x3000, fake.ReleasedPointers); // GPU 0
            Assert.Contains(0x3001, fake.ReleasedPointers); // GPU 1
            // GPU list should NOT be released (owned by persistent session)
            Assert.DoesNotContain(0x2000, fake.ReleasedPointers);
        }
    }
}