using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using BlackIceGPUTemp.Logging;
using BlackIceGPUTemp.Monitoring.Abstractions;
using BlackIceGPUTemp.Monitoring.Providers.Amd.Native;

namespace BlackIceGPUTemp.Monitoring.Providers.Amd
{
    public sealed class AmdAdlxProvider : IGpuProvider, IGpuTemperatureReader, IGpuProviderLifecycle, IDisposable
    {
        private const string ProviderId = "amd-adlx";
        private const string DeviceIdPrefix = "amd-adlx:";
        private const string SensorName = "GPU Edge";

        private readonly Func<IAdlxNative> _nativeFactory;
        private AdlxSession? _activeSession;
        private bool _disconnected;
        private bool _disposed;
        private readonly object _lock = new object();
        private readonly AdlxPendingCleanup _pendingCleanup = new AdlxPendingCleanup();

        public string Id => ProviderId;
        public string DisplayName => "AMD ADLX";

        public AmdAdlxProvider(Func<IAdlxNative>? nativeFactory = null)
        {
            _nativeFactory = nativeFactory ?? (() => new AdlxNative());
        }

        public bool Connect(out string? error)
        {
            lock (_lock)
            {
                error = null;

                // Provider has been disposed - cannot reconnect
                if (_disposed)
                {
                    error = "Provider has been disposed and cannot be reconnected.";
                    return false;
                }

                // Idempotent: already connected
                if (_activeSession != null && !_activeSession.IsDisposed)
                {
                    return true;
                }

                // Handle any pending cleanup from previous disconnect
                if (!_pendingCleanup.TryHandlePendingCleanup(out error))
                {
                    return false;
                }

                var session = TryCreateSession(out error);
                if (session == null)
                {
                    return false;
                }

                _activeSession = session;
                _disconnected = false; // Reset disconnected state on successful Connect
                return true;
            }
        }

        public void Disconnect()
        {
            lock (_lock)
            {
                // Always mark as explicitly disconnected
                _disconnected = true;

                var session = _activeSession;
                _activeSession = null;

                if (session != null)
                {
                    try
                    {
                        session.Dispose();
                    }
                    finally
                    {
                        // Capture any pending state for retry on next Connect
                        _pendingCleanup.CaptureFromSession(
                            session.PendingNative,
                            session.PendingDisposable,
                            session.PendingDisposeNative,
                            session.PendingDisposeDisposable);
                    }
                }
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;

                var session = _activeSession;
                _activeSession = null;

                try
                {
                    if (session != null)
                    {
                        try
                        {
                            session.Dispose();
                        }
                        finally
                        {
                            // Capture any pending state for final cleanup
                            _pendingCleanup.CaptureFromSession(
                                session.PendingNative,
                                session.PendingDisposable,
                                session.PendingDisposeNative,
                                session.PendingDisposeDisposable);
                        }
                    }
                }
                finally
                {
                    // Ensure final attempt to dispose pending resources
                    _pendingCleanup.Dispose();
                }
            }
        }

        public bool TryProbe(out string? error, CancellationToken cancellationToken = default)
        {
            lock (_lock)
            {
                return TryProbeInternal(cancellationToken, out error);
            }
        }

        private bool TryProbeInternal(CancellationToken cancellationToken, out string? error)
        {
            error = null;

            cancellationToken.ThrowIfCancellationRequested();

            var session = EnsureSession(out error);
            if (session == null)
            {
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                int sizeResult = session.GetGpuListSize(out int count);
                if (sizeResult != 0)
                {
                    error = $"Failed to get GPU list size. Result code: {sizeResult}";
                    return false;
                }

                bool hasSupportedGpu = false;
                for (int i = 0; i < count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    IntPtr gpu = IntPtr.Zero;
                    try
                    {
                        if (session.GetGpuAt(i, out gpu) != 0 || gpu == IntPtr.Zero)
                        {
                            continue;
                        }

                        cancellationToken.ThrowIfCancellationRequested();

                        // Use uncached path for probe - does not cache metricsSupport
                        int tempResult = session.IsTemperatureSupportedUncachedWithServices(gpu, out bool tempSupported, cancellationToken);
                        if (tempResult == 0 && tempSupported)
                        {
                            hasSupportedGpu = true;
                        }
                        // If tempResult != 0, treat as "not supported" for this GPU and continue
                    }
                    finally
                    {
                        session.ReleaseInterface(ref gpu);
                    }

                    if (hasSupportedGpu)
                    {
                        break;
                    }
                }

                if (!hasSupportedGpu)
                {
                    error = "No GPU supports temperature monitoring via ADLX.";
                    return false;
                }

                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.LogError("ADLX TryProbe: exception during GPU enumeration", ex);
                error = $"ADLX probe failed: {ex.GetType().Name}: {ex.Message}";
                return false;
            }
        }

        public bool TryEnumerateDevices(out IReadOnlyList<IGpuDevice> devices, out string? error, CancellationToken cancellationToken = default)
        {
            lock (_lock)
            {
                return TryEnumerateDevicesInternal(out devices, out error, cancellationToken);
            }
        }

        private bool TryEnumerateDevicesInternal(out IReadOnlyList<IGpuDevice> devices, out string? error, CancellationToken cancellationToken)
        {
            var devicesList = new List<IGpuDevice>();
            var seenUniqueIds = new HashSet<int>();

            cancellationToken.ThrowIfCancellationRequested();

            var session = EnsureSession(out error);
            if (session == null)
            {
                devices = Array.Empty<IGpuDevice>();
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (!TryGetGpuCount(session, out int count, out error))
                {
                    devices = Array.Empty<IGpuDevice>();
                    return false;
                }

                for (int i = 0; i < count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!TryProcessGpuAtIndex(session, i, seenUniqueIds, devicesList, cancellationToken, out error))
                    {
                        devices = Array.Empty<IGpuDevice>();
                        return false;
                    }
                }

                devices = devicesList;
                error = null;
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.LogError("ADLX TryEnumerateDevices: exception during GPU enumeration", ex);
                error = $"Exception during GPU enumeration: {ex.GetType().Name}: {ex.Message}";
                devices = Array.Empty<IGpuDevice>();
                return false;
            }
        }

        private bool TryGetGpuCount(AdlxSession session, out int count, out string? error)
        {
            int sizeResult = session.GetGpuListSize(out count);
            if (sizeResult != 0)
            {
                error = $"Failed to get GPU list size. Result code: {sizeResult}";
                return false;
            }
            error = null;
            return true;
        }

        private bool TryProcessGpuAtIndex(AdlxSession session, int index, HashSet<int> seenUniqueIds, List<IGpuDevice> devicesList, CancellationToken cancellationToken, out string? error)
        {
            IntPtr gpu = IntPtr.Zero;
            try
            {
                if (!TryGetGpuAtIndex(session, index, out gpu, out error))
                {
                    return false;
                }

                cancellationToken.ThrowIfCancellationRequested();

                if (!TryGetGpuUniqueIdAndName(session, gpu, index, cancellationToken, out int uniqueId, out string? name, out error))
                {
                    return false;
                }

                if (!TryValidateGpuIdentity(uniqueId, name, index, out error))
                {
                    return false;
                }

                cancellationToken.ThrowIfCancellationRequested();

                GpuKind gpuKind = TryGetGpuKind(session, gpu);

                cancellationToken.ThrowIfCancellationRequested();

                if (!TryCheckTemperatureSupport(session, gpu, index, cancellationToken, out bool tempSupported, out error))
                {
                    return false;
                }

                if (tempSupported && seenUniqueIds.Add(uniqueId))
                {
                    string deviceId = $"{DeviceIdPrefix}{uniqueId.ToString(CultureInfo.InvariantCulture)}";
                    devicesList.Add(new AmdAdlxDevice(this, Id, deviceId, name!, gpuKind));
                }

                error = null;
                return true;
            }
            finally
            {
                session.ReleaseInterface(ref gpu);
            }
        }

        private bool TryGetGpuAtIndex(AdlxSession session, int index, out IntPtr gpu, out string? error)
        {
            int gpuAtResult = session.GetGpuAt(index, out gpu);
            if (gpuAtResult != 0)
            {
                error = $"Failed to get GPU at index {index}. Result code: {gpuAtResult}";
                return false;
            }
            if (gpu == IntPtr.Zero)
            {
                error = $"GPU at index {index} returned null handle.";
                return false;
            }
            error = null;
            return true;
        }

        private bool TryGetGpuUniqueIdAndName(AdlxSession session, IntPtr gpu, int index, CancellationToken cancellationToken, out int uniqueId, out string? name, out string? error)
        {
            int uniqueIdAndNameResult = session.GetUniqueIdAndName(gpu, out uniqueId, out name, cancellationToken);
            if (uniqueIdAndNameResult != 0)
            {
                error = $"Failed to get unique ID or name for GPU at index {index}. Result code: {uniqueIdAndNameResult}";
                uniqueId = 0;
                name = null;
                return false;
            }
            error = null;
            return true;
        }

        private bool TryValidateGpuIdentity(int uniqueId, string? name, int index, out string? error)
        {
            if (uniqueId <= 0 || string.IsNullOrWhiteSpace(name))
            {
                error = $"GPU at index {index} returned invalid unique ID ({uniqueId}) or name ('{name}').";
                return false;
            }
            error = null;
            return true;
        }

        private GpuKind TryGetGpuKind(AdlxSession session, IntPtr gpu)
        {
            GpuKind gpuKind = GpuKind.Unknown;
            try
            {
                int typeResult = session.GetGpuType(gpu, out int gpuType);
                if (typeResult == 0)
                {
                    switch (gpuType)
                    {
                        case 1:
                            gpuKind = GpuKind.Integrated;
                            break;
                        case 2:
                            gpuKind = GpuKind.Discrete;
                            break;
                        default:
                            gpuKind = GpuKind.Unknown;
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("ADLX TryEnumerateDevices: exception while reading GPU type", ex);
                gpuKind = GpuKind.Unknown;
            }
            return gpuKind;
        }

        private bool TryCheckTemperatureSupport(AdlxSession session, IntPtr gpu, int index, CancellationToken cancellationToken, out bool tempSupported, out string? error)
        {
            int tempSupportedResult = session.IsTemperatureSupportedUncachedWithServices(gpu, out tempSupported, cancellationToken);
            if (tempSupportedResult != 0)
            {
                error = $"Failed to check temperature support for GPU at index {index}. Result code: {tempSupportedResult}";
                tempSupported = false;
                return false;
            }
            error = null;
            return true;
        }

        public bool TryReadTemperature(string deviceId, out TemperatureReading? reading, out string? error, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                reading = null;
                error = "Device ID cannot be null, empty, or whitespace.";
                return false;
            }

            if (!TryParseUniqueId(deviceId, out int uniqueId))
            {
                reading = null;
                error = $"Invalid device ID format: '{deviceId}'. Expected format: '{DeviceIdPrefix}<uniqueId>'";
                return false;
            }

            lock (_lock)
            {
                return TryReadTemperatureInternalImpl(uniqueId, out reading, out error, cancellationToken);
            }
        }

        private static bool TryParseUniqueId(string deviceId, out int uniqueId)
        {
            uniqueId = 0;
            if (!deviceId.StartsWith(DeviceIdPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string idPart = deviceId.Substring(DeviceIdPrefix.Length);
            return int.TryParse(idPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out uniqueId);
        }

        internal bool TryReadTemperatureInternal(int targetUniqueId, out TemperatureReading? reading, out string? error, CancellationToken cancellationToken = default)
        {
            lock (_lock)
            {
                return TryReadTemperatureInternalImpl(targetUniqueId, out reading, out error, cancellationToken);
            }
        }

        private bool TryReadTemperatureInternalImpl(int targetUniqueId, out TemperatureReading? reading, out string? error, CancellationToken cancellationToken)
        {
            reading = null;
            error = null;

            cancellationToken.ThrowIfCancellationRequested();

            var session = EnsureSession(out error);
            if (session == null)
            {
                if (!string.IsNullOrWhiteSpace(error))
                {
                    Logger.LogWarn($"ADLX TryReadTemperature: {error}");
                }
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();

            IntPtr targetGpu = IntPtr.Zero;
            bool gpuIsCached = false;
            bool result;
            try
            {
                if (!TryFindTargetGpu(session, targetUniqueId, cancellationToken, out targetGpu, out gpuIsCached, out error))
                {
                    result = false;
                }
                else
                {
                    try
                    {
                        if (!TryGetPerformanceMonitoringServices(session, out IntPtr services, out error))
                        {
                            result = false;
                        }
                        else if (!TryCheckTemperatureSupportCached(session, targetGpu, targetUniqueId, cancellationToken, out error))
                        {
                            result = false;
                        }
                        else if (!TryGetCurrentMetricsAndReadTemperature(session, services, targetGpu, cancellationToken, out reading, out error))
                        {
                            result = false;
                        }
                        else
                        {
                            result = true;
                        }
                    }
                    finally
                    {
                        // Do NOT release targetGpu if it's cached
                        if (!gpuIsCached)
                        {
                            session.ReleaseInterface(ref targetGpu);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.LogError("ADLX TryReadTemperature: exception during temperature read", ex);
                error = $"Exception during temperature read: {ex.GetType().Name}: {ex.Message}";
                result = false;
            }

            return result;
        }

        private bool TryFindTargetGpu(AdlxSession session, int targetUniqueId, CancellationToken cancellationToken, out IntPtr targetGpu, out bool gpuIsCached, out string? error)
        {
            targetGpu = FindGpuByUniqueId(session, targetUniqueId, cancellationToken, out gpuIsCached);
            if (targetGpu == IntPtr.Zero)
            {
                return Fail($"GPU with unique ID {targetUniqueId} not found.", out error);
            }
            error = null;
            return true;
        }

        private bool TryGetPerformanceMonitoringServices(AdlxSession session, out IntPtr services, out string? error)
        {
            if (session.GetPerformanceMonitoringServices(out services) != 0 || services == IntPtr.Zero)
            {
                return Fail("Failed to get performance monitoring services.", out error);
            }
            error = null;
            return true;
        }

        private bool TryCheckTemperatureSupportCached(AdlxSession session, IntPtr targetGpu, int targetUniqueId, CancellationToken cancellationToken, out string? error)
        {
            int tempResult = session.IsTemperatureSupportedAndCache(targetGpu, targetUniqueId, out bool tempSupported, cancellationToken);
            if (tempResult != 0)
            {
                return Fail($"Failed to check GPU temperature support. Result code: {tempResult}", out error);
            }
            if (!tempSupported)
            {
                return Fail("GPU temperature monitoring is not supported.", out error);
            }
            error = null;
            return true;
        }

        private bool TryGetCurrentMetricsAndReadTemperature(AdlxSession session, IntPtr services, IntPtr targetGpu, CancellationToken cancellationToken, out TemperatureReading? reading, out string? error)
        {
            reading = null;

            cancellationToken.ThrowIfCancellationRequested();

            IntPtr metrics = IntPtr.Zero;
            try
            {
                if (session.GetCurrentGpuMetrics(services, targetGpu, out metrics) != 0 || metrics == IntPtr.Zero)
                {
                    return Fail("Failed to get current GPU metrics.", out error);
                }

                cancellationToken.ThrowIfCancellationRequested();

                if (session.GetGpuTemperature(metrics, out double celsius) != 0)
                {
                    return Fail("Failed to get GPU temperature reading.", out error);
                }
                if (double.IsNaN(celsius) || double.IsInfinity(celsius))
                {
                    return Fail("GPU temperature is NaN or Infinity.", out error);
                }

                reading = new TemperatureReading(celsius, SensorName, DateTimeOffset.UtcNow);
                error = null;
                return true;
            }
            finally
            {
                session.ReleaseInterface(ref metrics);
            }
        }

        private bool Fail(string errorMessage, out string? error)
        {
            error = errorMessage;
            Logger.LogWarn($"ADLX TryReadTemperature: {error}");
            return false;
        }

        private AdlxSession? TryCreateSession(out string? error)
        {
            IAdlxNative? pendingNative = null;
            IDisposable? pendingDisposable = null;
            IAdlxNative? pendingDisposeNative = null;
            IDisposable? pendingDisposeDisposable = null;

            var session = AdlxSession.Create(_nativeFactory, out error,
                out pendingNative, out pendingDisposable,
                out pendingDisposeNative, out pendingDisposeDisposable);

            if (session != null)
            {
                // If session creation succeeded but there's pending cleanup from failed initialization,
                // capture it in our pending cleanup handler
                if (pendingDisposeNative != null || pendingNative != null)
                {
                    _pendingCleanup.CaptureFromSession(pendingNative, pendingDisposable, pendingDisposeNative, pendingDisposeDisposable);
                }
            }
            else
            {
                // Session creation failed - capture any pending state
                _pendingCleanup.CaptureFromSession(pendingNative, pendingDisposable, pendingDisposeNative, pendingDisposeDisposable);
            }

            return session;
        }

        private AdlxSession? EnsureSession(out string? error)
        {
            // Return existing valid session
            if (_activeSession != null && !_activeSession.IsDisposed)
            {
                error = null;
                return _activeSession;
            }

            // If explicitly disconnected, do not auto-recreate session
            if (_disconnected)
            {
                error = "Provider has been disconnected. Call Connect() to reinitialize.";
                return null;
            }

            // If disposed, do not auto-recreate session
            if (_disposed)
            {
                error = "Provider has been disposed and cannot be reconnected.";
                return null;
            }

            // Handle any pending cleanup from previous disconnect/failed session
            if (!_pendingCleanup.TryHandlePendingCleanup(out error))
            {
                return null;
            }

            var session = TryCreateSession(out error);
            if (session == null)
            {
                return null;
            }

            _activeSession = session;
            return session;
        }

        private static IntPtr FindGpuByUniqueId(AdlxSession session, int targetUniqueId, CancellationToken cancellationToken, out bool gpuIsCached)
        {
            gpuIsCached = false;
            
            // Check cache first
            if (session.TryGetCachedGpu(targetUniqueId, out IntPtr cachedGpu))
            {
                gpuIsCached = true;
                return cachedGpu;
            }

            int sizeResult = session.GetGpuListSize(out int count);
            cancellationToken.ThrowIfCancellationRequested();
            if (sizeResult != 0)
            {
                return IntPtr.Zero;
            }

            for (int i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                
                IntPtr gpu = IntPtr.Zero;
                bool isTarget = false;
                try
                {
                    if (session.GetGpuAt(i, out gpu) == 0 && gpu != IntPtr.Zero)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        if (session.GetGpuUniqueId(gpu, out int uid) == 0 && uid == targetUniqueId)
                        {
                            isTarget = true;
                            // Cache the GPU handle for future reads
                            if (session.TryCacheGpu(targetUniqueId, gpu))
                            {
                                // Session took ownership
                                gpuIsCached = true;
                                return gpu;
                            }
                            // Cache rejected the handle (duplicate or invalid) - caller must release
                            gpuIsCached = false;
                            return gpu;
                        }
                    }
                }
                finally
                {
                    if (gpu != IntPtr.Zero && !isTarget)
                    {
                        session.ReleaseInterface(ref gpu);
                    }
                }
            }

            return IntPtr.Zero;
        }
    }

    internal static class AdlxInterop
    {
        public static void ReleaseInterface(IAdlxNative? native, ref IntPtr ptr)
        {
            if (native != null && ptr != IntPtr.Zero)
            {
                IntPtr currentPtr = ptr;
                try
                {
                    int result = native.Release(currentPtr);
                    Trace.TraceInformation("ADLX Release: interface=0x{0:X}, ref count={1}", currentPtr, result);
                }
                catch (Exception ex)
                {
                    Logger.LogError($"ADLX Release exception: interface=0x{currentPtr:X}", ex);
                }
                finally
                {
                    ptr = IntPtr.Zero;
                }
            }
        }
    }
}