using System;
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

        private const int XAxisLabelHeight = 30;

        private const int ThemeIconMargin = 8;

        private const int ThemeButtonSize = 28;

        private readonly TemperatureHistoryBuffer _historyBuffer;
        private bool _allowClose = false;
        private readonly TemperatureHistoryChartRenderer _renderer;
        private TemperatureHistoryMenuRenderer _menuRenderer;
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
            _menuRenderer = new TemperatureHistoryMenuRenderer(TemperatureHistoryTheme.Light);
            _menuStrip.Renderer = _menuRenderer;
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
                    _menuRenderer = new TemperatureHistoryMenuRenderer(value);
                    _menuStrip.Renderer = _menuRenderer;
                    ApplyFormBackground();
                    _menuStrip.Invalidate();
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
            _renderer.DrawAxes(graphics, chartRect, visibleSamples, now, timeRange, dpi);
            _renderer.DrawTemperatureLine(graphics, chartRect, visibleSamples, now, timeRange, dpi);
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
            int scaledYAxisLabelWidth = TemperatureHistoryChartCalculator.ScaleForDpi(TemperatureHistoryChartRenderer.YAxisLabelWidth, dpi);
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
    }
}