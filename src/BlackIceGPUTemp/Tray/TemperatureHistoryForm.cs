using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using BlackIceGPUTemp.Monitoring.History;

namespace BlackIceGPUTemp.Tray
{
    internal sealed class TemperatureHistoryForm : Form
    {
        private const int InitialWidth = 800;
        private const int InitialHeight = 400;

        private const int MarginLeft = 60;
        private const int MarginRight = 20;
        private const int MarginTop = 20;
        private const int MarginBottom = 40;

        private const int YAxisLabelWidth = 50;
        private const int XAxisLabelHeight = 30;

        private const int GridLineCount = 5;

        private const int AxisTickLength = 5;
        private const int YAxisLabelOffset = 5;
        private const int XAxisLabelOffset = 8;

        private const float AxisPenWidth = 1f;
        private const float GridPenWidth = 1f;
        private const float TemperatureLinePenWidth = 2f;

        private readonly TemperatureHistoryBuffer _historyBuffer;
        private bool _allowClose = false;

        public TemperatureHistoryForm(TemperatureHistoryBuffer historyBuffer)
        {
            _historyBuffer = historyBuffer ?? throw new ArgumentNullException(nameof(historyBuffer));

            Text = "GPU Temperature History";
            Size = new System.Drawing.Size(InitialWidth, InitialHeight);
            ShowInTaskbar = true;
            TopMost = false;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float dpi = DeviceDpi;
            float dpiScale = dpi / 96f;

            var snapshot = _historyBuffer.GetSnapshot();
            if (snapshot.Count == 0)
            {
                DrawEmptyState(graphics);
                return;
            }

            var chartRect = GetChartRectangle(dpiScale);
            if (chartRect.Width <= 0 || chartRect.Height <= 0)
            {
                return;
            }

            var now = snapshot[snapshot.Count - 1].MonotonicTimestamp;
            var visibleSamples = TemperatureHistoryChartCalculator.GetVisibleSamples(snapshot, now).ToList();

            DrawBackground(graphics, chartRect);
            DrawGridLines(graphics, chartRect, dpiScale);
            DrawAxes(graphics, chartRect, visibleSamples, now, dpiScale);
            DrawTemperatureLine(graphics, chartRect, visibleSamples, now, dpiScale);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                Invalidate();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        }

        internal void AllowClose()
        {
            _allowClose = true;
        }

        private Rectangle GetChartRectangle(float dpiScale)
        {
            int scaledMarginLeft = (int)Math.Round(MarginLeft * dpiScale);
            int scaledMarginRight = (int)Math.Round(MarginRight * dpiScale);
            int scaledMarginTop = (int)Math.Round(MarginTop * dpiScale);
            int scaledMarginBottom = (int)Math.Round(MarginBottom * dpiScale);
            int scaledYAxisLabelWidth = (int)Math.Round(YAxisLabelWidth * dpiScale);
            int scaledXAxisLabelHeight = (int)Math.Round(XAxisLabelHeight * dpiScale);

            return new Rectangle(
                scaledMarginLeft + scaledYAxisLabelWidth,
                scaledMarginTop,
                ClientSize.Width - scaledMarginLeft - scaledYAxisLabelWidth - scaledMarginRight,
                ClientSize.Height - scaledMarginTop - scaledMarginBottom - scaledXAxisLabelHeight);
        }

        private void DrawEmptyState(Graphics graphics)
        {
            using (var font = new Font(FontFamily.GenericSansSerif, 12, FontStyle.Regular))
            using (var brush = new SolidBrush(Color.Gray))
            {
                var text = "No temperature data available";
                var textSize = graphics.MeasureString(text, font);
                var x = (ClientSize.Width - textSize.Width) / 2;
                var y = (ClientSize.Height - textSize.Height) / 2;
                graphics.DrawString(text, font, brush, x, y);
            }
        }

        private void DrawBackground(Graphics graphics, Rectangle chartRect)
        {
            using (var brush = new SolidBrush(Color.White))
            {
                graphics.FillRectangle(brush, chartRect);
            }
        }

        private void DrawGridLines(Graphics graphics, Rectangle chartRect, float dpiScale)
        {
            float scaledGridPenWidth = GridPenWidth * dpiScale;
            using (var pen = new Pen(Color.LightGray, scaledGridPenWidth))
            {
                for (int i = 1; i < GridLineCount; i++)
                {
                    float y = chartRect.Top + (chartRect.Height * i / (float)GridLineCount);
                    graphics.DrawLine(pen, chartRect.Left, y, chartRect.Right, y);
                }

                for (int i = 1; i < GridLineCount; i++)
                {
                    float x = chartRect.Left + (chartRect.Width * i / (float)GridLineCount);
                    graphics.DrawLine(pen, x, chartRect.Top, x, chartRect.Bottom);
                }
            }
        }

        private void DrawAxes(Graphics graphics, Rectangle chartRect, IReadOnlyList<TemperatureHistorySample> visibleSamples, TimeSpan now, float dpiScale)
        {
            float scaledAxisPenWidth = AxisPenWidth * dpiScale;
            int scaledTickLength = (int)Math.Round(AxisTickLength * dpiScale);
            int scaledYAxisLabelOffset = (int)Math.Round(YAxisLabelOffset * dpiScale);
            int scaledXAxisLabelOffset = (int)Math.Round(XAxisLabelOffset * dpiScale);

            using (var pen = new Pen(Color.Black, scaledAxisPenWidth))
            using (var font = new Font(FontFamily.GenericSansSerif, 8, FontStyle.Regular))
            using (var brush = new SolidBrush(Color.Black))
            {
                graphics.DrawLine(pen, chartRect.Left, chartRect.Top, chartRect.Left, chartRect.Bottom);
                graphics.DrawLine(pen, chartRect.Left, chartRect.Bottom, chartRect.Right, chartRect.Bottom);

                var (minTemp, maxTemp) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(visibleSamples);
                var timeRange = TimeSpan.FromMinutes(TemperatureHistoryChartCalculator.VisibleRangeMinutes);

                for (int i = 0; i <= GridLineCount; i++)
                {
                    float temp = minTemp + (maxTemp - minTemp) * i / GridLineCount;
                    float y = chartRect.Bottom - (chartRect.Height * i / (float)GridLineCount);
                    graphics.DrawLine(pen, chartRect.Left - scaledTickLength, y, chartRect.Left, y);

                    var label = temp.ToString("F0") + "°C";
                    var labelSize = graphics.MeasureString(label, font);
                    graphics.DrawString(label, font, brush, chartRect.Left - (int)Math.Round(YAxisLabelWidth * dpiScale) + scaledYAxisLabelOffset, y - labelSize.Height / 2);
                }

                for (int i = 0; i <= GridLineCount; i++)
                {
                    float x = chartRect.Left + (chartRect.Width * i / (float)GridLineCount);
                    graphics.DrawLine(pen, x, chartRect.Bottom, x, chartRect.Bottom + scaledTickLength);

                    var timeOffset = TimeSpan.FromMinutes(
                        TemperatureHistoryChartCalculator.VisibleRangeMinutes *
                        (GridLineCount - i) / (double)GridLineCount);
                    var label = $"-{timeOffset.TotalMinutes:F0}min";
                    if (i == GridLineCount)
                    {
                        label = "Now";
                    }
                    var labelSize = graphics.MeasureString(label, font);
                    graphics.DrawString(label, font, brush, x - labelSize.Width / 2, chartRect.Bottom + scaledXAxisLabelOffset);
                }
            }
        }

        private void DrawTemperatureLine(Graphics graphics, Rectangle chartRect, IReadOnlyList<TemperatureHistorySample> visibleSamples, TimeSpan now, float dpiScale)
        {
            var (minTemp, maxTemp) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(visibleSamples);
            var timeRange = TimeSpan.FromMinutes(TemperatureHistoryChartCalculator.VisibleRangeMinutes);
            var cutoff = now - timeRange;

            float scaledTemperatureLinePenWidth = TemperatureLinePenWidth * dpiScale;
            using (var pen = new Pen(Color.Red, scaledTemperatureLinePenWidth))
            {
                PointF? previousPoint = null;

                foreach (var sample in visibleSamples)
                {
                    if (!sample.TemperatureCelsius.HasValue)
                    {
                        previousPoint = null;
                        continue;
                    }

                    var point = TemperatureHistoryChartCalculator.MapSampleToPoint(sample, chartRect, cutoff, timeRange, minTemp, maxTemp);
                    if (!point.HasValue)
                    {
                        previousPoint = null;
                        continue;
                    }

                    var currentPoint = point.Value;

                    if (previousPoint.HasValue)
                    {
                        graphics.DrawLine(pen, previousPoint.Value, currentPoint);
                    }

                    previousPoint = currentPoint;
                }
            }
        }
    }
}