using System;
using System.Collections.Generic;
using System.Linq;
using BlackIceGPUTemp.Monitoring.History;
using BlackIceGPUTemp.Tray;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public sealed class TemperatureHistoryChartCalculatorTests
    {
        private static TemperatureHistorySample CreateSample(double minutes, double? temp)
        {
            return new TemperatureHistorySample(TimeSpan.FromMinutes(minutes), temp);
        }

        [Fact]
        public void CalculateTemperatureRange_EmptyHistory_ReturnsDefaultRange()
        {
            var snapshot = new List<TemperatureHistorySample>();

            var (min, max) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(snapshot);

            Assert.Equal(0, min);
            Assert.Equal(100, max);
        }

        [Fact]
        public void CalculateTemperatureRange_AllGaps_ReturnsDefaultRange()
        {
            var snapshot = new List<TemperatureHistorySample>
            {
                CreateSample(10, null),
                CreateSample(20, null),
                CreateSample(30, null)
            };

            var (min, max) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(snapshot);

            Assert.Equal(0, min);
            Assert.Equal(100, max);
        }

        [Fact]
        public void CalculateTemperatureRange_OneValidSample_ReturnsMinRangeAroundSample()
        {
            var snapshot = new List<TemperatureHistorySample>
            {
                CreateSample(10, 65.0)
            };

            var (min, max) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(snapshot);

            Assert.Equal(60.0, min);
            Assert.Equal(70.0, max);
        }

        [Fact]
        public void CalculateTemperatureRange_MultipleValidSamples_ReturnsPaddedRange()
        {
            var snapshot = new List<TemperatureHistorySample>
            {
                CreateSample(10, 50.0),
                CreateSample(20, 60.0),
                CreateSample(30, 70.0)
            };

            var (min, max) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(snapshot);

            Assert.True(min < 50.0);
            Assert.True(max > 70.0);
            Assert.True(max - min > 20.0);
        }

        [Fact]
        public void CalculateTemperatureRange_ConstantTemperature_EnforcesMinimumRange()
        {
            var snapshot = new List<TemperatureHistorySample>
            {
                CreateSample(10, 65.0),
                CreateSample(20, 65.0),
                CreateSample(30, 65.0)
            };

            var (min, max) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(snapshot);

            Assert.Equal(60.0, min);
            Assert.Equal(70.0, max);
            Assert.Equal(TemperatureHistoryChartCalculator.MinTemperatureRange, max - min);
        }

        [Fact]
        public void CalculateTemperatureRange_NarrowRange_ExpandsToMinimumRange()
        {
            var snapshot = new List<TemperatureHistorySample>
            {
                CreateSample(10, 65.0),
                CreateSample(20, 66.0)
            };

            var (min, max) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(snapshot);

            Assert.True(max - min >= TemperatureHistoryChartCalculator.MinTemperatureRange);
            Assert.True(min < 65.0);
            Assert.True(max > 66.0);
        }

        [Fact]
        public void CalculateTemperatureRange_IgnoresGapSamples()
        {
            var snapshot = new List<TemperatureHistorySample>
            {
                CreateSample(10, 50.0),
                CreateSample(20, null),
                CreateSample(30, 70.0)
            };

            var (min, max) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(snapshot);

            Assert.True(min < 50.0);
            Assert.True(max > 70.0);
        }

        [Fact]
        public void MapSampleToPoint_ValidSample_ReturnsCorrectCoordinates()
        {
            var chartRect = new System.Drawing.Rectangle(100, 50, 600, 300);
            var cutoff = TimeSpan.Zero;
            var timeRange = TimeSpan.FromMinutes(100);
            var minTemp = 50.0f;
            var maxTemp = 100.0f;

            var sample = CreateSample(50, 75.0);
            var point = TemperatureHistoryChartCalculator.MapSampleToPoint(sample, chartRect, cutoff, timeRange, minTemp, maxTemp);

            Assert.True(point.HasValue);
            Assert.Equal(400.0f, point.Value.X, 1);
            Assert.Equal(200.0f, point.Value.Y, 1);
        }

        [Fact]
        public void MapSampleToPoint_GapSample_ReturnsNull()
        {
            var chartRect = new System.Drawing.Rectangle(100, 50, 600, 300);
            var cutoff = TimeSpan.Zero;
            var timeRange = TimeSpan.FromMinutes(100);
            var minTemp = 50.0f;
            var maxTemp = 100.0f;

            var sample = CreateSample(50, null);
            var point = TemperatureHistoryChartCalculator.MapSampleToPoint(sample, chartRect, cutoff, timeRange, minTemp, maxTemp);

            Assert.False(point.HasValue);
        }

        [Fact]
        public void MapSampleToPoint_ClampsToChartBounds()
        {
            var chartRect = new System.Drawing.Rectangle(100, 50, 600, 300);
            var cutoff = TimeSpan.Zero;
            var timeRange = TimeSpan.FromMinutes(100);
            var minTemp = 50.0f;
            var maxTemp = 100.0f;

            var sample = CreateSample(-10, 120.0);
            var point = TemperatureHistoryChartCalculator.MapSampleToPoint(sample, chartRect, cutoff, timeRange, minTemp, maxTemp);

            Assert.True(point.HasValue);
            Assert.Equal(chartRect.Left, point.Value.X);
            Assert.Equal(chartRect.Top, point.Value.Y);
        }

        [Fact]
        public void GetVisibleSamples_ReturnsOnlySamplesWithinRange()
        {
            var now = TimeSpan.FromMinutes(200);
            var snapshot = new List<TemperatureHistorySample>
            {
                CreateSample(50, 50.0),
                CreateSample(100, 60.0),
                CreateSample(150, 70.0),
                CreateSample(200, 80.0)
            };

            var visible = TemperatureHistoryChartCalculator.GetVisibleSamples(snapshot, now).ToList();

            Assert.Equal(3, visible.Count);
            Assert.Equal(100, visible[0].MonotonicTimestamp.TotalMinutes);
            Assert.Equal(150, visible[1].MonotonicTimestamp.TotalMinutes);
            Assert.Equal(200, visible[2].MonotonicTimestamp.TotalMinutes);
        }

        [Fact]
        public void GetVisibleSamples_ExcludesSamplesOlderThan100Minutes()
        {
            var now = TimeSpan.FromMinutes(200);
            var snapshot = new List<TemperatureHistorySample>
            {
                CreateSample(50, 50.0),
                CreateSample(99, 55.0),
                CreateSample(100, 60.0),
                CreateSample(101, 65.0)
            };

            var visible = TemperatureHistoryChartCalculator.GetVisibleSamples(snapshot, now).ToList();

            Assert.Equal(2, visible.Count);
            Assert.Equal(100, visible[0].MonotonicTimestamp.TotalMinutes);
        }

        [Fact]
        public void GetVisibleSamples_IncludesSampleExactlyAtBoundary()
        {
            var now = TimeSpan.FromMinutes(200);
            var snapshot = new List<TemperatureHistorySample>
            {
                CreateSample(100, 60.0)
            };

            var visible = TemperatureHistoryChartCalculator.GetVisibleSamples(snapshot, now).ToList();

            Assert.Single(visible);
            Assert.Equal(100, visible[0].MonotonicTimestamp.TotalMinutes);
        }

        [Fact]
        public void GetVisibleSamples_EmptyHistory_ReturnsEmpty()
        {
            var now = TimeSpan.FromMinutes(200);
            var snapshot = new List<TemperatureHistorySample>();

            var visible = TemperatureHistoryChartCalculator.GetVisibleSamples(snapshot, now).ToList();

            Assert.Empty(visible);
        }

        [Fact]
        public void ScaleForDpi_96Dpi_ReturnsSameValue()
        {
            Assert.Equal(10, TemperatureHistoryChartCalculator.ScaleForDpi(10, 96f));
            Assert.Equal(100, TemperatureHistoryChartCalculator.ScaleForDpi(100, 96f));
            Assert.Equal(0, TemperatureHistoryChartCalculator.ScaleForDpi(0, 96f));
        }

        [Fact]
        public void ScaleForDpi_144Dpi_ReturnsScaledValue()
        {
            Assert.Equal(15, TemperatureHistoryChartCalculator.ScaleForDpi(10, 144f));
            Assert.Equal(150, TemperatureHistoryChartCalculator.ScaleForDpi(100, 144f));
            Assert.Equal(0, TemperatureHistoryChartCalculator.ScaleForDpi(0, 144f));
        }

        [Fact]
        public void ScaleForDpi_192Dpi_ReturnsScaledValue()
        {
            Assert.Equal(20, TemperatureHistoryChartCalculator.ScaleForDpi(10, 192f));
            Assert.Equal(200, TemperatureHistoryChartCalculator.ScaleForDpi(100, 192f));
            Assert.Equal(0, TemperatureHistoryChartCalculator.ScaleForDpi(0, 192f));
        }

        [Fact]
        public void ScaleForDpi_Float_96Dpi_ReturnsSameValue()
        {
            Assert.Equal(10.0f, TemperatureHistoryChartCalculator.ScaleForDpi(10.0f, 96f));
            Assert.Equal(100.0f, TemperatureHistoryChartCalculator.ScaleForDpi(100.0f, 96f));
        }

        [Fact]
        public void ScaleForDpi_Float_144Dpi_ReturnsScaledValue()
        {
            Assert.Equal(15.0f, TemperatureHistoryChartCalculator.ScaleForDpi(10.0f, 144f));
            Assert.Equal(150.0f, TemperatureHistoryChartCalculator.ScaleForDpi(100.0f, 144f));
        }

        [Fact]
        public void ScaleForDpi_Float_192Dpi_ReturnsScaledValue()
        {
            Assert.Equal(20.0f, TemperatureHistoryChartCalculator.ScaleForDpi(10.0f, 192f));
            Assert.Equal(200.0f, TemperatureHistoryChartCalculator.ScaleForDpi(100.0f, 192f));
        }
    }
}