using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using BlackIceGPUTemp.Logging;
using BlackIceGPUTemp.Settings;

namespace BlackIceGPUTemp.UI
{
    internal sealed class AboutForm : Form
    {
        private const int FormWidth = 420;
        private const int FormHeight = 270;

        private const float RegularFontSize = 10f;
        private const float BoldFontSize = 16f;

        private const int AppIconSize = 48;

        private const int ContentPadding = 24;
        private const int IconRightMargin = 16;
        private const int LicenseBottomMargin = 16;
        private const int HeaderBottomMargin = 12;
        private const int DescriptionBottomMargin = 12;
        private const int NameLabelBottomMargin = 2;

        private readonly TemperatureHistoryTheme _theme;
        private readonly Font _fontRegular10;
        private readonly Font _fontBold16;
        private Bitmap? _iconBitmap;

        public AboutForm(TemperatureHistoryTheme theme = TemperatureHistoryTheme.Light)
        {
            _theme = theme;
            _fontRegular10 = new Font("Segoe UI", RegularFontSize, FontStyle.Regular, GraphicsUnit.Point);
            _fontBold16 = new Font("Segoe UI", BoldFontSize, FontStyle.Bold, GraphicsUnit.Point);

            Text = "About Black Ice GPU Temp";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Size = new System.Drawing.Size(FormWidth, FormHeight);
            MinimumSize = Size;
            MaximumSize = Size;
            Font = _fontRegular10;

            var assembly = Assembly.GetExecutingAssembly();

            string version = GetVersion(assembly);
            string description = "GPU temperature monitoring app for Windows";
            string license = "Licensed under the MIT License";

            Icon? appIcon = null;
            try
            {
                const string resourceName = "BlackIceGPUTemp.BlackIceGPUTempIcon.ico";
                using (var stream = assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream != null)
                    {
                        appIcon = new Icon(stream);
                        Icon = appIcon;
                        _iconBitmap = appIcon.ToBitmap();
                    }
                }
            }
            catch
            {
            }

            var headerLayout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 2,
                Margin = new Padding(0, 0, 0, HeaderBottomMargin)
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, AppIconSize));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var iconBox = new PictureBox
            {
                Image = _iconBitmap,
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(AppIconSize, AppIconSize),
                Margin = new Padding(0, 0, IconRightMargin, 0)
            };
            headerLayout.Controls.Add(iconBox, 0, 0);
            headerLayout.SetRowSpan(iconBox, 2);

            var nameLabel = new Label
            {
                Text = "Black Ice GPU Temp",
                Font = _fontBold16,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, NameLabelBottomMargin)
            };
            headerLayout.Controls.Add(nameLabel, 1, 0);

            var versionLabel = new Label
            {
                Text = $"Version {version}",
                Font = _fontRegular10,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 0)
            };
            headerLayout.Controls.Add(versionLabel, 1, 1);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(ContentPadding),
                ColumnCount = 1,
                RowCount = 5,
                AutoSize = true
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            layout.Controls.Add(headerLayout, 0, 0);

            var descLabel = new Label
            {
                Text = description,
                Font = _fontRegular10,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, DescriptionBottomMargin)
            };
            layout.Controls.Add(descLabel, 0, 1);

            var licenseLabel = new Label
            {
                Text = license,
                Font = _fontRegular10,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, LicenseBottomMargin)
            };
            layout.Controls.Add(licenseLabel, 0, 2);

            var linkLabel = new LinkLabel
            {
                Text = "GitHub repository",
                Font = _fontRegular10,
                AutoSize = true,
                LinkArea = new LinkArea(0, 17),
                Margin = new Padding(0, 0, 0, 0)
            };
            linkLabel.LinkClicked += OnLinkClicked;
            layout.Controls.Add(linkLabel, 0, 3);

            Controls.Add(layout);

            ApplyTheme();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _fontRegular10?.Dispose();
                _fontBold16?.Dispose();
                _iconBitmap?.Dispose();
            }
            base.Dispose(disposing);
        }

        private void ApplyTheme()
        {
            Color backColor;
            Color textColor;
            Color linkColor;
            Color activeLinkColor;
            Color visitedLinkColor;

            if (_theme == TemperatureHistoryTheme.Dark)
            {
                backColor = ColorTranslator.FromHtml("#1E1E1E");
                textColor = ColorTranslator.FromHtml("#D4D4D4");
                linkColor = ColorTranslator.FromHtml("#9CDCFE");
                activeLinkColor = Color.White;
                visitedLinkColor = ColorTranslator.FromHtml("#B39DDB");
            }
            else
            {
                backColor = SystemColors.Window;
                textColor = SystemColors.WindowText;
                linkColor = SystemColors.HotTrack;
                activeLinkColor = SystemColors.HotTrack;
                visitedLinkColor = SystemColors.HotTrack;
            }

            BackColor = backColor;
            ForeColor = textColor;

            foreach (Control control in Controls)
            {
                ApplyThemeToControl(control, backColor, textColor, linkColor, activeLinkColor, visitedLinkColor);
            }
        }

        private void ApplyThemeToControl(Control control, Color backColor, Color textColor, Color linkColor, Color activeLinkColor, Color visitedLinkColor)
        {
            if (control is LinkLabel linkLabel)
            {
                linkLabel.BackColor = backColor;
                linkLabel.LinkColor = linkColor;
                linkLabel.ActiveLinkColor = activeLinkColor;
                linkLabel.VisitedLinkColor = visitedLinkColor;
            }
            else if (control is Label label)
            {
                label.BackColor = backColor;
                label.ForeColor = textColor;
            }
            else if (control is TableLayoutPanel panel)
            {
                panel.BackColor = backColor;
                foreach (Control child in panel.Controls)
                {
                    ApplyThemeToControl(child, backColor, textColor, linkColor, activeLinkColor, visitedLinkColor);
                }
            }
            else
            {
                control.BackColor = backColor;
                control.ForeColor = textColor;
                foreach (Control child in control.Controls)
                {
                    ApplyThemeToControl(child, backColor, textColor, linkColor, activeLinkColor, visitedLinkColor);
                }
            }
        }

        private static string GetVersion(Assembly assembly)
        {
            var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            if (informationalVersion != null && !string.IsNullOrEmpty(informationalVersion.InformationalVersion))
            {
                string version = informationalVersion.InformationalVersion;
                int plusIndex = version.IndexOf('+');
                if (plusIndex >= 0)
                {
                    version = version.Substring(0, plusIndex);
                }
                return version;
            }
            return assembly.GetName().Version?.ToString() ?? "Unknown";
        }

        private void OnLinkClicked(object? sender, LinkLabelLinkClickedEventArgs e)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "https://github.com/BlackIceApps/BlackIceGPUTemp",
                    UseShellExecute = true,
                    Verb = "open"
                };
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Logger.LogError("Failed to open GitHub repository link", ex);
                MessageBox.Show(
                    $"Failed to open link: {ex.Message}",
                    "Black Ice GPU Temp",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }
}