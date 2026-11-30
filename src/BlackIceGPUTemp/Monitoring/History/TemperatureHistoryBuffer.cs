using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using BlackIceGPUTemp.Monitoring.Abstractions;

namespace BlackIceGPUTemp.Monitoring.History
{
    public sealed class TemperatureHistoryBuffer
    {
        private readonly IClock _clock;
        private readonly TimeSpan _retentionPeriod = TimeSpan.FromMinutes(100);
        private readonly object _lock = new object();
        private readonly List<TemperatureHistorySample> _samples = new List<TemperatureHistorySample>();

        public TemperatureHistoryBuffer(IClock clock)
        {
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public void Add(TemperatureReading reading)
        {
            if (reading == null)
            {
                throw new ArgumentNullException(nameof(reading));
            }

            lock (_lock)
            {
                var timestamp = _clock.Elapsed;
                _samples.Add(new TemperatureHistorySample(timestamp, reading.Celsius));
                RemoveExpiredSamples(timestamp);
            }
        }

        public void AddGap()
        {
            lock (_lock)
            {
                var timestamp = _clock.Elapsed;
                _samples.Add(new TemperatureHistorySample(timestamp, null));
                RemoveExpiredSamples(timestamp);
            }
        }

        public IReadOnlyList<TemperatureHistorySample> GetSnapshot(out TimeSpan currentTimestamp)
        {
            lock (_lock)
            {
                currentTimestamp = _clock.Elapsed;
                RemoveExpiredSamples(currentTimestamp);
                return new ReadOnlyCollection<TemperatureHistorySample>(new List<TemperatureHistorySample>(_samples));
            }
        }

        public IReadOnlyList<TemperatureHistorySample> GetSnapshot()
        {
            return GetSnapshot(out _);
        }

        public void Clear()
        {
            lock (_lock)
            {
                _samples.Clear();
            }
        }

        private void RemoveExpiredSamples(TimeSpan currentTime)
        {
            var cutoff = currentTime - _retentionPeriod;
            var index = _samples.FindIndex(s => s.MonotonicTimestamp >= cutoff);
            if (index == -1)
            {
                _samples.Clear();
            }
            else if (index > 0)
            {
                _samples.RemoveRange(0, index);
            }
        }
    }
}