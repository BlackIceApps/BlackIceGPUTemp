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
        private static readonly Color AccentColor = ColorTranslator.FromHtml("#007ACC");
        private static readonly Color SeparatorColor = ColorTranslator.FromHtml("#3F3F46");
        private static readonly Color PressedBorderColor = ColorTranslator.FromHtml("#005A9E");

        private const int SeparatorLeftMargin = 24;
        private const int SeparatorRightMargin = 4;
        private const int BoundsPixelCorrection = 1;
        private const int CheckMarkPenWidth = 2;
        private const int CheckMarkMargin = 3;

        private readonly TemperatureHistoryTheme _theme;

        public TemperatureHistoryMenuRenderer(TemperatureHistoryTheme theme)
            : base(CreateColorTable(theme))
        {
            _theme = theme;
        }

        public TemperatureHistoryTheme Theme => _theme;

        private static ProfessionalColorTable CreateColorTable(TemperatureHistoryTheme theme)
        {
            if (theme == TemperatureHistoryTheme.Dark)
            {
                var table = new DarkProfessionalColorTable();
                table.UseSystemColors = false;
                return table;
            }
            else
            {
                var table = new LightProfessionalColorTable();
                table.UseSystemColors = true;
                return table;
            }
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
                    using (var pen = new Pen(AccentColor))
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

                using (var brush = new SolidBrush(DropDownBackColor))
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

                var menuItem = e.Item as ToolStripMenuItem;
                var isChecked = menuItem?.Checked == true;
                var backColor = isChecked ? ColorTable.CheckSelectedBackground : ColorTable.CheckBackground;
                using (var brush = new SolidBrush(backColor))
                {
                    graphics.FillRectangle(brush, bounds);
                }

                using (var pen = new Pen(TextColor, CheckMarkPenWidth))
                {
                    graphics.DrawLine(pen,
                        bounds.Left + CheckMarkMargin,
                        bounds.Top + bounds.Height / 2,
                        bounds.Left + bounds.Width / 2 - BoundsPixelCorrection,
                        bounds.Bottom - CheckMarkMargin);
                    graphics.DrawLine(pen,
                        bounds.Left + bounds.Width / 2 - BoundsPixelCorrection,
                        bounds.Bottom - CheckMarkMargin,
                        bounds.Right - CheckMarkMargin,
                        bounds.Top + CheckMarkMargin);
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
            public override Color MenuItemBorder => AccentColor;
            public override Color MenuItemPressedGradientBegin => AccentColor;
            public override Color MenuItemPressedGradientEnd => AccentColor;
            public override Color MenuItemPressedGradientMiddle => AccentColor;
            public override Color SeparatorDark => SeparatorColor;
            public override Color SeparatorLight => SeparatorColor;
            public override Color ImageMarginGradientBegin => DropDownBackColor;
            public override Color ImageMarginGradientEnd => DropDownBackColor;
            public override Color ImageMarginGradientMiddle => DropDownBackColor;
            public override Color CheckBackground => DropDownBackColor;
            public override Color CheckSelectedBackground => SelectedBackColor;
            public override Color ButtonSelectedBorder => AccentColor;
            public override Color ButtonSelectedGradientBegin => SelectedBackColor;
            public override Color ButtonSelectedGradientEnd => SelectedBackColor;
            public override Color ButtonSelectedGradientMiddle => SelectedBackColor;
            public override Color ButtonSelectedHighlight => SelectedBackColor;
            public override Color ButtonSelectedHighlightBorder => AccentColor;
            public override Color ButtonPressedBorder => PressedBorderColor;
            public override Color ButtonPressedGradientBegin => AccentColor;
            public override Color ButtonPressedGradientEnd => AccentColor;
            public override Color ButtonPressedGradientMiddle => AccentColor;
            public override Color ButtonPressedHighlight => AccentColor;
            public override Color ButtonPressedHighlightBorder => PressedBorderColor;
            public override Color ButtonCheckedGradientBegin => SelectedBackColor;
            public override Color ButtonCheckedGradientEnd => SelectedBackColor;
            public override Color ButtonCheckedGradientMiddle => SelectedBackColor;
            public override Color ButtonCheckedHighlight => SelectedBackColor;
            public override Color ButtonCheckedHighlightBorder => AccentColor;
            public override Color OverflowButtonGradientBegin => MenuBarBackColor;
            public override Color OverflowButtonGradientEnd => MenuBarBackColor;
            public override Color OverflowButtonGradientMiddle => MenuBarBackColor;
        }

        private sealed class LightProfessionalColorTable : ProfessionalColorTable
        {
        }
    }
}