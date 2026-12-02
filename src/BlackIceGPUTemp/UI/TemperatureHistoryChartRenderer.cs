using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using BlackIceGPUTemp.Monitoring.History;
using BlackIceGPUTemp.Settings;

namespace BlackIceGPUTemp.UI
{
    internal sealed class TemperatureHistoryChartRenderer
    {
        private const int GridLineCount = 5;

        private const float GridPenWidth = 1f;

        private const int ThemeButtonCornerRadius = 5;

        private const int ThemeIconFontSize = 12;

        private const int EmptyStateFontSize = 12;

        private const int AxisTickLength = 5;
        private const int YAxisLabelOffset = 5;
        private const int XAxisLabelOffset = 8;
        private const float AxisPenWidth = 1f;
        private const float TemperatureLinePenWidth = 1f;
        internal const int YAxisLabelWidth = 42;

        private const int TimeLabelSecondsThresholdMinutes = 2;
        private const int TimeLabelMinutesThresholdMinutes = 5;

        private const int AxisLabelFontSize = 8;

        private static readonly Color LightThemeButtonBackground = Color.FromArgb(240, 240, 240);

        private static readonly Color LightThemeButtonBorder = Color.FromArgb(180, 180, 180);

        private static readonly Color DarkThemeButtonBackground = Color.FromArgb(60, 60, 60);

        private static readonly Color DarkThemeButtonBorder = Color.FromArgb(100, 100, 100);

        private TemperatureHistoryTheme _theme;

        private ThemePalette _palette;

        public TemperatureHistoryChartRenderer(TemperatureHistoryTheme theme)
        {
            _theme = theme;
            _palette = ThemePalette.GetDefault(_theme);
        }

        public TemperatureHistoryTheme Theme
        {
            get => _theme;
            set
            {
                if (_theme != value)
                {
                    _theme = value;
                    _palette = ThemePalette.GetDefault(_theme);
                }
            }
        }

        public Color FormBackground => _palette.FormBackground;

        public void DrawThemeIcon(Graphics graphics, Rectangle themeIconRect, float dpi)
        {
            string iconText = _theme == TemperatureHistoryTheme.Light ? "☽" : "☀";

            int scaledCornerRadius = TemperatureHistoryChartCalculator.ScaleForDpi(ThemeButtonCornerRadius, dpi);

            using (var font = new Font("Segoe UI Symbol", ThemeIconFontSize, FontStyle.Regular, GraphicsUnit.Point))
            {
                Color buttonBackColor;
                Color buttonBorderColor;
                Color textColor = _palette.AxesAndText;

                if (_theme == TemperatureHistoryTheme.Light)
                {
                    buttonBackColor = LightThemeButtonBackground;
                    buttonBorderColor = LightThemeButtonBorder;
                }
                else
                {
                    buttonBackColor = DarkThemeButtonBackground;
                    buttonBorderColor = DarkThemeButtonBorder;
                }

                using (var backBrush = new SolidBrush(buttonBackColor))
                using (var borderPen = new Pen(buttonBorderColor, TemperatureHistoryChartCalculator.ScaleForDpi(1f, dpi)))
                using (var textBrush = new SolidBrush(textColor))
                using (var path = new GraphicsPath())
                {
                    float radius = scaledCornerRadius;
                    float diameter = radius * 2;
                    RectangleF rect = themeIconRect;

                    path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
                    path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
                    path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
                    path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
                    path.CloseFigure();

                    graphics.FillPath(backBrush, path);
                    graphics.DrawPath(borderPen, path);

                    var textSize = graphics.MeasureString(iconText, font);
                    float x = themeIconRect.Left + (themeIconRect.Width - textSize.Width) / 2;
                    float y = themeIconRect.Top + (themeIconRect.Height - textSize.Height) / 2;
                    graphics.DrawString(iconText, font, textBrush, x, y);
                }
            }
        }

        public void DrawEmptyState(Graphics graphics, Size clientSize)
        {
            using (var font = new Font(FontFamily.GenericSansSerif, EmptyStateFontSize, FontStyle.Regular))
            using (var brush = new SolidBrush(_palette.EmptyStateText))
            {
                var text = "No temperature data available";
                var textSize = graphics.MeasureString(text, font);
                var x = (clientSize.Width - textSize.Width) / 2;
                var y = (clientSize.Height - textSize.Height) / 2;
                graphics.DrawString(text, font, brush, x, y);
            }
        }

        public void DrawBackground(Graphics graphics, Rectangle chartRect)
        {
            using (var brush = new SolidBrush(_palette.ChartAreaBackground))
            {
                graphics.FillRectangle(brush, chartRect);
            }
        }

        public void DrawGridLines(Graphics graphics, Rectangle chartRect, float dpi)
        {
            float scaledGridPenWidth = TemperatureHistoryChartCalculator.ScaleForDpi(GridPenWidth, dpi);
            using (var pen = new Pen(_palette.GridLines, scaledGridPenWidth))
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

        public void DrawAxes(Graphics graphics, Rectangle chartRect, IReadOnlyList<TemperatureHistorySample> visibleSamples, TimeSpan now, TimeSpan timeRange, float dpi)
        {
            float scaledAxisPenWidth = TemperatureHistoryChartCalculator.ScaleForDpi(AxisPenWidth, dpi);
            int scaledTickLength = TemperatureHistoryChartCalculator.ScaleForDpi(AxisTickLength, dpi);
            int scaledYAxisLabelOffset = TemperatureHistoryChartCalculator.ScaleForDpi(YAxisLabelOffset, dpi);
            int scaledXAxisLabelOffset = TemperatureHistoryChartCalculator.ScaleForDpi(XAxisLabelOffset, dpi);
            int scaledYAxisLabelWidth = TemperatureHistoryChartCalculator.ScaleForDpi(YAxisLabelWidth, dpi);

            using (var pen = new Pen(_palette.AxesAndText, scaledAxisPenWidth))
            using (var font = new Font(FontFamily.GenericSansSerif, AxisLabelFontSize, FontStyle.Regular))
            using (var brush = new SolidBrush(_palette.AxesAndText))
            {
                graphics.DrawLine(pen, chartRect.Left, chartRect.Top, chartRect.Left, chartRect.Bottom);
                graphics.DrawLine(pen, chartRect.Left, chartRect.Bottom, chartRect.Right, chartRect.Bottom);

                var (minTemp, maxTemp) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(visibleSamples);

                for (int i = 0; i <= GridLineCount; i++)
                {
                    float temp = minTemp + (maxTemp - minTemp) * i / GridLineCount;
                    float y = chartRect.Bottom - (chartRect.Height * i / (float)GridLineCount);
                    graphics.DrawLine(pen, chartRect.Left - scaledTickLength, y, chartRect.Left, y);

                    var label = temp.ToString("F0") + "°C";
                    var labelSize = graphics.MeasureString(label, font);
                    graphics.DrawString(label, font, brush, chartRect.Left - scaledYAxisLabelWidth + scaledYAxisLabelOffset, y - labelSize.Height / 2);
                }

                for (int i = 0; i <= GridLineCount; i++)
                {
                    float x = chartRect.Left + (chartRect.Width * i / (float)GridLineCount);
                    graphics.DrawLine(pen, x, chartRect.Bottom, x, chartRect.Bottom + scaledTickLength);

                    var timeOffset = TimeSpan.FromMinutes(
                        timeRange.TotalMinutes *
                        (GridLineCount - i) / (double)GridLineCount);
                    var label = FormatTimeLabel(timeOffset, timeRange.TotalMinutes);
                    if (i == GridLineCount)
                    {
                        label = "Now";
                    }
                    var labelSize = graphics.MeasureString(label, font);
                    graphics.DrawString(label, font, brush, x - labelSize.Width / 2, chartRect.Bottom + scaledXAxisLabelOffset);
                }
            }
        }

        private string FormatTimeLabel(TimeSpan timeOffset, double totalRangeMinutes)
        {
            if (totalRangeMinutes <= TimeLabelSecondsThresholdMinutes)
            {
                return $"-{timeOffset.TotalSeconds:F1}s";
            }
            if (totalRangeMinutes <= TimeLabelMinutesThresholdMinutes)
            {
                return $"-{timeOffset.TotalMinutes:F1}min";
            }
            return $"-{timeOffset.TotalMinutes:F0}min";
        }

        public void DrawTemperatureLine(Graphics graphics, Rectangle chartRect, IReadOnlyList<TemperatureHistorySample> visibleSamples, TimeSpan now, TimeSpan timeRange, float dpi)
        {
            var (minTemp, maxTemp) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(visibleSamples);
            var cutoff = now - timeRange;

            float scaledTemperatureLinePenWidth = TemperatureHistoryChartCalculator.ScaleForDpi(TemperatureLinePenWidth, dpi);
            using (var pen = new Pen(_palette.TemperatureLine, scaledTemperatureLinePenWidth))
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

        private sealed class ThemePalette
        {
            public Color FormBackground { get; }

            public Color ChartAreaBackground { get; }

            public Color AxesAndText { get; }

            public Color GridLines { get; }

            public Color TemperatureLine { get; }

            public Color EmptyStateText { get; }

            private ThemePalette(
                Color formBackground,
                Color chartAreaBackground,
                Color axesAndText,
                Color gridLines,
                Color temperatureLine,
                Color emptyStateText)
            {
                FormBackground = formBackground;
                ChartAreaBackground = chartAreaBackground;
                AxesAndText = axesAndText;
                GridLines = gridLines;
                TemperatureLine = temperatureLine;
                EmptyStateText = emptyStateText;
            }

            public static ThemePalette GetDefault(TemperatureHistoryTheme theme)
            {
                return theme switch
                {
                    TemperatureHistoryTheme.Dark => new ThemePalette(
                        ColorTranslator.FromHtml("#1E1E1E"),
                        ColorTranslator.FromHtml("#252526"),
                        ColorTranslator.FromHtml("#D4D4D4"),
                        ColorTranslator.FromHtml("#414141"),
                        ColorTranslator.FromHtml("#FF7777"),
                        ColorTranslator.FromHtml("#D4D4D4")),
                    _ => new ThemePalette(
                        SystemColors.Window,
                        Color.White,
                        Color.Black,
                        Color.LightGray,
                        Color.Red,
                        Color.Gray)
                };
            }
        }
    }
}