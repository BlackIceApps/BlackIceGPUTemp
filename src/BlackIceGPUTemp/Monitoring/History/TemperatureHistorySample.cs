using System;

namespace BlackIceGPUTemp.Monitoring.History
{
    public sealed class TemperatureHistorySample
    {
        public TemperatureHistorySample(TimeSpan monotonicTimestamp, double? temperatureCelsius)
        {
            MonotonicTimestamp = monotonicTimestamp;
            TemperatureCelsius = temperatureCelsius;
        }

        public TimeSpan MonotonicTimestamp { get; }
        public double? TemperatureCelsius { get; }
    }
}