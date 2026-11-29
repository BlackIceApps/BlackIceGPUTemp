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
            var state = new GetGpuListState { ResultValue = gpuListResult };
            var testDelegate = CreateGetGPUsDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(gpuListVtable, 1 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuList(gpuListInstance, out IntPtr outGpuList);

            Assert.True(state.Called);
            Assert.Equal(gpuListInstance, state.CapturedThis);
            Assert.Equal(gpuListResult, state.CapturedOut);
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

            uint expectedCount = 3u;
            var state = new GetGpuListSizeState { ResultValue = expectedCount };
            var testDelegate = CreateSizeDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 3 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuListSize(gpuListInstance, out int count);

            Assert.True(state.Called);
            Assert.Equal(gpuListInstance, state.CapturedThis);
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
            var state = new GetGpuAtState { ResultValue = gpuResult };
            var testDelegate = CreateAtGpuListDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 11 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuAt(gpuListInstance, 2, out IntPtr outGpu);

            Assert.True(state.Called);
            Assert.Equal(gpuListInstance, state.CapturedThis);
            Assert.Equal(2, state.CapturedIndex);
            Assert.Equal(gpuResult, state.CapturedOut);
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

            var state = new GetGpuNameState { ResultValue = ansiPtr };
            var testDelegate = CreateGpuNameDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 7 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuName(gpuInstance, out string? name);

            Assert.True(state.Called);
            Assert.Equal(gpuInstance, state.CapturedThis);
            Assert.Equal(ansiPtr, state.CapturedOut);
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
            var state = new GetGpuUniqueIdState { ResultValue = expectedId };
            var testDelegate = CreateGpuUniqueIdDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 18 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuUniqueId(gpuInstance, out int uniqueId);

            Assert.True(state.Called);
            Assert.Equal(gpuInstance, state.CapturedThis);
            Assert.Equal(expectedId, state.CapturedOut);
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
            var state = new GetGpuTypeState { ResultValue = expectedType };
            var testDelegate = CreateGpuTypeDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 5 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuType(gpuInstance, out int gpuType);

            Assert.True(state.Called);
            Assert.Equal(gpuInstance, state.CapturedThis);
            Assert.Equal(expectedType, state.CapturedOut);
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
            var state = new GetPerfServicesState { ResultValue = servicesResult };
            var testDelegate = CreateGetPerfServicesDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 9 * IntPtr.Size, delegatePtr);

            int result = native.GetPerformanceMonitoringServices(systemInstance, out IntPtr services);

            Assert.True(state.Called);
            Assert.Equal(systemInstance, state.CapturedThis);
            Assert.Equal(servicesResult, state.CapturedOut);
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
            var state = new GetCurrentMetricsState { ResultValue = metricsResult };
            var testDelegate = CreateGetCurrentMetricsDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 18 * IntPtr.Size, delegatePtr);

            int result = native.GetCurrentGpuMetrics(servicesInstance, gpuInstance, out IntPtr metrics);

            Assert.True(state.Called);
            Assert.Equal(servicesInstance, state.CapturedThis);
            Assert.Equal(gpuInstance, state.CapturedGpu);
            Assert.Equal(metricsResult, state.CapturedOut);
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
            var state = new GetSupportedMetricsState { ResultValue = metricsSupportResult };
            var testDelegate = CreateGetSupportedMetricsDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 21 * IntPtr.Size, delegatePtr);

            int result = native.GetSupportedGpuMetrics(servicesInstance, gpuInstance, out IntPtr metricsSupport);

            Assert.True(state.Called);
            Assert.Equal(servicesInstance, state.CapturedThis);
            Assert.Equal(gpuInstance, state.CapturedGpu);
            Assert.Equal(metricsSupportResult, state.CapturedOut);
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

            var state = new IsSupportedTempState { ResultValue = (byte)1 };
            var testDelegate = CreateIsSupportedTempDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 6 * IntPtr.Size, delegatePtr);

            int result = native.IsSupportedGpuTemperature(metricsSupportInstance, out bool supported);

            Assert.True(state.Called);
            Assert.Equal(metricsSupportInstance, state.CapturedThis);
            Assert.Equal((byte)1, state.CapturedOut);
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
            var state = new GetGpuTempState { ResultValue = expectedTemp };
            var testDelegate = CreateGpuTempDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 7 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuTemperature(metricsInstance, out double celsius);

            Assert.True(state.Called);
            Assert.Equal(metricsInstance, state.CapturedThis);
            Assert.Equal(expectedTemp, state.CapturedOut);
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
            var state = new ReleaseState { ResultValue = expectedRefCount };
            var testDelegate = CreateReleaseDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(vtable, 1 * IntPtr.Size, delegatePtr);

            int result = native.Release(interfaceInstance);

            Assert.True(state.Called);
            Assert.Equal(interfaceInstance, state.CapturedThis);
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

            int expectedError = 0x1234;
            var state = new GetGpuListState { ResultValue = IntPtr.Zero, ErrorCode = expectedError };
            var testDelegate = CreateGetGPUsDelegate(state);
            _keptDelegates.Add(testDelegate);
            IntPtr delegatePtr = Marshal.GetFunctionPointerForDelegate(testDelegate);
            Marshal.WriteIntPtr(gpuListVtable, 1 * IntPtr.Size, delegatePtr);

            int result = native.GetGpuList(gpuListInstance, out IntPtr outGpuList);

            Assert.True(state.Called);
            Assert.Equal(gpuListInstance, state.CapturedThis);
            Assert.Equal(IntPtr.Zero, state.CapturedOut);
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

        private Delegate CreateGetGPUsDelegate(GetGpuListState state)
        {
            return Delegate.CreateDelegate(_getGPUsDelegateType, state, nameof(GetGpuListState.Invoke));
        }

        private Delegate CreateSizeDelegate(GetGpuListSizeState state)
        {
            return Delegate.CreateDelegate(_sizeDelegateType, state, nameof(GetGpuListSizeState.Invoke));
        }

        private Delegate CreateAtGpuListDelegate(GetGpuAtState state)
        {
            return Delegate.CreateDelegate(_atGpuListDelegateType, state, nameof(GetGpuAtState.Invoke));
        }

        private Delegate CreateGpuNameDelegate(GetGpuNameState state)
        {
            return Delegate.CreateDelegate(_gpuNameDelegateType, state, nameof(GetGpuNameState.Invoke));
        }

        private Delegate CreateGpuUniqueIdDelegate(GetGpuUniqueIdState state)
        {
            return Delegate.CreateDelegate(_gpuUniqueIdDelegateType, state, nameof(GetGpuUniqueIdState.Invoke));
        }

        private Delegate CreateGpuTypeDelegate(GetGpuTypeState state)
        {
            return Delegate.CreateDelegate(_gpuTypeDelegateType, state, nameof(GetGpuTypeState.Invoke));
        }

        private Delegate CreateGetPerfServicesDelegate(GetPerfServicesState state)
        {
            return Delegate.CreateDelegate(_getPerfServicesDelegateType, state, nameof(GetPerfServicesState.Invoke));
        }

        private Delegate CreateGetCurrentMetricsDelegate(GetCurrentMetricsState state)
        {
            return Delegate.CreateDelegate(_getCurrentMetricsDelegateType, state, nameof(GetCurrentMetricsState.Invoke));
        }

        private Delegate CreateGetSupportedMetricsDelegate(GetSupportedMetricsState state)
        {
            return Delegate.CreateDelegate(_getSupportedMetricsDelegateType, state, nameof(GetSupportedMetricsState.Invoke));
        }

        private Delegate CreateIsSupportedTempDelegate(IsSupportedTempState state)
        {
            return Delegate.CreateDelegate(_isSupportedTempDelegateType, state, nameof(IsSupportedTempState.Invoke));
        }

        private Delegate CreateGpuTempDelegate(GetGpuTempState state)
        {
            return Delegate.CreateDelegate(_gpuTempDelegateType, state, nameof(GetGpuTempState.Invoke));
        }

        private Delegate CreateReleaseDelegate(ReleaseState state)
        {
            return Delegate.CreateDelegate(_releaseDelegateType, state, nameof(ReleaseState.Invoke));
        }

        private sealed class GetGpuListState
        {
            public IntPtr ResultValue;
            public int ErrorCode = 0;
            public bool Called;
            public IntPtr CapturedThis;
            public IntPtr CapturedOut;

            public int Invoke(IntPtr pThis, out IntPtr ppGPUList)
            {
                Called = true;
                CapturedThis = pThis;
                ppGPUList = ResultValue;
                CapturedOut = ppGPUList;
                return ErrorCode;
            }
        }

        private sealed class GetGpuListSizeState
        {
            public uint ResultValue;
            public bool Called;
            public IntPtr CapturedThis;

            public uint Invoke(IntPtr pThis)
            {
                Called = true;
                CapturedThis = pThis;
                return ResultValue;
            }
        }

        private sealed class GetGpuAtState
        {
            public IntPtr ResultValue;
            public bool Called;
            public IntPtr CapturedThis;
            public int CapturedIndex;
            public IntPtr CapturedOut;

            public int Invoke(IntPtr pThis, int location, out IntPtr ppGPU)
            {
                Called = true;
                CapturedThis = pThis;
                CapturedIndex = location;
                ppGPU = ResultValue;
                CapturedOut = ppGPU;
                return 0;
            }
        }

        private sealed class GetGpuNameState
        {
            public IntPtr ResultValue;
            public bool Called;
            public IntPtr CapturedThis;
            public IntPtr CapturedOut;

            public int Invoke(IntPtr pThis, out IntPtr ppName)
            {
                Called = true;
                CapturedThis = pThis;
                ppName = ResultValue;
                CapturedOut = ppName;
                return 0;
            }
        }

        private sealed class GetGpuUniqueIdState
        {
            public int ResultValue;
            public bool Called;
            public IntPtr CapturedThis;
            public int CapturedOut;

            public int Invoke(IntPtr pThis, out int pUniqueId)
            {
                Called = true;
                CapturedThis = pThis;
                pUniqueId = ResultValue;
                CapturedOut = pUniqueId;
                return 0;
            }
        }

        private sealed class GetGpuTypeState
        {
            public int ResultValue;
            public bool Called;
            public IntPtr CapturedThis;
            public int CapturedOut;

            public int Invoke(IntPtr pThis, out int pGpuType)
            {
                Called = true;
                CapturedThis = pThis;
                pGpuType = ResultValue;
                CapturedOut = pGpuType;
                return 0;
            }
        }

        private sealed class GetPerfServicesState
        {
            public IntPtr ResultValue;
            public bool Called;
            public IntPtr CapturedThis;
            public IntPtr CapturedOut;

            public int Invoke(IntPtr pThis, out IntPtr ppPerfMonitoringServices)
            {
                Called = true;
                CapturedThis = pThis;
                ppPerfMonitoringServices = ResultValue;
                CapturedOut = ppPerfMonitoringServices;
                return 0;
            }
        }

        private sealed class GetCurrentMetricsState
        {
            public IntPtr ResultValue;
            public bool Called;
            public IntPtr CapturedThis;
            public IntPtr CapturedGpu;
            public IntPtr CapturedOut;

            public int Invoke(IntPtr pThis, IntPtr pGPU, out IntPtr ppGPUMetrics)
            {
                Called = true;
                CapturedThis = pThis;
                CapturedGpu = pGPU;
                ppGPUMetrics = ResultValue;
                CapturedOut = ppGPUMetrics;
                return 0;
            }
        }

        private sealed class GetSupportedMetricsState
        {
            public IntPtr ResultValue;
            public bool Called;
            public IntPtr CapturedThis;
            public IntPtr CapturedGpu;
            public IntPtr CapturedOut;

            public int Invoke(IntPtr pThis, IntPtr pGPU, out IntPtr ppGPUMetricsSupport)
            {
                Called = true;
                CapturedThis = pThis;
                CapturedGpu = pGPU;
                ppGPUMetricsSupport = ResultValue;
                CapturedOut = ppGPUMetricsSupport;
                return 0;
            }
        }

        private sealed class IsSupportedTempState
        {
            public byte ResultValue;
            public bool Called;
            public IntPtr CapturedThis;
            public byte CapturedOut;

            public int Invoke(IntPtr pThis, out byte pIsSupported)
            {
                Called = true;
                CapturedThis = pThis;
                pIsSupported = ResultValue;
                CapturedOut = pIsSupported;
                return 0;
            }
        }

        private sealed class GetGpuTempState
        {
            public double ResultValue;
            public bool Called;
            public IntPtr CapturedThis;
            public double CapturedOut;

            public int Invoke(IntPtr pThis, out double pTemperature)
            {
                Called = true;
                CapturedThis = pThis;
                pTemperature = ResultValue;
                CapturedOut = pTemperature;
                return 0;
            }
        }

        private sealed class ReleaseState
        {
            public int ResultValue;
            public bool Called;
            public IntPtr CapturedThis;

            public int Invoke(IntPtr pThis)
            {
                Called = true;
                CapturedThis = pThis;
                return ResultValue;
            }
        }
    }
}