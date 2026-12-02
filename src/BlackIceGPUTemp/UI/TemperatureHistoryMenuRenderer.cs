using System.Drawing;
using System.Windows.Forms;
using BlackIceGPUTemp.Settings;

namespace BlackIceGPUTemp.UI
{
    internal sealed class TemperatureHistoryMenuRenderer : ToolStripProfessionalRenderer
    {
        private static readonly Color TextColor = ColorTranslator.FromHtml("#D4D4D4");
        private static readonly Color MenuBarBackColor = ColorTranslator.FromHtml("#1E1E1E");
        private static readonly Color DropDownBackColor = ColorTranslator.FromHtml("#252526");
        private static readonly Color SelectedBackColor = ColorTranslator.FromHtml("#094771");
        private static readonly Color SelectedBorderColor = ColorTranslator.FromHtml("#007ACC");
        private static readonly Color SeparatorColor = ColorTranslator.FromHtml("#3F3F46");
        private static readonly Color ImageMarginBackColor = ColorTranslator.FromHtml("#252526");
        private static readonly Color PressedBackColor = ColorTranslator.FromHtml("#007ACC");
        private static readonly Color PressedBorderColor = ColorTranslator.FromHtml("#005A9E");
        private static readonly Color CheckBackColor = ColorTranslator.FromHtml("#252526");
        private static readonly Color CheckSelectedBackColor = ColorTranslator.FromHtml("#094771");
        private static readonly Color OverflowButtonBackColor = ColorTranslator.FromHtml("#1E1E1E");

        private static readonly int SeparatorLeftMargin = 24;
        private static readonly int SeparatorRightMargin = 4;
        private static readonly int BoundsPixelCorrection = 1;
        private static readonly int CheckMarkPenWidth = 2;
        private static readonly int CheckMarkMargin = 3;

        private readonly DarkProfessionalColorTable _darkColorTable;
        private readonly ProfessionalColorTable _lightColorTable;
        private TemperatureHistoryTheme _theme;

        public TemperatureHistoryMenuRenderer(TemperatureHistoryTheme theme)
            : base(new DarkProfessionalColorTable())
        {
            _theme = theme;

            _darkColorTable = new DarkProfessionalColorTable();
            _lightColorTable = new LightProfessionalColorTable();

            UpdateRenderer();
        }

        public TemperatureHistoryTheme Theme
        {
            get => _theme;
            set
            {
                if (_theme != value)
                {
                    _theme = value;
                    UpdateRenderer();
                }
            }
        }

        private void UpdateRenderer()
        {
            ColorTable = _theme == TemperatureHistoryTheme.Dark ? _darkColorTable : _lightColorTable;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (_theme == TemperatureHistoryTheme.Dark)
            {
                e.TextColor = TextColor;
            }
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (_theme == TemperatureHistoryTheme.Dark)
            {
                var item = e.Item;
                var graphics = e.Graphics;
                var bounds = new Rectangle(Point.Empty, item.Size);

                if (item.Selected || item.Pressed)
                {
                    using (var brush = new SolidBrush(SelectedBackColor))
                    {
                        graphics.FillRectangle(brush, bounds);
                    }
                    using (var pen = new Pen(SelectedBorderColor))
                    {
                        graphics.DrawRectangle(pen, bounds.X, bounds.Y, bounds.Width - BoundsPixelCorrection, bounds.Height - BoundsPixelCorrection);
                    }
                }
                else
                {
                    using (var brush = new SolidBrush(item.IsOnDropDown ? DropDownBackColor : MenuBarBackColor))
                    {
                        graphics.FillRectangle(brush, bounds);
                    }
                }
            }
            else
            {
                base.OnRenderMenuItemBackground(e);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            if (_theme == TemperatureHistoryTheme.Dark)
            {
                var graphics = e.Graphics;
                var bounds = new Rectangle(0, 0, e.Item.Width, e.Item.Height);
                int y = bounds.Height / 2;

                using (var pen = new Pen(SeparatorColor))
                {
                    graphics.DrawLine(pen, SeparatorLeftMargin, y, bounds.Width - SeparatorRightMargin, y);
                }
            }
            else
            {
                base.OnRenderSeparator(e);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (_theme == TemperatureHistoryTheme.Dark)
            {
                var graphics = e.Graphics;
                var bounds = new Rectangle(Point.Empty, e.ToolStrip.Size);

                if (e.ToolStrip is MenuStrip)
                {
                    using (var pen = new Pen(SeparatorColor))
                    {
                        graphics.DrawLine(pen, 0, bounds.Bottom - BoundsPixelCorrection, bounds.Width, bounds.Bottom - BoundsPixelCorrection);
                    }
                }
                else if (e.ToolStrip is ToolStripDropDown)
                {
                    using (var pen = new Pen(SeparatorColor))
                    {
                        graphics.DrawRectangle(pen, 0, 0, bounds.Width - BoundsPixelCorrection, bounds.Height - BoundsPixelCorrection);
                    }
                }
            }
            else
            {
                base.OnRenderToolStripBorder(e);
            }
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            if (_theme == TemperatureHistoryTheme.Dark)
            {
                var graphics = e.Graphics;
                var bounds = e.AffectedBounds;

                using (var brush = new SolidBrush(ImageMarginBackColor))
                {
                    graphics.FillRectangle(brush, bounds);
                }

                using (var pen = new Pen(SeparatorColor))
                {
                    graphics.DrawLine(pen, bounds.Right - BoundsPixelCorrection, bounds.Top, bounds.Right - BoundsPixelCorrection, bounds.Bottom);
                }
            }
            else
            {
                base.OnRenderImageMargin(e);
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            if (_theme == TemperatureHistoryTheme.Dark)
            {
                e.ArrowColor = TextColor;
            }
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            if (_theme == TemperatureHistoryTheme.Dark)
            {
                var graphics = e.Graphics;
                var bounds = e.ImageRectangle;

                using (var pen = new Pen(TextColor, CheckMarkPenWidth))
                {
                    int margin = CheckMarkMargin;
                    graphics.DrawLine(pen,
                        bounds.Left + margin,
                        bounds.Top + bounds.Height / 2,
                        bounds.Left + bounds.Width / 2 - 1,
                        bounds.Bottom - margin);
                    graphics.DrawLine(pen,
                        bounds.Left + bounds.Width / 2 - 1,
                        bounds.Bottom - margin,
                        bounds.Right - margin,
                        bounds.Top + margin);
                }
            }
            else
            {
                base.OnRenderItemCheck(e);
            }
        }

        private sealed class DarkProfessionalColorTable : ProfessionalColorTable
        {
            public override Color MenuStripGradientBegin => MenuBarBackColor;
            public override Color MenuStripGradientEnd => MenuBarBackColor;
            public override Color ToolStripDropDownBackground => DropDownBackColor;
            public override Color MenuItemSelected => SelectedBackColor;
            public override Color MenuItemSelectedGradientBegin => SelectedBackColor;
            public override Color MenuItemSelectedGradientEnd => SelectedBackColor;
            public override Color MenuItemBorder => SelectedBorderColor;
            public override Color MenuItemPressedGradientBegin => PressedBackColor;
            public override Color MenuItemPressedGradientEnd => PressedBackColor;
            public override Color MenuItemPressedGradientMiddle => PressedBackColor;
            public override Color SeparatorDark => SeparatorColor;
            public override Color SeparatorLight => SeparatorColor;
            public override Color ImageMarginGradientBegin => ImageMarginBackColor;
            public override Color ImageMarginGradientEnd => ImageMarginBackColor;
            public override Color ImageMarginGradientMiddle => ImageMarginBackColor;
            public override Color CheckBackground => CheckBackColor;
            public override Color CheckSelectedBackground => CheckSelectedBackColor;
            public override Color ButtonSelectedBorder => SelectedBorderColor;
            public override Color ButtonSelectedGradientBegin => SelectedBackColor;
            public override Color ButtonSelectedGradientEnd => SelectedBackColor;
            public override Color ButtonSelectedGradientMiddle => SelectedBackColor;
            public override Color ButtonSelectedHighlight => SelectedBackColor;
            public override Color ButtonSelectedHighlightBorder => SelectedBorderColor;
            public override Color ButtonPressedBorder => PressedBorderColor;
            public override Color ButtonPressedGradientBegin => PressedBackColor;
            public override Color ButtonPressedGradientEnd => PressedBackColor;
            public override Color ButtonPressedGradientMiddle => PressedBackColor;
            public override Color ButtonPressedHighlight => PressedBackColor;
            public override Color ButtonPressedHighlightBorder => PressedBorderColor;
            public override Color ButtonCheckedGradientBegin => CheckSelectedBackColor;
            public override Color ButtonCheckedGradientEnd => CheckSelectedBackColor;
            public override Color ButtonCheckedGradientMiddle => CheckSelectedBackColor;
            public override Color ButtonCheckedHighlight => CheckSelectedBackColor;
            public override Color ButtonCheckedHighlightBorder => SelectedBorderColor;
            public override Color OverflowButtonGradientBegin => OverflowButtonBackColor;
            public override Color OverflowButtonGradientEnd => OverflowButtonBackColor;
            public override Color OverflowButtonGradientMiddle => OverflowButtonBackColor;

            public override bool UseSystemColors => false;
        }

        private sealed class LightProfessionalColorTable : ProfessionalColorTable
        {
            public override bool UseSystemColors => true;
        }
    }
}