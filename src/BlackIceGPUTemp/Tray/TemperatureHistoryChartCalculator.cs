using System;
using System.Collections.Generic;
using System.Drawing;
using BlackIceGPUTemp.Monitoring.History;

namespace BlackIceGPUTemp.Tray
{
    internal static class TemperatureHistoryChartCalculator
    {
        public const float MinTemperatureRange = 10.0f;
        public const int MaxVisibleRangeMinutes = 100;
        public const int MinVisibleRangeMinutes = 1;
        private const float BaseDpi = 96f;

        public static int ScaleForDpi(int logicalPixels, float dpi)
        {
            return (int)Math.Round(logicalPixels * dpi / BaseDpi);
        }

        public static float ScaleForDpi(float logicalPixels, float dpi)
        {
            return logicalPixels * dpi / BaseDpi;
        }

        public static (float MinTemp, float MaxTemp) CalculateTemperatureRange(IReadOnlyList<TemperatureHistorySample> snapshot)
        {
            double? minTemp = null;
            double? maxTemp = null;

            foreach (var sample in snapshot)
            {
                if (sample.TemperatureCelsius.HasValue)
                {
                    var temp = sample.TemperatureCelsius.Value;
                    if (!minTemp.HasValue || temp < minTemp.Value) minTemp = temp;
                    if (!maxTemp.HasValue || temp > maxTemp.Value) maxTemp = temp;
                }
            }

            if (!minTemp.HasValue || !maxTemp.HasValue)
            {
                return (0, 100);
            }

            var range = maxTemp.Value - minTemp.Value;
            if (range < MinTemperatureRange)
            {
                var center = (maxTemp.Value + minTemp.Value) / 2.0;
                var halfRange = MinTemperatureRange / 2.0;
                minTemp = center - halfRange;
                maxTemp = center + halfRange;
            }
            else
            {
                var padding = range * 0.1;
                minTemp -= padding;
                maxTemp += padding;
            }

            return ((float)minTemp.Value, (float)maxTemp.Value);
        }

        public static PointF? MapSampleToPoint(
            TemperatureHistorySample sample,
            Rectangle chartRect,
            TimeSpan cutoff,
            TimeSpan timeRange,
            float minTemp,
            float maxTemp)
        {
            if (!sample.TemperatureCelsius.HasValue)
            {
                return null;
            }

            float x = chartRect.Left + (float)((sample.MonotonicTimestamp - cutoff).TotalMinutes / timeRange.TotalMinutes * chartRect.Width);
            float y = chartRect.Bottom - (float)((sample.TemperatureCelsius.Value - minTemp) / (maxTemp - minTemp) * chartRect.Height);

            x = Math.Max(chartRect.Left, Math.Min(chartRect.Right, x));
            y = Math.Max(chartRect.Top, Math.Min(chartRect.Bottom, y));

            return new PointF(x, y);
        }

        public static TimeSpan CalculateVisibleTimeRange(IReadOnlyList<TemperatureHistorySample> snapshot, TimeSpan now)
        {
            if (snapshot.Count == 0)
            {
                return TimeSpan.FromMinutes(MinVisibleRangeMinutes);
            }

            var oldestSample = snapshot[0].MonotonicTimestamp;
            var range = now - oldestSample;
            var totalMinutes = range.TotalMinutes;

            if (totalMinutes < MinVisibleRangeMinutes)
            {
                return TimeSpan.FromMinutes(MinVisibleRangeMinutes);
            }

            if (totalMinutes > MaxVisibleRangeMinutes)
            {
                return TimeSpan.FromMinutes(MaxVisibleRangeMinutes);
            }

            return TimeSpan.FromMinutes(totalMinutes);
        }

        public static IEnumerable<TemperatureHistorySample> GetVisibleSamples(
            IReadOnlyList<TemperatureHistorySample> snapshot,
            TimeSpan now)
        {
            var timeRange = CalculateVisibleTimeRange(snapshot, now);
            var cutoff = now - timeRange;
            foreach (var sample in snapshot)
            {
                if (sample.MonotonicTimestamp >= cutoff)
                {
                    yield return sample;
                }
            }
        }
    }
}