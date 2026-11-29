using System;
using System.Drawing;
using System.Drawing.Text;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using BlackIceGPUTemp.Logging;

namespace BlackIceGPUTemp.Tray
{
    internal static class TrayIconRenderer
    {
        private const int IconBaseSize = 16;
        private const float SegoeUiFontSize = 12f;
        private const float TahomaFontSize = 11f;
        private const float DefaultFontSize = 12f;
        private const float FontSizeMultiplier = 1f;
        private const FontStyle IconFontStyle = FontStyle.Bold;
        private const float VerticalOffset = -1f;
        private const string SegoeUiFontFamily = "Segoe UI";
        private const string TahomaFontFamily = "Tahoma";

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        internal static Icon? CreateTemperatureIcon(string text)
        {
            return CreateTemperatureIcon(text, Color.White);
        }

        internal static Icon? CreateTemperatureIcon(string text, Color textColor)
        {
            int width = IconBaseSize;
            int height = IconBaseSize;

            var fontFamily = SystemFonts.MessageBoxFont.FontFamily;

            float baseSize = fontFamily.Name switch
            {
                SegoeUiFontFamily => SegoeUiFontSize,
                TahomaFontFamily => TahomaFontSize,
                _ => DefaultFontSize
            };

            float fontSize = baseSize * FontSizeMultiplier;

            var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            IntPtr hIcon = IntPtr.Zero;

            try
            {
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.Transparent);

                    graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    graphics.SmoothingMode = SmoothingMode.HighQuality;

                    using (var font = new Font(fontFamily, fontSize, IconFontStyle, GraphicsUnit.Pixel))
                    {
                        var bounds = new Rectangle(0, 0, width, height);
                        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;

                        if (VerticalOffset != 0)
                        {
                            bounds = new Rectangle(0, (int)Math.Round(VerticalOffset), width, height);
                        }

                        TextRenderer.DrawText(graphics, text, font, bounds, textColor, Color.Transparent, flags);
                    }
                }

                hIcon = bitmap.GetHicon();
                if (hIcon == IntPtr.Zero)
                {
                    return null;
                }

                var icon = Icon.FromHandle(hIcon);
                var clonedIcon = (Icon)icon.Clone();
                return clonedIcon;
            }
            catch (Exception ex)
            {
                Logger.LogError("CreateTemperatureIcon: exception creating temperature icon", ex);
                return null;
            }
            finally
            {
                if (hIcon != IntPtr.Zero)
                {
                    DestroyIcon(hIcon);
                }
                bitmap.Dispose();
            }
        }
    }
}