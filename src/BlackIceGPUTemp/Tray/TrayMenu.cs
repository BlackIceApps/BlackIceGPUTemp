using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BlackIceGPUTemp.Tray
{
    internal enum TrayMenuResult
    {
        None = 0,
        Exit = 1,
        Retry = 2,
        TextColor = 3,
        ShowHide = 4
    }

    internal sealed class TrayMenu
    {
        private const int MenuShowHideId = 1000;
        private const int MenuExitId = 1001;
        private const int MenuRetryId = 1002;
        private const int MenuTextColorId = 1003;
        private const uint MF_STRING = 0x00000000;
        private const uint MF_SEPARATOR = 0x00000800;
        private const uint TPM_RIGHTALIGN = 0x0008;
        private const uint TPM_BOTTOMALIGN = 0x0020;
        private const uint TPM_RIGHTBUTTON = 0x0002;
        private const uint TPM_RETURNCMD = 0x0100;
        private const uint WM_NULL = 0x0000;

        [DllImport("user32.dll")]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll")]
        private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, uint uIDNewItem, string? lpNewItem);

        [DllImport("user32.dll")]
        private static extern int TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

        [DllImport("user32.dll")]
        private static extern bool DestroyMenu(IntPtr hMenu);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        private readonly IntPtr _dispatcherHandle;

        public TrayMenu(IntPtr dispatcherHandle)
        {
            _dispatcherHandle = dispatcherHandle;
        }

        public TrayMenuResult ShowContextMenu(Point cursorPos, bool showRetry)
        {
            IntPtr hMenu = CreatePopupMenu();
            if (hMenu == IntPtr.Zero)
            {
                return TrayMenuResult.None;
            }

            try
            {
                if (!AppendMenu(hMenu, MF_STRING, (uint)MenuShowHideId, "Show/Hide"))
                {
                    return TrayMenuResult.None;
                }

                if (!AppendMenu(hMenu, MF_STRING, (uint)MenuTextColorId, "Text color..."))
                {
                    return TrayMenuResult.None;
                }

                if (showRetry)
                {
                    if (!AppendMenu(hMenu, MF_STRING, (uint)MenuRetryId, "Retry"))
                    {
                        return TrayMenuResult.None;
                    }
                }

                if (!AppendMenu(hMenu, MF_SEPARATOR, 0, null))
                {
                    return TrayMenuResult.None;
                }

                if (!AppendMenu(hMenu, MF_STRING, (uint)MenuExitId, "Exit"))
                {
                    return TrayMenuResult.None;
                }

                uint flags = TPM_RIGHTALIGN | TPM_BOTTOMALIGN | TPM_RIGHTBUTTON | TPM_RETURNCMD;
                int x = cursorPos.X;
                int y = cursorPos.Y;

                SetForegroundWindow(_dispatcherHandle);
                int result = TrackPopupMenuEx(hMenu, flags, x, y, _dispatcherHandle, IntPtr.Zero);
                PostMessage(_dispatcherHandle, WM_NULL, IntPtr.Zero, IntPtr.Zero);

                if (result == MenuExitId)
                {
                    return TrayMenuResult.Exit;
                }
                if (result == MenuRetryId)
                {
                    return TrayMenuResult.Retry;
                }
                if (result == MenuTextColorId)
                {
                    return TrayMenuResult.TextColor;
                }
                if (result == MenuShowHideId)
                {
                    return TrayMenuResult.ShowHide;
                }
                return TrayMenuResult.None;
            }
            finally
            {
                DestroyMenu(hMenu);
            }
        }
    }
}