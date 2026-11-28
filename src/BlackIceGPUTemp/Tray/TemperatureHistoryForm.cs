using System;
using System.Windows.Forms;

namespace BlackIceGPUTemp.Tray
{
    internal sealed class TemperatureHistoryForm : Form
    {
        private const int InitialWidth = 800;
        private const int InitialHeight = 400;
        private bool _allowClose = false;

        public TemperatureHistoryForm()
        {
            Text = "GPU Temperature History";
            Size = new System.Drawing.Size(InitialWidth, InitialHeight);
            ShowInTaskbar = true;
            TopMost = false;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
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
    }
}