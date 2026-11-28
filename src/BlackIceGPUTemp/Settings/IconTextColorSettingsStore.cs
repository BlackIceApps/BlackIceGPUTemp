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
            if (!File.Exists(_settingsFilePath))
            {
                return Color.White;
            }

            try
            {
                using (var stream = File.OpenRead(_settingsFilePath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(SettingsData));
                    var data = (SettingsData?)serializer.ReadObject(stream);

                    if (data != null && !string.IsNullOrEmpty(data.IconTextColor))
                    {
                        return ParseColor(data.IconTextColor);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarn($"Failed to load icon text color settings: {ex.Message}");
            }

            return Color.White;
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
            try
            {
                if (hex.StartsWith("#") && hex.Length == 7)
                {
                    int r = int.Parse(hex.Substring(1, 2), System.Globalization.NumberStyles.HexNumber);
                    int g = int.Parse(hex.Substring(3, 2), System.Globalization.NumberStyles.HexNumber);
                    int b = int.Parse(hex.Substring(5, 2), System.Globalization.NumberStyles.HexNumber);
                    return Color.FromArgb(r, g, b);
                }
            }
            catch
            {
            }
            return Color.White;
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