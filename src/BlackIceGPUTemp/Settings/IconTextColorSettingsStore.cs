using System;
using System.Drawing;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using BlackIceGPUTemp.Logging;

namespace BlackIceGPUTemp.Settings
{
    internal sealed class IconTextColorSettingsStore
    {
        private readonly string _settingsFilePath;

        public IconTextColorSettingsStore(string? settingsFilePath = null)
        {
            if (!string.IsNullOrEmpty(settingsFilePath))
            {
                _settingsFilePath = settingsFilePath;
            }
            else
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string settingsDirectory = Path.Combine(localAppData, "BlackIceGPUTemp");
                _settingsFilePath = Path.Combine(settingsDirectory, "settings.json");
            }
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

                    Color parsed = ParseColor(data.IconTextColor);
                    if (parsed == Color.White && data.IconTextColor != "#FFFFFF")
                    {
                        Logger.LogWarn($"Invalid IconTextColor value: {data.IconTextColor}");
                    }
                    return parsed;
                }
            }
            catch (FileNotFoundException)
            {
                return Color.White;
            }
            catch (DirectoryNotFoundException)
            {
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
                string directory = Path.GetDirectoryName(_settingsFilePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var data = new SettingsData
                {
                    IconTextColor = ColorToHex(color)
                };

                using (var stream = File.Create(_settingsFilePath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(SettingsData));
                    serializer.WriteObject(stream, data);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Failed to save icon text color settings: {ex.Message}", ex);
            }
        }

        private static Color ParseColor(string hex)
        {
            if (string.IsNullOrEmpty(hex))
            {
                return Color.White;
            }

            if (hex.Length != 7 || hex[0] != '#')
            {
                return Color.White;
            }

            for (int i = 1; i < 7; i++)
            {
                char c = hex[i];
                if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f')))
                {
                    return Color.White;
                }
            }

            try
            {
                int r = int.Parse(hex.Substring(1, 2), System.Globalization.NumberStyles.HexNumber);
                int g = int.Parse(hex.Substring(3, 2), System.Globalization.NumberStyles.HexNumber);
                int b = int.Parse(hex.Substring(5, 2), System.Globalization.NumberStyles.HexNumber);
                return Color.FromArgb(r, g, b);
            }
            catch
            {
                return Color.White;
            }
        }

        private static string ColorToHex(Color color)
        {
            return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        }

        [DataContract]
        private sealed class SettingsData
        {
            [DataMember(Name = "IconTextColor")]
            public string? IconTextColor { get; set; }
        }
    }
}