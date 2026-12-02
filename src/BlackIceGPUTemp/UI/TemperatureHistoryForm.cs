using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using BlackIceGPUTemp.Logging;
using BlackIceGPUTemp.Monitoring.History;
using BlackIceGPUTemp.Settings;

namespace BlackIceGPUTemp.UI
{
    internal sealed class TemperatureHistoryForm : Form
    {
        private const int InitialWidth = 460;
        private const int InitialHeight = 230;

        private const int MarginLeft = 8;
        private const int MarginRight = 44;
        private const int MarginTop = 20;
        private const int MarginBottom = 10;

        private const int YAxisLabelWidth = 42;
        private const int XAxisLabelHeight = 30;

        private const int GridLineCount = 5;

        private const int AxisTickLength = 5;
        private const int YAxisLabelOffset = 5;
        private const int XAxisLabelOffset = 8;

        private const float AxisPenWidth = 1f;
        private const float TemperatureLinePenWidth = 1f;

        private const int ThemeIconMargin = 8;

        private const int ThemeButtonSize = 28;

        private const int TimeLabelSecondsThresholdMinutes = 2;
        private const int TimeLabelMinutesThresholdMinutes = 5;

        private const int AxisLabelFontSize = 8;

        private readonly TemperatureHistoryBuffer _historyBuffer;
        private bool _allowClose = false;
        private TemperatureHistoryChartRenderer _renderer;
        private Rectangle _themeIconRect;
        private MenuStrip _menuStrip;
        private ToolStripMenuItem _startupMenuItem;
        private ToolStripMenuItem _startMinimizedMenuItem;

        public event EventHandler? ThemeChanged;
        public event EventHandler? ExitRequested;
        public event Action<bool>? StartupToggleRequested;
        public event Action<bool>? StartMinimizedToggleRequested;

        public TemperatureHistoryForm(TemperatureHistoryBuffer historyBuffer)
        {
            _historyBuffer = historyBuffer ?? throw new ArgumentNullException(nameof(historyBuffer));

            Text = "Black Ice GPU Temp";
            Size = new System.Drawing.Size(InitialWidth, InitialHeight);
            ShowInTaskbar = true;
            TopMost = false;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            DoubleBuffered = true;

            LoadFormIcon();

            _menuStrip = new MenuStrip();

            var fileMenu = new ToolStripMenuItem("File");
            var resetStatsItem = new ToolStripMenuItem("Reset stats");
            resetStatsItem.Click += (_, _) =>
            {
                _historyBuffer.Clear();
                Invalidate();
            };
            fileMenu.DropDownItems.Add(resetStatsItem);

            var openSettingsFolderItem = new ToolStripMenuItem("Open settings folder");
            openSettingsFolderItem.Click += OnOpenSettingsFolderClick;
            fileMenu.DropDownItems.Add(openSettingsFolderItem);

            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);
            fileMenu.DropDownItems.Add(exitItem);

            _menuStrip.Items.Add(fileMenu);

            var optionsMenu = new ToolStripMenuItem("Options");
            _startupMenuItem = new ToolStripMenuItem("Start with Windows");
            _startupMenuItem.CheckOnClick = true;
            _startupMenuItem.Click += (_, _) => StartupToggleRequested?.Invoke(_startupMenuItem.Checked);
            optionsMenu.DropDownItems.Add(_startupMenuItem);

            _startMinimizedMenuItem = new ToolStripMenuItem("Start minimized");
            _startMinimizedMenuItem.CheckOnClick = true;
            _startMinimizedMenuItem.Click += (_, _) => StartMinimizedToggleRequested?.Invoke(_startMinimizedMenuItem.Checked);
            optionsMenu.DropDownItems.Add(_startMinimizedMenuItem);

            _menuStrip.Items.Add(optionsMenu);

            var helpMenu = new ToolStripMenuItem("Help");
            var githubItem = new ToolStripMenuItem("GitHub repository");
            githubItem.Click += (_, _) => OpenUrl("https://github.com/BlackIceApps/BlackIceGPUTemp");
            helpMenu.DropDownItems.Add(githubItem);

            var reportBugItem = new ToolStripMenuItem("Report a bug");
            reportBugItem.Click += (_, _) => OpenUrl("https://github.com/BlackIceApps/BlackIceGPUTemp/issues/new");
            helpMenu.DropDownItems.Add(reportBugItem);

            helpMenu.DropDownItems.Add(new ToolStripSeparator());

            var aboutItem = new ToolStripMenuItem("About");
            aboutItem.Click += (_, _) =>
            {
                using (var aboutForm = new AboutForm(Theme))
                {
                    aboutForm.ShowDialog(this);
                }
            };
            helpMenu.DropDownItems.Add(aboutItem);
            _menuStrip.Items.Add(helpMenu);
            Controls.Add(_menuStrip);

            _renderer = new TemperatureHistoryChartRenderer(TemperatureHistoryTheme.Light);
            ApplyFormBackground();
        }

        private void LoadFormIcon()
        {
            const string resourceName = "BlackIceGPUTemp.BlackIceGPUTempIcon.ico";
            var assembly = Assembly.GetExecutingAssembly();
            try
            {
                using (var stream = assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        Logger.LogWarn($"Embedded resource '{resourceName}' not found in assembly '{assembly.FullName}'.");
                        return;
                    }
                    Icon = new Icon(stream);
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarn($"Failed to load form icon from embedded resource '{resourceName}': {ex.Message}");
            }
        }

        public TemperatureHistoryTheme Theme
        {
            get => _renderer.Theme;
            set
            {
                if (_renderer.Theme != value)
                {
                    _renderer.Theme = value;
                    ApplyFormBackground();
                    Invalidate();
                    ThemeChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        private void ApplyFormBackground()
        {
            BackColor = _renderer.FormBackground;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float dpi = DeviceDpi;

            _themeIconRect = GetThemeIconRectangle(dpi);

            var snapshot = _historyBuffer.GetSnapshot(out var now);
            if (snapshot.Count == 0)
            {
                _renderer.DrawEmptyState(graphics, ClientSize);
                _renderer.DrawThemeIcon(graphics, _themeIconRect, dpi);
                return;
            }

            var chartRect = GetChartRectangle(dpi);
            if (chartRect.Width <= 0 || chartRect.Height <= 0)
            {
                _renderer.DrawThemeIcon(graphics, _themeIconRect, dpi);
                return;
            }

            var timeRange = TemperatureHistoryChartCalculator.CalculateVisibleTimeRange(snapshot, now);
            var visibleSamples = TemperatureHistoryChartCalculator.GetVisibleSamples(snapshot, now).ToList();

            _renderer.DrawBackground(graphics, chartRect);
            _renderer.DrawGridLines(graphics, chartRect, dpi);
            DrawAxes(graphics, chartRect, visibleSamples, now, timeRange, dpi);
            DrawTemperatureLine(graphics, chartRect, visibleSamples, now, timeRange, dpi);
            _renderer.DrawThemeIcon(graphics, _themeIconRect, dpi);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);

            if (e.Button == MouseButtons.Left && _themeIconRect.Contains(e.Location))
            {
                Theme = _renderer.Theme == TemperatureHistoryTheme.Light ? TemperatureHistoryTheme.Dark : TemperatureHistoryTheme.Light;
            }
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

        private void OnOpenSettingsFolderClick(object? sender, EventArgs e)
        {
            try
            {
                string settingsDirectory = AppSettingsStore.GetSettingsDirectory();
                if (!Directory.Exists(settingsDirectory))
                {
                    Directory.CreateDirectory(settingsDirectory);
                }

                var processStartInfo = new ProcessStartInfo
                {
                    FileName = settingsDirectory,
                    UseShellExecute = true,
                    Verb = "open"
                };
                Process.Start(processStartInfo);
            }
            catch (Exception ex)
            {
                Logger.LogError("Failed to open settings folder", ex);
                MessageBox.Show(
                    $"Failed to open settings folder: {ex.Message}",
                    "Black Ice GPU Temp",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void OpenUrl(string url)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true,
                    Verb = "open"
                };
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Logger.LogError($"Failed to open URL: {url}", ex);
                MessageBox.Show(
                    $"Failed to open link: {ex.Message}",
                    "Black Ice GPU Temp",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        internal void SetStartupChecked(bool enabled)
        {
            if (_startupMenuItem != null && _startupMenuItem.Checked != enabled)
            {
                _startupMenuItem.Checked = enabled;
            }
        }

        internal void SetStartupEnabled(bool enabled)
        {
            if (_startupMenuItem != null)
            {
                _startupMenuItem.Enabled = enabled;
            }
        }

        internal void SetStartMinimizedChecked(bool enabled)
        {
            if (_startMinimizedMenuItem != null && _startMinimizedMenuItem.Checked != enabled)
            {
                _startMinimizedMenuItem.Checked = enabled;
            }
        }

        private Rectangle GetChartRectangle(float dpi)
        {
            int scaledMarginLeft = TemperatureHistoryChartCalculator.ScaleForDpi(MarginLeft, dpi);
            int scaledMarginRight = TemperatureHistoryChartCalculator.ScaleForDpi(MarginRight, dpi);
            int scaledMarginTop = TemperatureHistoryChartCalculator.ScaleForDpi(MarginTop, dpi);
            int scaledMarginBottom = TemperatureHistoryChartCalculator.ScaleForDpi(MarginBottom, dpi);
            int scaledYAxisLabelWidth = TemperatureHistoryChartCalculator.ScaleForDpi(YAxisLabelWidth, dpi);
            int scaledXAxisLabelHeight = TemperatureHistoryChartCalculator.ScaleForDpi(XAxisLabelHeight, dpi);

            int menuHeight = _menuStrip != null ? _menuStrip.Height : 0;

            return new Rectangle(
                scaledMarginLeft + scaledYAxisLabelWidth,
                scaledMarginTop + menuHeight,
                ClientSize.Width - scaledMarginLeft - scaledYAxisLabelWidth - scaledMarginRight,
                ClientSize.Height - scaledMarginTop - menuHeight - scaledMarginBottom - scaledXAxisLabelHeight);
        }

        private Rectangle GetThemeIconRectangle(float dpi)
        {
            int scaledButtonSize = TemperatureHistoryChartCalculator.ScaleForDpi(ThemeButtonSize, dpi);
            int scaledMargin = TemperatureHistoryChartCalculator.ScaleForDpi(ThemeIconMargin, dpi);

            int menuHeight = _menuStrip != null ? _menuStrip.Height : 0;

            int x = ClientSize.Width - scaledMargin - scaledButtonSize;
            int y = menuHeight + scaledMargin;

            return new Rectangle(x, y, scaledButtonSize, scaledButtonSize);
        }

        private void DrawAxes(Graphics graphics, Rectangle chartRect, IReadOnlyList<TemperatureHistorySample> visibleSamples, TimeSpan now, TimeSpan timeRange, float dpi)
        {
            float scaledAxisPenWidth = TemperatureHistoryChartCalculator.ScaleForDpi(AxisPenWidth, dpi);
            int scaledTickLength = TemperatureHistoryChartCalculator.ScaleForDpi(AxisTickLength, dpi);
            int scaledYAxisLabelOffset = TemperatureHistoryChartCalculator.ScaleForDpi(YAxisLabelOffset, dpi);
            int scaledXAxisLabelOffset = TemperatureHistoryChartCalculator.ScaleForDpi(XAxisLabelOffset, dpi);
            int scaledYAxisLabelWidth = TemperatureHistoryChartCalculator.ScaleForDpi(YAxisLabelWidth, dpi);

            using (var pen = new Pen(_renderer.AxesAndText, scaledAxisPenWidth))
            using (var font = new Font(FontFamily.GenericSansSerif, AxisLabelFontSize, FontStyle.Regular))
            using (var brush = new SolidBrush(_renderer.AxesAndText))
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

        private void DrawTemperatureLine(Graphics graphics, Rectangle chartRect, IReadOnlyList<TemperatureHistorySample> visibleSamples, TimeSpan now, TimeSpan timeRange, float dpi)
        {
            var (minTemp, maxTemp) = TemperatureHistoryChartCalculator.CalculateTemperatureRange(visibleSamples);
            var cutoff = now - timeRange;

            float scaledTemperatureLinePenWidth = TemperatureHistoryChartCalculator.ScaleForDpi(TemperatureLinePenWidth, dpi);
            using (var pen = new Pen(_renderer.TemperatureLine, scaledTemperatureLinePenWidth))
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