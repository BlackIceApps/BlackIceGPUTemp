using System;
using System.Windows.Forms;
using BlackIceGPUTemp.Application;

namespace BlackIceGPUTemp.Application
{
    internal sealed class UiThreadDispatcher : IDisposable
    {
        private readonly Control _control;
        private readonly MonitoringShutdownState _shutdownState;

        public UiThreadDispatcher(MonitoringShutdownState shutdownState)
        {
            _shutdownState = shutdownState ?? throw new ArgumentNullException(nameof(shutdownState));
            _control = new Control();
            _ = _control.Handle;
        }

        public IntPtr Handle => _control.Handle;

        public void InvokeOnUiThread(Action action)
        {
            if (_shutdownState.IsDisposing)
            {
                return;
            }

            try
            {
                _control.BeginInvoke(() =>
                {
                    if (_shutdownState.IsDisposing)
                    {
                        return;
                    }
                    action();
                });
            }
            catch (ObjectDisposedException)
            {
                // Intentionally swallow: expected when UI dispatcher is disposed during shutdown
            }
            catch (InvalidOperationException)
            {
                // Intentionally swallow: expected when UI dispatcher is unavailable during shutdown
            }
        }

        public void InvokeOnUiThreadSync(Action action)
        {
            if (_shutdownState.IsDisposing)
            {
                return;
            }

            try
            {
                if (_control.InvokeRequired)
                {
                    _control.Invoke(action);
                }
                else
                {
                    action();
                }
            }
            catch (ObjectDisposedException)
            {
                // Intentionally swallow: expected when UI dispatcher is disposed during shutdown
            }
            catch (InvalidOperationException)
            {
                // Intentionally swallow: expected when UI dispatcher is unavailable during shutdown
            }
        }

        public void Dispose()
        {
            _control.Dispose();
        }
    }
}