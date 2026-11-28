using System;
using System.Diagnostics;

namespace BlackIceGPUTemp.Monitoring.History
{
    public sealed class StopwatchClock : IClock
    {
        private readonly Stopwatch _stopwatch;

        public StopwatchClock()
        {
            _stopwatch = Stopwatch.StartNew();
        }

        public TimeSpan Elapsed => _stopwatch.Elapsed;
    }
}