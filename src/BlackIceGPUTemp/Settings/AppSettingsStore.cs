using System;
using System.Drawing;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using BlackIceGPUTemp.Logging;

namespace BlackIceGPUTemp.Settings
{
    internal sealed class AppSettingsStore
    {
        private readonly string _settingsFilePath;
        private readonly object _settingsLock = new object();
        private readonly Action<string, string> _copyFile;

        public static string GetSettingsDirectory()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "BlackIceGPUTemp");
        }

        public AppSettingsStore(string? settingsFilePath = null)
        {
            _copyFile = File.Copy;
            if (settingsFilePath != null && settingsFilePath.Length > 0)
            {
                _settingsFilePath = settingsFilePath;
            }
            else
            {
                string settingsDirectory = GetSettingsDirectory();
                _settingsFilePath = Path.Combine(settingsDirectory, "settings.json");
            }
        }

        internal AppSettingsStore(string settingsFilePath, Action<string, string> copyFile)
        {
            if (copyFile == null)
            {
                throw new ArgumentNullException(nameof(copyFile));
            }
            _copyFile = copyFile;
            _settingsFilePath = settingsFilePath;
        }

        public Color LoadIconTextColor()
        {
            try
            {
                using (var stream = File.OpenRead(_settingsFilePath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(SettingsData));
                    var data = (SettingsData?)serializer.ReadObject(stream);

                    if (data == null)
                    {
                        Logger.LogWarn("Settings file contains invalid JSON (null data)");
                        return Color.White;
                    }

                    if (string.IsNullOrEmpty(data.IconTextColor))
                    {
                        Logger.LogWarn("Settings file missing IconTextColor field or value is empty");
                        return Color.White;
                    }

                    Color parsed;
                    if (!TryParseColor(data.IconTextColor!, out parsed))
                    {
                        Logger.LogWarn($"Invalid IconTextColor value: {data.IconTextColor}");
                        return Color.White;
                    }
                    return parsed;
                }
            }
            catch (FileNotFoundException)
            {
                // Intentionally swallow: settings file not found is expected on first run
                return Color.White;
            }
            catch (DirectoryNotFoundException)
            {
                // Intentionally swallow: settings directory not found is expected on first run
                return Color.White;
            }
            catch (Exception ex)
            {
                Logger.LogWarn($"Failed to load icon text color settings: {ex.Message}");
                return Color.White;
            }
        }

        public void SaveIconTextColor(Color color)
        {
            try
            {
                UpdateSettings(data =>
                {
                    data.IconTextColor = ColorToHex(color);
                });
            }
            catch (Exception)
            {
                // UpdateSettings already logs the error; do not rethrow
            }
        }

        public TemperatureHistoryTheme LoadTemperatureHistoryTheme()
        {
            try
            {
                using (var stream = File.OpenRead(_settingsFilePath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(SettingsData));
                    var data = (SettingsData?)serializer.ReadObject(stream);

                    if (data == null)
                    {
                        Logger.LogWarn("Settings file contains invalid JSON (null data)");
                        return TemperatureHistoryTheme.Light;
                    }

                    if (string.IsNullOrEmpty(data.TemperatureHistoryTheme))
                    {
                        return TemperatureHistoryTheme.Light;
                    }

                    string themeValue = data.TemperatureHistoryTheme!.Trim();
                    if (string.Equals(themeValue, "Light", StringComparison.OrdinalIgnoreCase))
                    {
                        return TemperatureHistoryTheme.Light;
                    }
                    if (string.Equals(themeValue, "Dark", StringComparison.OrdinalIgnoreCase))
                    {
                        return TemperatureHistoryTheme.Dark;
                    }

                    Logger.LogWarn($"Invalid TemperatureHistoryTheme value: {data.TemperatureHistoryTheme}");
                    return TemperatureHistoryTheme.Light;
                }
            }
            catch (FileNotFoundException)
            {
                // Intentionally swallow: settings file not found is expected on first run
                return TemperatureHistoryTheme.Light;
            }
            catch (DirectoryNotFoundException)
            {
                // Intentionally swallow: settings directory not found is expected on first run
                return TemperatureHistoryTheme.Light;
            }
            catch (Exception ex)
            {
                Logger.LogWarn($"Failed to load temperature history theme settings: {ex.Message}");
                return TemperatureHistoryTheme.Light;
            }
        }

        public void SaveTemperatureHistoryTheme(TemperatureHistoryTheme theme)
        {
            try
            {
                UpdateSettings(data =>
                {
                    if (!Enum.IsDefined(typeof(TemperatureHistoryTheme), theme))
                    {
                        theme = TemperatureHistoryTheme.Light;
                    }

                    data.TemperatureHistoryTheme = theme.ToString();
                });
            }
            catch (Exception)
            {
                // UpdateSettings already logs the error; do not rethrow
            }
        }

        public bool LoadStartMinimized()
        {
            try
            {
                using (var stream = File.OpenRead(_settingsFilePath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(SettingsData));
                    var data = (SettingsData?)serializer.ReadObject(stream);

                    if (data == null)
                    {
                        return false;
                    }

                    return data.StartMinimized;
                }
            }
            catch (FileNotFoundException)
            {
                // Intentionally swallow: settings file not found is expected on first run
                return false;
            }
            catch (DirectoryNotFoundException)
            {
                // Intentionally swallow: settings directory not found is expected on first run
                return false;
            }
            catch (Exception ex)
            {
                Logger.LogWarn($"Failed to load StartMinimized setting: {ex.Message}");
                return false;
            }
        }

        public void SaveStartMinimized(bool startMinimized)
        {
            UpdateSettings(data =>
            {
                data.StartMinimized = startMinimized;
            });
        }

        private void UpdateSettings(Action<SettingsData> updateAction)
        {
            lock (_settingsLock)
            {
                try
                {
                    SettingsData data = LoadSettingsDataOrDefault();
                    updateAction(data);
                    WriteSettingsAtomically(data);
                }
                catch (Exception ex)
                {
                    Logger.LogError($"Failed to save settings: {ex.Message}", ex);
                    throw;
                }
            }
        }

        private void WriteSettingsAtomically(SettingsData data)
        {
            string directory = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempFilePath = Path.Combine(directory ?? Path.GetDirectoryName(_settingsFilePath) ?? "", Guid.NewGuid().ToString("N") + ".tmp");

            try
            {
                using (var stream = new FileStream(tempFilePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (var jsonWriter = JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, ownsStream: false, indent: true, indentChars: "  "))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(SettingsData));
                        serializer.WriteObject(jsonWriter, data);
                        jsonWriter.Flush();
                    }
                    stream.Flush(true);
                }

                if (File.Exists(_settingsFilePath))
                {
                    File.Replace(tempFilePath, _settingsFilePath, null);
                }
                else
                {
                    File.Move(tempFilePath, _settingsFilePath);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(tempFilePath))
                    {
                        File.Delete(tempFilePath);
                    }
                }
                catch
                {
                    // Intentionally swallow: cleanup failure must not mask the original exception
                }
                throw;
            }
        }

        private SettingsData LoadSettingsDataOrDefault()
        {
            bool fileExists = File.Exists(_settingsFilePath);

            try
            {
                using (var stream = File.OpenRead(_settingsFilePath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(SettingsData));
                    var data = (SettingsData?)serializer.ReadObject(stream);

                    if (data != null)
                    {
                        return data;
                    }
                }
            }
            catch (FileNotFoundException)
            {
                // Intentionally swallow: settings file not found is expected on first run
            }
            catch (DirectoryNotFoundException)
            {
                // Intentionally swallow: settings directory not found is expected on first run
            }
            catch (SerializationException)
            {
                if (fileExists)
                {
                    string directory = Path.GetDirectoryName(_settingsFilePath) ?? string.Empty;
                    string timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", System.Globalization.CultureInfo.InvariantCulture);
                    string guid = Guid.NewGuid().ToString();
                    string backupFileName = $"settings.json.corrupt-{timestamp}-{guid}";
                    string backupPath = Path.Combine(directory, backupFileName);

                    _copyFile(_settingsFilePath, backupPath);

                    return new SettingsData
                    {
                        IconTextColor = "#FFFFFF",
                        TemperatureHistoryTheme = "Light",
                        StartMinimized = false
                    };
                }
            }

            if (fileExists)
            {
                throw new InvalidOperationException("Failed to read or deserialize existing settings file");
            }

            return new SettingsData
            {
                IconTextColor = ColorToHex(Color.White),
                TemperatureHistoryTheme = TemperatureHistoryTheme.Light.ToString(),
                StartMinimized = false
            };
        }

        private static bool TryParseColor(string hex, out Color color)
        {
            color = Color.White;

            if (string.IsNullOrEmpty(hex))
            {
                return false;
            }

            if (hex.Length != 7 || hex[0] != '#')
            {
                return false;
            }

            for (int i = 1; i < 7; i++)
            {
                char c = hex[i];
                if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f')))
                {
                    return false;
                }
            }

            try
            {
                int r = int.Parse(hex.Substring(1, 2), System.Globalization.NumberStyles.HexNumber);
                int g = int.Parse(hex.Substring(3, 2), System.Globalization.NumberStyles.HexNumber);
                int b = int.Parse(hex.Substring(5, 2), System.Globalization.NumberStyles.HexNumber);
                color = Color.FromArgb(r, g, b);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ColorToHex(Color color)
        {
            return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        }

        [DataContract]
        private sealed class SettingsData
        {
            [DataMember(Name = "IconTextColor", Order = 0)]
            public string? IconTextColor { get; set; }

            [DataMember(Name = "StartMinimized", Order = 1)]
            public bool StartMinimized { get; set; }

            [DataMember(Name = "TemperatureHistoryTheme", Order = 2, EmitDefaultValue = false)]
            public string? TemperatureHistoryTheme { get; set; }
        }
    }
}