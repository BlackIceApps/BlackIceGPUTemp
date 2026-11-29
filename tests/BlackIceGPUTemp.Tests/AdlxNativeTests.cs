using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BlackIceGPUTemp.Monitoring.Providers.Amd.Native;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public class AdlxNativeTests : IDisposable
    {
        private readonly List<IntPtr> _allocatedHandles = new();
        private readonly List<Delegate> _keptDelegates = new();
        private readonly List<AdlxNative> _createdNatives = new();

        private static readonly Type _adlxNativeType = typeof(AdlxNative);
        private static readonly Type _getGPUsDelegateType = _adlxNativeType.GetNestedType("GetGPUsDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _sizeDelegateType = _adlxNativeType.GetNestedType("SizeDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _atGpuListDelegateType = _adlxNativeType.GetNestedType("AtGpuListDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _gpuNameDelegateType = _adlxNativeType.GetNestedType("GpuNameDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _gpuUniqueIdDelegateType = _adlxNativeType.GetNestedType("GpuUniqueIdDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _gpuTypeDelegateType = _adlxNativeType.GetNestedType("GpuTypeDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _getPerfServicesDelegateType = _adlxNativeType.GetNestedType("GetPerfServicesDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _getCurrentMetricsDelegateType = _adlxNativeType.GetNestedType("GetCurrentMetricsDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _getSupportedMetricsDelegateType = _adlxNativeType.GetNestedType("GetSupportedMetricsDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _isSupportedTempDelegateType = _adlxNativeType.GetNestedType("IsSupportedTempDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _gpuTempDelegateType = _adlxNativeType.GetNestedType("GpuTempDelegate", BindingFlags.NonPublic)!;
        private static readonly Type _releaseDelegateType = _adlxNativeType.GetNestedType("ReleaseDelegate", BindingFlags.NonPublic)!;

        private AdlxNative CreateTestNative(bool isInitialized, AdlxNative.ADLXTerminateDelegate? terminate = null)
        {
            var native = new AdlxNative(new IntPtr(1), _ => true, isInitialized, terminate ?? (() => 0));
            _createdNatives.Add(native);
            return native;
        }

        [Fact]
        public void Release_AfterTerminate_ThrowsInvalidOperationException()
        {
            bool terminated = false;
            var native = CreateTestNative(true, () =>
            {
                terminated = true;
                return 0;
            });

            native.Terminate();
            Assert.True(terminated);

            var ex = Assert.Throws<InvalidOperationException>(() => native.Release(new IntPtr(0x1234)));
            Assert.Contains("not initialized", ex.Message);
        }

        [Fact]
        public void Release_WhenNotInitialized_ThrowsInvalidOperationException()
        {
            var native = CreateTestNative(false);

            var ex = Assert.Throws<InvalidOperationException>(() => native.Release(new IntPtr(0x1234)));
            Assert.Contains("not initialized", ex.Message);
        }

        [Fact]
        public void Release_IntPtrZero_ReturnsZero_WhenInitialized()
        {
            var native = CreateTestNative(true);

            int result = native.Release(IntPtr.Zero);
            Assert.Equal(0, result);
        }

        [Fact]
        public void Dispose_WhenFreeLibraryThrows_DoesNotMaskOriginalException()
        {
            bool freeLibraryCalled = false;

            Func<IntPtr, bool> failingFreeLibrary = _ =>
            {
                freeLibraryCalled = true;
                throw new InvalidOperationException("FreeLibrary failed");
            };

            var native = new AdlxNative(new IntPtr(1), failingFreeLibrary, false);

            var ex = Assert.Throws<InvalidOperationException>(() => native.Dispose());
            Assert.Equal("FreeLibrary failed", ex.Message);
            Assert.True(freeLibraryCalled);
        }

        [Fact]
        public void Dispose_WhenFreeLibraryReturnsFalse_ThrowsWin32Exception()
        {
            var native = new AdlxNative(new IntPtr(1), _ => false, false);

            var ex = Assert.Throws<System.ComponentModel.Win32Exception>(() => native.Dispose());
            Assert.Contains("Failed to free ADLX library", ex.Message);
        }

        [Fact]
        public void Dispose_WhenFreeLibrarySucceeds_SetsLibHandleToZero()
        {
            var native = new AdlxNative(new IntPtr(1), _ => true, false);

            native.Dispose();

            Assert.Equal(IntPtr.Zero, native.LibHandle);
        }

        [Fact]
        public void Dispose_WhenDisposedTwice_DoesNotThrow()
        {
            var native = new AdlxNative(new IntPtr(1), _ => true, false);

            native.Dispose();
            native.Dispose();
        }

        [Fact]
        public void Dispose_WhenTerminateNotCalled_ThrowsInvalidOperationException()
        {
            var native = new AdlxNative(IntPtr.Zero, _ => true, true);

            var ex = Assert.Throws<InvalidOperationException>(() => native.Dispose());
            Assert.Contains("still initialized", ex.Message);
        }

        [Fact]
        public void Initialize_WhenNotLoaded_ThrowsInvalidOperationException()
        {
            var native = CreateTestNative(false);

            var ex = Assert.Throws<InvalidOperationException>(() => native.Initialize(out _));
            Assert.Contains("not loaded", ex.Message);
        }

        [Fact]
        public void Terminate_WhenNotInitialized_ThrowsInvalidOperationException()
        {
            var native = CreateTestNative(false, () => 0);

            var ex = Assert.Throws<InvalidOperationException>(() => native.Terminate());
            Assert.Contains("not initialized", ex.Message);
        }

        [Fact]
        public void GetGpuList_VtableDispatch_InvokesCorrectFunction()
        {
            var native = CreateTestNative(true);

            IntPtr gpuListVtable = Marshal.AllocHGlobal(10 * IntPtr.Size);
            _allocatedHandles.Add(gpuListVtable);

            IntPtr gpuListInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(gpuListInstance);
            Marshal.WriteIntPtr(gpuListInstance, gpuListVtable);

            IntPtr gpuListResult = new IntPtr(0xABCD);
            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            IntPtr capturedOut = IntPtr.Zero;

            var testDelegate = CreateDelegate(_getGPUsDelegateType, nameof(GetGpuList_Callback), gpuListResult, () => called = true, p => capturedThis = p, p => capturedOut = p);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(gpuListVtable, 1 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuList(gpuListInstance, out IntPtr outGpuList);

            Assert.True(called);
            Assert.Equal(gpuListInstance, capturedThis);
            Assert.Equal(gpuListResult, capturedOut);
            Assert.Equal(gpuListResult, outGpuList);
            Assert.Equal(0, result);
        }

        [Fact]
        public void GetGpuListSize_VtableDispatch_InvokesCorrectFunction()
        {
            var native = CreateTestNative(true);
            IntPtr gpuListInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(gpuListInstance);

            IntPtr vtable = Marshal.AllocHGlobal(5 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(gpuListInstance, vtable);

            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            uint expectedCount = 3u;

            var testDelegate = CreateDelegate(_sizeDelegateType, nameof(GetGpuListSize_Callback), expectedCount, () => called = true, p => capturedThis = p);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 3 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuListSize(gpuListInstance, out int count);

            Assert.True(called);
            Assert.Equal(gpuListInstance, capturedThis);
            Assert.Equal((int)expectedCount, count);
            Assert.Equal(0, result);
        }

        [Fact]
        public void GetGpuAt_VtableDispatch_InvokesCorrectFunction()
        {
            var native = CreateTestNative(true);
            IntPtr gpuListInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(gpuListInstance);

            IntPtr vtable = Marshal.AllocHGlobal(12 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(gpuListInstance, vtable);

            IntPtr gpuResult = new IntPtr(0x1234);
            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            int capturedIndex = -1;
            IntPtr capturedOut = IntPtr.Zero;

            var testDelegate = CreateDelegate(_atGpuListDelegateType, nameof(GetGpuAt_Callback), gpuResult, () => called = true, p => capturedThis = p, i => capturedIndex = i, p => capturedOut = p);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 11 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuAt(gpuListInstance, 2, out IntPtr outGpu);

            Assert.True(called);
            Assert.Equal(gpuListInstance, capturedThis);
            Assert.Equal(2, capturedIndex);
            Assert.Equal(gpuResult, capturedOut);
            Assert.Equal(gpuResult, outGpu);
            Assert.Equal(0, result);
        }

        [Fact]
        public void GetGpuName_VtableDispatch_InvokesCorrectFunction_AndConvertsAnsiString()
        {
            var native = CreateTestNative(true);
            IntPtr gpuInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(gpuInstance);

            IntPtr vtable = Marshal.AllocHGlobal(8 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(gpuInstance, vtable);

            string expectedName = "Radeon RX 6800 XT";
            IntPtr ansiPtr = Marshal.StringToHGlobalAnsi(expectedName);
            _allocatedHandles.Add(ansiPtr);

            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            IntPtr capturedOut = IntPtr.Zero;

            var testDelegate = CreateDelegate(_gpuNameDelegateType, nameof(GetGpuName_Callback), ansiPtr, () => called = true, p => capturedThis = p, p => capturedOut = p);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 7 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuName(gpuInstance, out string? name);

            Assert.True(called);
            Assert.Equal(gpuInstance, capturedThis);
            Assert.Equal(ansiPtr, capturedOut);
            Assert.Equal(expectedName, name);
            Assert.Equal(0, result);
        }

        [Fact]
        public void GetGpuUniqueId_VtableDispatch_InvokesCorrectFunction()
        {
            var native = CreateTestNative(true);
            IntPtr gpuInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(gpuInstance);

            IntPtr vtable = Marshal.AllocHGlobal(19 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(gpuInstance, vtable);

            int expectedId = 42;
            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            int capturedOut = -1;

            var testDelegate = CreateDelegate(_gpuUniqueIdDelegateType, nameof(GetGpuUniqueId_Callback), expectedId, () => called = true, p => capturedThis = p, i => capturedOut = i);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 18 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuUniqueId(gpuInstance, out int uniqueId);

            Assert.True(called);
            Assert.Equal(gpuInstance, capturedThis);
            Assert.Equal(expectedId, capturedOut);
            Assert.Equal(expectedId, uniqueId);
            Assert.Equal(0, result);
        }

        [Fact]
        public void GetGpuType_VtableDispatch_InvokesCorrectFunction()
        {
            var native = CreateTestNative(true);
            IntPtr gpuInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(gpuInstance);

            IntPtr vtable = Marshal.AllocHGlobal(6 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(gpuInstance, vtable);

            int expectedType = 2;
            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            int capturedOut = -1;

            var testDelegate = CreateDelegate(_gpuTypeDelegateType, nameof(GetGpuType_Callback), expectedType, () => called = true, p => capturedThis = p, i => capturedOut = i);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 5 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuType(gpuInstance, out int gpuType);

            Assert.True(called);
            Assert.Equal(gpuInstance, capturedThis);
            Assert.Equal(expectedType, capturedOut);
            Assert.Equal(expectedType, gpuType);
            Assert.Equal(0, result);
        }

        [Fact]
        public void GetPerformanceMonitoringServices_VtableDispatch_InvokesCorrectFunction()
        {
            var native = CreateTestNative(true);
            IntPtr systemInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(systemInstance);

            IntPtr vtable = Marshal.AllocHGlobal(10 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(systemInstance, vtable);

            IntPtr servicesResult = new IntPtr(0x5678);
            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            IntPtr capturedOut = IntPtr.Zero;

            var testDelegate = CreateDelegate(_getPerfServicesDelegateType, nameof(GetPerfServices_Callback), servicesResult, () => called = true, p => capturedThis = p, p => capturedOut = p);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 9 * IntPtr.Size, delegatePtr);

            int result = native.GetPerformanceMonitoringServices(systemInstance, out IntPtr services);

            Assert.True(called);
            Assert.Equal(systemInstance, capturedThis);
            Assert.Equal(servicesResult, capturedOut);
            Assert.Equal(servicesResult, services);
            Assert.Equal(0, result);
        }

        [Fact]
        public void GetCurrentGpuMetrics_VtableDispatch_InvokesCorrectFunction()
        {
            var native = CreateTestNative(true);
            IntPtr servicesInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(servicesInstance);
            IntPtr gpuInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(gpuInstance);

            IntPtr vtable = Marshal.AllocHGlobal(19 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(servicesInstance, vtable);

            IntPtr metricsResult = new IntPtr(0x9ABC);
            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            IntPtr capturedGpu = IntPtr.Zero;
            IntPtr capturedOut = IntPtr.Zero;

            var testDelegate = CreateDelegate(_getCurrentMetricsDelegateType, nameof(GetCurrentMetrics_Callback), metricsResult, () => called = true, p => capturedThis = p, p => capturedGpu = p, p => capturedOut = p);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 18 * IntPtr.Size, delegatePtr);

            int result = native.GetCurrentGpuMetrics(servicesInstance, gpuInstance, out IntPtr metrics);

            Assert.True(called);
            Assert.Equal(servicesInstance, capturedThis);
            Assert.Equal(gpuInstance, capturedGpu);
            Assert.Equal(metricsResult, capturedOut);
            Assert.Equal(metricsResult, metrics);
            Assert.Equal(0, result);
        }

        [Fact]
        public void GetSupportedGpuMetrics_VtableDispatch_InvokesCorrectFunction()
        {
            var native = CreateTestNative(true);
            IntPtr servicesInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(servicesInstance);
            IntPtr gpuInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(gpuInstance);

            IntPtr vtable = Marshal.AllocHGlobal(22 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(servicesInstance, vtable);

            IntPtr metricsSupportResult = new IntPtr(0xDEF0);
            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            IntPtr capturedGpu = IntPtr.Zero;
            IntPtr capturedOut = IntPtr.Zero;

            var testDelegate = CreateDelegate(_getSupportedMetricsDelegateType, nameof(GetSupportedMetrics_Callback), metricsSupportResult, () => called = true, p => capturedThis = p, p => capturedGpu = p, p => capturedOut = p);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 21 * IntPtr.Size, delegatePtr);

            int result = native.GetSupportedGpuMetrics(servicesInstance, gpuInstance, out IntPtr metricsSupport);

            Assert.True(called);
            Assert.Equal(servicesInstance, capturedThis);
            Assert.Equal(gpuInstance, capturedGpu);
            Assert.Equal(metricsSupportResult, capturedOut);
            Assert.Equal(metricsSupportResult, metricsSupport);
            Assert.Equal(0, result);
        }

        [Fact]
        public void IsSupportedGpuTemperature_VtableDispatch_InvokesCorrectFunction_AndConvertsByteToBool()
        {
            var native = CreateTestNative(true);
            IntPtr metricsSupportInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(metricsSupportInstance);

            IntPtr vtable = Marshal.AllocHGlobal(7 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(metricsSupportInstance, vtable);

            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            byte capturedOut = 0;

            var testDelegate = CreateDelegate(_isSupportedTempDelegateType, nameof(IsSupportedTemp_Callback), (byte)1, () => called = true, p => capturedThis = p, b => capturedOut = b);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 6 * IntPtr.Size, delegatePtr);

            int result = native.IsSupportedGpuTemperature(metricsSupportInstance, out bool supported);

            Assert.True(called);
            Assert.Equal(metricsSupportInstance, capturedThis);
            Assert.Equal((byte)1, capturedOut);
            Assert.True(supported);
            Assert.Equal(0, result);
        }

        [Fact]
        public void GetGpuTemperature_VtableDispatch_InvokesCorrectFunction_AndReturnsDouble()
        {
            var native = CreateTestNative(true);
            IntPtr metricsInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(metricsInstance);

            IntPtr vtable = Marshal.AllocHGlobal(8 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(metricsInstance, vtable);

            double expectedTemp = 67.5;
            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            double capturedOut = 0;

            var testDelegate = CreateDelegate(_gpuTempDelegateType, nameof(GetGpuTemp_Callback), expectedTemp, () => called = true, p => capturedThis = p, d => capturedOut = d);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 7 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuTemperature(metricsInstance, out double celsius);

            Assert.True(called);
            Assert.Equal(metricsInstance, capturedThis);
            Assert.Equal(expectedTemp, capturedOut);
            Assert.Equal(expectedTemp, celsius);
            Assert.Equal(0, result);
        }

        [Fact]
        public void Release_VtableDispatch_InvokesCorrectFunction()
        {
            var native = CreateTestNative(true);
            IntPtr interfaceInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(interfaceInstance);

            IntPtr vtable = Marshal.AllocHGlobal(2 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(interfaceInstance, vtable);

            int expectedRefCount = 3;
            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;

            var testDelegate = CreateDelegate(_releaseDelegateType, nameof(Release_Callback), expectedRefCount, () => called = true, p => capturedThis = p);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 1 * IntPtr.Size, delegatePtr);

            int result = native.Release(interfaceInstance);

            Assert.True(called);
            Assert.Equal(interfaceInstance, capturedThis);
            Assert.Equal(expectedRefCount, result);
        }

        [Fact]
        public void GetGpuList_NonZeroResult_IsPropagated()
        {
            var native = CreateTestNative(true);

            IntPtr gpuListVtable = Marshal.AllocHGlobal(10 * IntPtr.Size);
            _allocatedHandles.Add(gpuListVtable);

            IntPtr gpuListInstance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(gpuListInstance);
            Marshal.WriteIntPtr(gpuListInstance, gpuListVtable);

            bool called = false;
            IntPtr capturedThis = IntPtr.Zero;
            IntPtr capturedOut = IntPtr.Zero;
            int expectedError = 0x1234;

            var testDelegate = CreateDelegate(_getGPUsDelegateType, nameof(GetGpuList_ErrorCallback), IntPtr.Zero, expectedError, () => called = true, p => capturedThis = p, p => capturedOut = p);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(gpuListVtable, 1 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuList(gpuListInstance, out IntPtr outGpuList);

            Assert.True(called);
            Assert.Equal(gpuListInstance, capturedThis);
            Assert.Equal(IntPtr.Zero, capturedOut);
            Assert.Equal(IntPtr.Zero, outGpuList);
            Assert.Equal(expectedError, result);
        }

        [Fact]
        public void Terminate_NonZeroResult_IsPropagated_AndKeepsInitializedState()
        {
            int callCount = 0;
            var native = CreateTestNative(true, () =>
            {
                callCount++;
                return callCount == 1 ? 0x1234 : 0;
            });

            int firstResult = native.Terminate();
            Assert.Equal(0x1234, firstResult);

            int secondResult = native.Terminate();
            Assert.Equal(0, secondResult);
        }

        [Fact]
        public void Terminate_OrphanObjectsResult_ClearsInitializedState()
        {
            var native = CreateTestNative(true, () => 0xB);

            int result = native.Terminate();
            Assert.Equal(0xB, result);

            var ex = Assert.Throws<InvalidOperationException>(() => native.Terminate());
            Assert.Contains("not initialized", ex.Message);
        }

        [Fact]
        public void GetVtableDelegate_ZeroInstancePointer_ThrowsArgumentException()
        {
            var native = CreateTestNative(true);
            var method = native.GetType()
                .GetMethod("GetVtableDelegate", BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(_releaseDelegateType);

            var ex = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, new object[] { IntPtr.Zero, GetVtableIndexValue(1) }));
            var innerEx = ex.InnerException;
            Assert.NotNull(innerEx);
            Assert.IsType<ArgumentException>(innerEx);
        }

        [Fact]
        public void GetVtableDelegate_ZeroVtablePointer_ThrowsInvalidOperationException()
        {
            var native = CreateTestNative(true);
            IntPtr instance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(instance);
            Marshal.WriteIntPtr(instance, IntPtr.Zero);

            var method = native.GetType()
                .GetMethod("GetVtableDelegate", BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(_releaseDelegateType);

            var ex = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, new object[] { instance, GetVtableIndexValue(1) }));
            var innerEx = ex.InnerException;
            Assert.NotNull(innerEx);
            Assert.IsType<InvalidOperationException>(innerEx);
            Assert.Contains("Vtable pointer is zero", innerEx.Message);
        }

        [Fact]
        public void GetVtableDelegate_ZeroMethodPointer_ThrowsInvalidOperationException()
        {
            var native = CreateTestNative(true);
            IntPtr instance = Marshal.AllocHGlobal(IntPtr.Size);
            _allocatedHandles.Add(instance);

            IntPtr vtable = Marshal.AllocHGlobal(2 * IntPtr.Size);
            _allocatedHandles.Add(vtable);
            Marshal.WriteIntPtr(instance, vtable);
            Marshal.WriteIntPtr(vtable, 1 * IntPtr.Size, IntPtr.Zero);

            var method = native.GetType()
                .GetMethod("GetVtableDelegate", BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(_releaseDelegateType);

            var ex = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, new object[] { instance, GetVtableIndexValue(1) }));
            var innerEx = ex.InnerException;
            Assert.NotNull(innerEx);
            Assert.IsType<InvalidOperationException>(innerEx);
            Assert.Contains("Vtable method pointer at index 1", innerEx.Message);
        }

        [Fact]
        public void AllVtableDelegates_HaveStdCallCallingConvention()
        {
            var type = typeof(AdlxNative);
            var nestedTypes = type.GetNestedTypes(BindingFlags.NonPublic);

            var delegateTypes = nestedTypes.Where(t => t.IsSubclassOf(typeof(Delegate))).ToList();

            Assert.NotEmpty(delegateTypes);

            foreach (var delegateType in delegateTypes)
            {
                string name = delegateType.Name;
                if (name.StartsWith("ADLXInitialize") || name.StartsWith("ADLXTerminate"))
                {
                    continue;
                }

                var attrs = delegateType.GetCustomAttributes(typeof(UnmanagedFunctionPointerAttribute), false);
                Assert.Single(attrs);

                var attr = (UnmanagedFunctionPointerAttribute)attrs[0];
                Assert.Equal(CallingConvention.StdCall, attr.CallingConvention);
            }
        }

        [Fact]
        public void ADLXInitializeAndTerminateDelegates_HaveCdeclCallingConvention()
        {
            var type = typeof(AdlxNative);
            var nestedTypes = type.GetNestedTypes(BindingFlags.NonPublic);

            var initDelegate = nestedTypes.FirstOrDefault(t => t.Name.StartsWith("ADLXInitialize"));
            var termDelegate = nestedTypes.FirstOrDefault(t => t.Name.StartsWith("ADLXTerminate"));

            Assert.NotNull(initDelegate);
            Assert.NotNull(termDelegate);

            var initAttrs = initDelegate!.GetCustomAttributes(typeof(UnmanagedFunctionPointerAttribute), false);
            var termAttrs = termDelegate!.GetCustomAttributes(typeof(UnmanagedFunctionPointerAttribute), false);

            Assert.Single(initAttrs);
            Assert.Single(termAttrs);

            var initAttr = (UnmanagedFunctionPointerAttribute)initAttrs[0];
            var termAttr = (UnmanagedFunctionPointerAttribute)termAttrs[0];

            Assert.Equal(CallingConvention.Cdecl, initAttr.CallingConvention);
            Assert.Equal(CallingConvention.Cdecl, termAttr.CallingConvention);
        }

        public void Dispose()
        {
            var cleanupExceptions = new List<Exception>();

            foreach (var native in _createdNatives)
            {
                if (native.IsDisposed)
                {
                    continue;
                }

                try
                {
                    native.Terminate();
                }
                catch (InvalidOperationException)
                {
                }
                catch (Exception ex)
                {
                    cleanupExceptions.Add(ex);
                }

                try
                {
                    native.Dispose();
                }
                catch (Exception ex)
                {
                    cleanupExceptions.Add(ex);
                }
            }
            _createdNatives.Clear();

            foreach (var handle in _allocatedHandles)
            {
                if (handle == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    Marshal.FreeHGlobal(handle);
                }
                catch (Exception ex)
                {
                    cleanupExceptions.Add(ex);
                }
            }
            _allocatedHandles.Clear();
            _keptDelegates.Clear();

            if (cleanupExceptions.Count > 0)
            {
                throw new AggregateException("Errors occurred during ADLX test fixture cleanup.", cleanupExceptions);
            }
        }

        private static object GetVtableIndexValue(int index)
        {
            var type = typeof(AdlxNative).GetNestedType("AdlxVtableIndex", BindingFlags.NonPublic);
            return Enum.ToObject(type!, index);
        }

        private Delegate CreateDelegate(Type delegateType, string methodName, params object[] capturedValues)
        {
            var method = GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)!;
            return Delegate.CreateDelegate(delegateType, this, method, true);
        }

        private int GetGpuList_Callback(IntPtr pThis, out IntPtr ppGPUList, IntPtr resultValue, Action onCalled, Action<IntPtr> captureThis, Action<IntPtr> captureOut)
        {
            onCalled();
            captureThis(pThis);
            ppGPUList = resultValue;
            captureOut(ppGPUList);
            return 0;
        }

        private int GetGpuList_ErrorCallback(IntPtr pThis, out IntPtr ppGPUList, IntPtr resultValue, int errorCode, Action onCalled, Action<IntPtr> captureThis, Action<IntPtr> captureOut)
        {
            onCalled();
            captureThis(pThis);
            ppGPUList = resultValue;
            captureOut(ppGPUList);
            return errorCode;
        }

        private uint GetGpuListSize_Callback(IntPtr pThis, uint resultValue, Action onCalled, Action<IntPtr> captureThis)
        {
            onCalled();
            captureThis(pThis);
            return resultValue;
        }

        private int GetGpuAt_Callback(IntPtr pThis, int location, out IntPtr ppGPU, IntPtr resultValue, Action onCalled, Action<IntPtr> captureThis, Action<int> captureIndex, Action<IntPtr> captureOut)
        {
            onCalled();
            captureThis(pThis);
            captureIndex(location);
            ppGPU = resultValue;
            captureOut(ppGPU);
            return 0;
        }

        private int GetGpuName_Callback(IntPtr pThis, out IntPtr ppName, IntPtr resultValue, Action onCalled, Action<IntPtr> captureThis, Action<IntPtr> captureOut)
        {
            onCalled();
            captureThis(pThis);
            ppName = resultValue;
            captureOut(ppName);
            return 0;
        }

        private int GetGpuUniqueId_Callback(IntPtr pThis, out int pUniqueId, int resultValue, Action onCalled, Action<IntPtr> captureThis, Action<int> captureOut)
        {
            onCalled();
            captureThis(pThis);
            pUniqueId = resultValue;
            captureOut(pUniqueId);
            return 0;
        }

        private int GetGpuType_Callback(IntPtr pThis, out int pGpuType, int resultValue, Action onCalled, Action<IntPtr> captureThis, Action<int> captureOut)
        {
            onCalled();
            captureThis(pThis);
            pGpuType = resultValue;
            captureOut(pGpuType);
            return 0;
        }

        private int GetPerfServices_Callback(IntPtr pThis, out IntPtr ppPerfMonitoringServices, IntPtr resultValue, Action onCalled, Action<IntPtr> captureThis, Action<IntPtr> captureOut)
        {
            onCalled();
            captureThis(pThis);
            ppPerfMonitoringServices = resultValue;
            captureOut(ppPerfMonitoringServices);
            return 0;
        }

        private int GetCurrentMetrics_Callback(IntPtr pThis, IntPtr pGPU, out IntPtr ppGPUMetrics, IntPtr resultValue, Action onCalled, Action<IntPtr> captureThis, Action<IntPtr> captureGpu, Action<IntPtr> captureOut)
        {
            onCalled();
            captureThis(pThis);
            captureGpu(pGPU);
            ppGPUMetrics = resultValue;
            captureOut(ppGPUMetrics);
            return 0;
        }

        private int GetSupportedMetrics_Callback(IntPtr pThis, IntPtr pGPU, out IntPtr ppGPUMetricsSupport, IntPtr resultValue, Action onCalled, Action<IntPtr> captureThis, Action<IntPtr> captureGpu, Action<IntPtr> captureOut)
        {
            onCalled();
            captureThis(pThis);
            captureGpu(pGPU);
            ppGPUMetricsSupport = resultValue;
            captureOut(ppGPUMetricsSupport);
            return 0;
        }

        private int IsSupportedTemp_Callback(IntPtr pThis, out byte pIsSupported, byte resultValue, Action onCalled, Action<IntPtr> captureThis, Action<byte> captureOut)
        {
            onCalled();
            captureThis(pThis);
            pIsSupported = resultValue;
            captureOut(pIsSupported);
            return 0;
        }

        private int GetGpuTemp_Callback(IntPtr pThis, out double pTemperature, double resultValue, Action onCalled, Action<IntPtr> captureThis, Action<double> captureOut)
        {
            onCalled();
            captureThis(pThis);
            pTemperature = resultValue;
            captureOut(pTemperature);
            return 0;
        }

        private int Release_Callback(IntPtr pThis, int resultValue, Action onCalled, Action<IntPtr> captureThis)
        {
            onCalled();
            captureThis(pThis);
            return resultValue;
        }
    }
}