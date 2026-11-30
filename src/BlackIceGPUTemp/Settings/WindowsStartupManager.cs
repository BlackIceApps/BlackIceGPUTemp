using System;
using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;
using BlackIceGPUTemp.Logging;

namespace BlackIceGPUTemp.Settings
{
    public sealed class WindowsStartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "BlackIceGPUTemp";

        public bool IsEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    var value = key.GetValue(ValueName);
                    if (value == null)
                    {
                        return false;
                    }

                    string exePath = GetExecutablePath();
                    string expectedValue = "\"" + exePath + "\"";

                    return string.Equals(value.ToString(), expectedValue, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Failed to read startup registry value", ex);
                throw;
            }
        }

        public void Enable()
        {
            string exePath = GetExecutablePath();
            string value = "\"" + exePath + "\"";

            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    key.SetValue(ValueName, value, RegistryValueKind.String);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Failed to enable startup registry value", ex);
                throw;
            }
        }

        public void Disable()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true))
                {
                    if (key != null)
                    {
                        key.DeleteValue(ValueName, throwOnMissingValue: false);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Failed to disable startup registry value", ex);
                throw;
            }
        }

        private string GetExecutablePath()
        {
            try
            {
                string? path = Assembly.GetEntryAssembly()?.Location;
                if (string.IsNullOrEmpty(path))
                {
                    path = Process.GetCurrentProcess().MainModule?.FileName;
                }

                if (string.IsNullOrEmpty(path))
                {
                    throw new InvalidOperationException("Unable to determine executable path");
                }

                return path;
            }
            catch (Exception ex)
            {
                Logger.LogError("Failed to determine executable path", ex);
                throw;
            }
        }
    }
}