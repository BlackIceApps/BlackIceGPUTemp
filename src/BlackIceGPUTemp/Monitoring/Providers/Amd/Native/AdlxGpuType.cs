using System;

namespace BlackIceGPUTemp.Monitoring.Providers.Amd.Native
{
    /// <summary>
    /// GPU type values returned by ADLX GetGpuType.
    /// </summary>
    public enum AdlxGpuType
    {
        /// <summary>
        /// Undefined GPU type.
        /// </summary>
        Undefined = 0,

        /// <summary>
        /// Integrated GPU.
        /// </summary>
        Integrated = 1,

        /// <summary>
        /// Discrete GPU.
        /// </summary>
        Discrete = 2
    }
}