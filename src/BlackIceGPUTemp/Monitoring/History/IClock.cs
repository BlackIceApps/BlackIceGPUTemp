using System;

namespace BlackIceGPUTemp.Monitoring.History
{
    public interface IClock
    {
        TimeSpan Elapsed { get; }
    }
}