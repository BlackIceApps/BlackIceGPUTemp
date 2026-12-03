using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using BlackIceGPUTemp.Monitoring.Abstractions;

namespace BlackIceGPUTemp.Monitoring
{
    /// <summary>
    /// Default implementation of <see cref="IGpuMonitoringSessionFactory"/>.
    /// </summary>
    public sealed class GpuMonitoringSessionFactory : IGpuMonitoringSessionFactory
    {
        private readonly IGpuProviderFactory _providerFactory;

        /// <summary>
        /// Initializes a new instance of the <see cref="GpuMonitoringSessionFactory"/> class.
        /// </summary>
        /// <param name="providerFactory">The factory for creating GPU providers.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="providerFactory"/> is null.</exception>
        public GpuMonitoringSessionFactory(IGpuProviderFactory providerFactory)
        {
            _providerFactory = providerFactory ?? throw new ArgumentNullException(nameof(providerFactory));
        }

        /// <inheritdoc />
        public GpuMonitoringInitializationResult Create(CancellationToken cancellationToken)
        {
            var providers = _providerFactory.CreateProviders();
            if (providers == null || providers.Count == 0)
            {
                return new GpuMonitoringInitializationResult("No GPU providers are available.");
            }

            bool hasAvailableProvider = false;
            string? lastEnumerationError = null;
            string? firstConcreteError = null;
            string? firstFallbackError = null;

            foreach (var provider in providers)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Check if provider supports explicit lifecycle management
                var lifecycleProvider = provider as IGpuProviderLifecycle;

                if (lifecycleProvider != null)
                {
                    // Call Connect first - handle exceptions from Connect itself
                    try
                    {
                        if (!lifecycleProvider.Connect(out var connectError))
                        {
                            // Connect failed - preserve first concrete error, else first fallback
                            if (!string.IsNullOrWhiteSpace(connectError))
                            {
                                if (firstConcreteError == null)
                                {
                                    firstConcreteError = connectError;
                                }
                            }
                            else if (firstFallbackError == null)
                            {
                                firstFallbackError = "GPU provider connection failed.";
                            }
                            // Connect didn't establish session, no Disconnect needed
                            continue;
                        }
                    }
                    catch
                    {
                        // Connect threw - no session established, no Disconnect needed
                        throw;
                    }

                    bool disconnectCalled = false;

                    try
                    {
                        // Check cancellation after successful Connect
                        cancellationToken.ThrowIfCancellationRequested();

                        if (!((IGpuProviderProbe)provider).TryProbe(out var probeError, cancellationToken))
                        {
                            // Probe failed - preserve first concrete error, else first fallback
                            if (!string.IsNullOrWhiteSpace(probeError))
                            {
                                if (firstConcreteError == null)
                                {
                                    firstConcreteError = probeError;
                                }
                            }
                            else if (firstFallbackError == null)
                            {
                                firstFallbackError = "GPU provider probe failed.";
                            }
                            // Probe failed - disconnect (normal cleanup, propagate Disconnect exception)
                            disconnectCalled = true;
                            lifecycleProvider.Disconnect();
                            continue;
                        }

                        hasAvailableProvider = true;

                        if (!((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var enumError, cancellationToken))
                        {
                            // TryEnumerateDevices failed - remember error, disconnect, continue to next provider
                            if (lastEnumerationError == null)
                            {
                                lastEnumerationError = string.IsNullOrWhiteSpace(enumError) ? "GPU device enumeration failed." : enumError;
                            }
                            disconnectCalled = true;
                            lifecycleProvider.Disconnect();
                            continue;
                        }

                        cancellationToken.ThrowIfCancellationRequested();

                        if (devices != null && devices.Count > 0)
                        {
                            var selectedDevice = SelectPreferredDevice(devices);
                            var monitorService = new HardwareMonitorService(selectedDevice);

                            return new GpuMonitoringInitializationResult(
                                monitorService,
                                provider.Id,
                                selectedDevice.Id,
                                selectedDevice.Name,
                                lifecycleProvider);
                        }
                        else
                        {
                            // No devices - disconnect (normal cleanup, propagate Disconnect exception)
                            disconnectCalled = true;
                            lifecycleProvider.Disconnect();
                        }
                    }
                    catch
                    {
                        // Any exception (including OperationCanceledException) - disconnect if not already done
                        if (!disconnectCalled)
                        {
                            try
                            {
                                lifecycleProvider.Disconnect();
                            }
                            catch
                            {
                                // Suppress cleanup exceptions, rethrow original
                            }
                        }
                        throw;
                    }
                }
                else
                {
                    // Provider without lifecycle - old behavior, but preserve probe error
                    if (!((IGpuProviderProbe)provider).TryProbe(out var probeError, cancellationToken))
                    {
                        // Probe failed - preserve first concrete error, else first fallback
                        if (!string.IsNullOrWhiteSpace(probeError))
                        {
                            if (firstConcreteError == null)
                            {
                                firstConcreteError = probeError;
                            }
                        }
                        else if (firstFallbackError == null)
                        {
                            firstFallbackError = "GPU provider probe failed.";
                        }
                        continue;
                    }

                    hasAvailableProvider = true;

                    if (!((IGpuDeviceEnumerator)provider).TryEnumerateDevices(out var devices, out var enumError, cancellationToken))
                    {
                        if (lastEnumerationError == null)
                        {
                            lastEnumerationError = string.IsNullOrWhiteSpace(enumError) ? "GPU device enumeration failed." : enumError;
                        }
                        continue;
                    }

                    cancellationToken.ThrowIfCancellationRequested();

                    if (devices != null && devices.Count > 0)
                    {
                        var selectedDevice = SelectPreferredDevice(devices);
                        var monitorService = new HardwareMonitorService(selectedDevice);

                        return new GpuMonitoringInitializationResult(
                            monitorService,
                            provider.Id,
                            selectedDevice.Id,
                            selectedDevice.Name);
                    }
                }
            }

            if (hasAvailableProvider)
            {
                if (lastEnumerationError != null)
                {
                    return new GpuMonitoringInitializationResult(lastEnumerationError);
                }
                return new GpuMonitoringInitializationResult("No supported GPU devices found.");
            }

            // No provider passed TryProbe - prefer first concrete error, then first fallback
            if (firstConcreteError != null)
            {
                return new GpuMonitoringInitializationResult(firstConcreteError);
            }
            if (firstFallbackError != null)
            {
                return new GpuMonitoringInitializationResult(firstFallbackError);
            }

            return new GpuMonitoringInitializationResult("No GPU providers are available.");
        }

        /// <summary>
        /// Selects the preferred GPU device from the enumerated list.
        /// Priority: Discrete > Integrated > Unknown.
        /// Within the same kind, preserves the original enumeration order.
        /// </summary>
        private static IGpuDevice SelectPreferredDevice(IReadOnlyList<IGpuDevice> devices)
        {
            // First, try to find a Discrete GPU
            var discreteDevice = devices.FirstOrDefault(d => d.Kind == GpuKind.Discrete);
            if (discreteDevice != null)
            {
                return discreteDevice;
            }

            // Then, try to find an Integrated GPU
            var integratedDevice = devices.FirstOrDefault(d => d.Kind == GpuKind.Integrated);
            if (integratedDevice != null)
            {
                return integratedDevice;
            }

            // Finally, return the first Unknown device (or first device if all are Unknown)
            return devices[0];
        }
    }
}