using System;
using System.Drawing;
using System.IO;
using BlackIceGPUTemp.Settings;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public class IconTextColorSettingsStoreTests : IDisposable
    {
        private readonly string _tempDirectory;

        public IconTextColorSettingsStoreTests()
        {
            _tempDirectory = Path.Combine(Path.GetTempPath(), "BlackIceGPUTemp.Tests", Guid.NewGuid().ToString());
            Directory.CreateDirectory(_tempDirectory);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempDirectory))
                {
                    Directory.Delete(_tempDirectory, true);
                }
            }
            catch
            {
            }
        }

        private string GetSettingsFilePath() => Path.Combine(_tempDirectory, "settings.json");

        private IconTextColorSettingsStore CreateStore() => new IconTextColorSettingsStore(GetSettingsFilePath());

        [Fact]
        public void LoadIconTextColor_FileDoesNotExist_ReturnsWhite()
        {
            var store = CreateStore();

            Color result = store.LoadIconTextColor();

            Assert.Equal(Color.White, result);
        }

        [Fact]
        public void SaveAndLoad_RoundTrip_ReturnsSameColor()
        {
            var store = CreateStore();
            var originalColor = Color.FromArgb(255, 128, 64);

            store.SaveIconTextColor(originalColor);
            Color loadedColor = store.LoadIconTextColor();

            Assert.Equal(originalColor.R, loadedColor.R);
            Assert.Equal(originalColor.G, loadedColor.G);
            Assert.Equal(originalColor.B, loadedColor.B);
        }

        [Fact]
        public void SaveIconTextColor_WritesCorrectJsonFormat()
        {
            var store = CreateStore();
            var color = Color.FromArgb(255, 100, 50);

            store.SaveIconTextColor(color);

            string json = File.ReadAllText(GetSettingsFilePath());
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#FF6432", json);
        }

        [Fact]
        public void LoadIconTextColor_InvalidJson_ReturnsWhite()
        {
            File.WriteAllText(GetSettingsFilePath(), "{ invalid json }");
            var store = CreateStore();

            Color result = store.LoadIconTextColor();

            Assert.Equal(Color.White, result);
        }

        [Fact]
        public void LoadIconTextColor_MissingIconTextColorField_ReturnsWhite()
        {
            File.WriteAllText(GetSettingsFilePath(), "{}");
            var store = CreateStore();

            Color result = store.LoadIconTextColor();

            Assert.Equal(Color.White, result);
        }

        [Fact]
        public void LoadIconTextColor_EmptyIconTextColorValue_ReturnsWhite()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"\"}");
            var store = CreateStore();

            Color result = store.LoadIconTextColor();

            Assert.Equal(Color.White, result);
        }

        [Fact]
        public void LoadIconTextColor_InvalidColorFormat_ReturnsWhite()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"not-a-color\"}");
            var store = CreateStore();

            Color result = store.LoadIconTextColor();

            Assert.Equal(Color.White, result);
        }

        [Fact]
        public void LoadIconTextColor_InvalidColorLength_ReturnsWhite()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF643\"}");
            var store = CreateStore();

            Color result = store.LoadIconTextColor();

            Assert.Equal(Color.White, result);
        }

        [Fact]
        public void LoadIconTextColor_InvalidColorCharacters_ReturnsWhite()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#GG6432\"}");
            var store = CreateStore();

            Color result = store.LoadIconTextColor();

            Assert.Equal(Color.White, result);
        }

        [Fact]
        public void LoadIconTextColor_FileReadError_DoesNotThrow_ReturnsWhite()
        {
            var store = CreateStore();
            var filePath = GetSettingsFilePath();
            File.WriteAllText(filePath, "{\"IconTextColor\": \"#FF0000\"}");

            using (new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Color result = store.LoadIconTextColor();
                Assert.Equal(Color.White, result);
            }
        }

        [Fact]
        public void SaveIconTextColor_WriteError_DoesNotThrow()
        {
            var filePath = GetSettingsFilePath();
            Directory.CreateDirectory(_tempDirectory);
            File.WriteAllText(filePath, "{}");

            using (new FileStream(filePath, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                var store = new IconTextColorSettingsStore(filePath);
                var ex = Record.Exception(() => store.SaveIconTextColor(Color.Red));
                Assert.Null(ex);
            }
        }

        [Fact]
        public void LoadIconTextColor_CaseInsensitiveHex_ReturnsCorrectColor()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#ff6432\"}");
            var store = CreateStore();

            Color result = store.LoadIconTextColor();

            Assert.Equal(255, result.R);
            Assert.Equal(100, result.G);
            Assert.Equal(50, result.B);
        }

        [Fact]
        public void LoadIconTextColor_UpperCaseHex_ReturnsCorrectColor()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF6432\"}");
            var store = CreateStore();

            Color result = store.LoadIconTextColor();

            Assert.Equal(255, result.R);
            Assert.Equal(100, result.G);
            Assert.Equal(50, result.B);
        }
    }
}