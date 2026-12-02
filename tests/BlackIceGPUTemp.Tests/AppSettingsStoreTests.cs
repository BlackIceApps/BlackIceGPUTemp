using System;
using System.Drawing;
using System.IO;
using BlackIceGPUTemp.Settings;
using Xunit;

namespace BlackIceGPUTemp.Tests
{
    public class AppSettingsStoreTests : IDisposable
    {
        private readonly string _tempDirectory;

        public AppSettingsStoreTests()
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

        private AppSettingsStore CreateStore() => new AppSettingsStore(GetSettingsFilePath());

        [Fact]
        public void LoadIconTextColor_FileDoesNotExist_ReturnsWhite()
        {
            var store = CreateStore();

            Color result = store.LoadIconTextColor();

            Assert.Equal(Color.White.ToArgb(), result.ToArgb());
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

            Assert.Equal(Color.White.ToArgb(), result.ToArgb());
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
                var store = new AppSettingsStore(filePath);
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

        [Fact]
        public void SaveIconTextColor_PreservesExistingTheme()
        {
            var store = CreateStore();
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"TemperatureHistoryTheme\": \"Dark\"}");

            store.SaveIconTextColor(Color.Blue);

            string json = File.ReadAllText(GetSettingsFilePath());
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#0000FF", json);
            Assert.Contains("\"TemperatureHistoryTheme\"", json);
            Assert.Contains("\"Dark\"", json);
        }

        [Fact]
        public void SaveTemperatureHistoryTheme_PreservesExistingIconTextColor()
        {
            var store = CreateStore();
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"TemperatureHistoryTheme\": \"Light\"}");

            store.SaveTemperatureHistoryTheme(TemperatureHistoryTheme.Dark);

            string json = File.ReadAllText(GetSettingsFilePath());
            Assert.Contains("\"TemperatureHistoryTheme\"", json);
            Assert.Contains("\"Dark\"", json);
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#FF0000", json);
        }

        [Fact]
        public void SaveAndLoadTemperatureHistoryTheme_RoundTrip()
        {
            var store = CreateStore();

            store.SaveTemperatureHistoryTheme(TemperatureHistoryTheme.Dark);
            var loaded = store.LoadTemperatureHistoryTheme();

            Assert.Equal(TemperatureHistoryTheme.Dark, loaded);

            store.SaveTemperatureHistoryTheme(TemperatureHistoryTheme.Light);
            loaded = store.LoadTemperatureHistoryTheme();

            Assert.Equal(TemperatureHistoryTheme.Light, loaded);
        }

        [Fact]
        public void LoadTemperatureHistoryTheme_MissingField_ReturnsLight()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\"}");
            var store = CreateStore();

            var result = store.LoadTemperatureHistoryTheme();

            Assert.Equal(TemperatureHistoryTheme.Light, result);
        }

        [Fact]
        public void LoadTemperatureHistoryTheme_InvalidValue_ReturnsLight()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"TemperatureHistoryTheme\": \"Invalid\"}");
            var store = CreateStore();

            var result = store.LoadTemperatureHistoryTheme();

            Assert.Equal(TemperatureHistoryTheme.Light, result);
        }

        [Fact]
        public void LoadTemperatureHistoryTheme_NumericValue_ReturnsLight()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"TemperatureHistoryTheme\": \"42\"}");
            var store = CreateStore();

            var result = store.LoadTemperatureHistoryTheme();

            Assert.Equal(TemperatureHistoryTheme.Light, result);
        }

        [Fact]
        public void LoadTemperatureHistoryTheme_LargeNumericValue_ReturnsLight()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"TemperatureHistoryTheme\": \"999\"}");
            var store = CreateStore();

            var result = store.LoadTemperatureHistoryTheme();

            Assert.Equal(TemperatureHistoryTheme.Light, result);
        }

        [Fact]
        public void LoadTemperatureHistoryTheme_NumericValueMatchingDefinedEnum_ReturnsLight()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"TemperatureHistoryTheme\": \"1\"}");
            var store = CreateStore();

            var result = store.LoadTemperatureHistoryTheme();

            Assert.Equal(TemperatureHistoryTheme.Light, result);
        }

        [Fact]
        public void LoadTemperatureHistoryTheme_ZeroNumericValue_ReturnsLight()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"TemperatureHistoryTheme\": \"0\"}");
            var store = CreateStore();

            var result = store.LoadTemperatureHistoryTheme();

            Assert.Equal(TemperatureHistoryTheme.Light, result);
        }

        [Fact]
        public void SaveTemperatureHistoryTheme_CreatesSettingsFileWhenMissing()
        {
            var store = CreateStore();

            store.SaveTemperatureHistoryTheme(TemperatureHistoryTheme.Dark);

            Assert.True(File.Exists(GetSettingsFilePath()));

            string json = File.ReadAllText(GetSettingsFilePath());
            Assert.Contains("\"TemperatureHistoryTheme\"", json);
            Assert.Contains("\"Dark\"", json);
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#FFFFFF", json);
        }

        [Fact]
        public void SaveTemperatureHistoryTheme_InvalidEnumValue_DefaultsToLight()
        {
            var store = CreateStore();

            store.SaveTemperatureHistoryTheme((TemperatureHistoryTheme)999);

            Assert.True(File.Exists(GetSettingsFilePath()));

            string json = File.ReadAllText(GetSettingsFilePath());
            Assert.Contains("\"TemperatureHistoryTheme\"", json);
            Assert.Contains("\"Light\"", json);
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#FFFFFF", json);
        }



        [Fact]
        public void SaveSettings_AtomicWrite_CreatesTempFileAndReplacesTarget()
        {
            var store = CreateStore();
            var originalColor = Color.FromArgb(255, 100, 50);

            store.SaveIconTextColor(originalColor);

            Assert.True(File.Exists(GetSettingsFilePath()));

            string json = File.ReadAllText(GetSettingsFilePath());
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#FF6432", json);

            string[] tempFiles = Directory.GetFiles(_tempDirectory, "*.tmp");
            Assert.Empty(tempFiles);
        }

        [Fact]
        public void SaveSettings_AtomicWrite_PreservesExistingDataOnReplaceFailure()
        {
            var filePath = GetSettingsFilePath();
            var store = CreateStore();

            File.WriteAllText(filePath, "{\"IconTextColor\": \"#FF0000\", \"TemperatureHistoryTheme\": \"Dark\"}");

            using (new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var ex = Record.Exception(() => store.SaveIconTextColor(Color.Blue));
                Assert.Null(ex);
            }

            string json = File.ReadAllText(filePath);
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#FF0000", json);
            Assert.Contains("\"TemperatureHistoryTheme\"", json);
            Assert.Contains("\"Dark\"", json);
        }

        [Fact]
        public void SaveSettings_AtomicWrite_CleansUpTempFileOnFailure()
        {
            var filePath = GetSettingsFilePath();
            var store = CreateStore();

            File.WriteAllText(filePath, "{\"IconTextColor\": \"#FF0000\"}");

            using (new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var ex = Record.Exception(() => store.SaveIconTextColor(Color.Blue));
                Assert.Null(ex);
            }

            string[] tempFiles = Directory.GetFiles(_tempDirectory, "*.tmp");
            Assert.Empty(tempFiles);

            string json = File.ReadAllText(filePath);
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#FF0000", json);
        }

        [Fact]
        public void SaveSettings_AtomicWrite_WorksWhenTargetDoesNotExist()
        {
            var store = CreateStore();

            store.SaveTemperatureHistoryTheme(TemperatureHistoryTheme.Dark);

            Assert.True(File.Exists(GetSettingsFilePath()));

            string json = File.ReadAllText(GetSettingsFilePath());
            Assert.Contains("\"TemperatureHistoryTheme\"", json);
            Assert.Contains("\"Dark\"", json);
            Assert.Contains("\"IconTextColor\"", json);

            string[] tempFiles = Directory.GetFiles(_tempDirectory, "*.tmp");
            Assert.Empty(tempFiles);
        }

        [Fact]
        public void SaveSettings_AtomicWrite_PreservesBothSettings()
        {
            var store = CreateStore();

            store.SaveIconTextColor(Color.FromArgb(255, 100, 50));
            store.SaveTemperatureHistoryTheme(TemperatureHistoryTheme.Dark);

            string json = File.ReadAllText(GetSettingsFilePath());
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#FF6432", json);
            Assert.Contains("\"TemperatureHistoryTheme\"", json);
            Assert.Contains("\"Dark\"", json);
        }

        [Fact]
        public void SaveSettings_MultilineFormat_PropertiesInAlphabeticalOrder()
        {
            var store = CreateStore();

            store.SaveIconTextColor(Color.FromArgb(255, 100, 50));
            store.SaveStartMinimized(true);
            store.SaveTemperatureHistoryTheme(TemperatureHistoryTheme.Dark);

            string json = File.ReadAllText(GetSettingsFilePath());

            Assert.Contains("\n", json);

            int iconIndex = json.IndexOf("\"IconTextColor\"", StringComparison.Ordinal);
            int startMinimizedIndex = json.IndexOf("\"StartMinimized\"", StringComparison.Ordinal);
            int themeIndex = json.IndexOf("\"TemperatureHistoryTheme\"", StringComparison.Ordinal);

            Assert.True(iconIndex >= 0, "IconTextColor property not found");
            Assert.True(startMinimizedIndex >= 0, "StartMinimized property not found");
            Assert.True(themeIndex >= 0, "TemperatureHistoryTheme property not found");

            Assert.True(iconIndex < startMinimizedIndex, "IconTextColor should appear before StartMinimized");
            Assert.True(startMinimizedIndex < themeIndex, "StartMinimized should appear before TemperatureHistoryTheme");

            Assert.Contains("#FF6432", json);
            Assert.Contains("true", json);
            Assert.Contains("Dark", json);
        }

        [Fact]
        public void SaveStartMinimized_TrueThenFalse_PersistsFalseInJson()
        {
            var store = CreateStore();

            store.SaveStartMinimized(true);
            store.SaveStartMinimized(false);

            string json = File.ReadAllText(GetSettingsFilePath());
            Assert.Contains("\"StartMinimized\"", json);
            Assert.Contains("false", json);

            bool loaded = store.LoadStartMinimized();
            Assert.False(loaded);
        }

        [Fact]
        public void LoadStartMinimized_MissingProperty_ReturnsFalse()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"TemperatureHistoryTheme\": \"Light\"}");
            var store = CreateStore();

            bool result = store.LoadStartMinimized();

            Assert.False(result);
        }

        [Fact]
        public void LoadStartMinimized_ExplicitTrue_ReturnsTrue()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"StartMinimized\": true, \"TemperatureHistoryTheme\": \"Light\"}");
            var store = CreateStore();

            bool result = store.LoadStartMinimized();

            Assert.True(result);
        }

        [Fact]
        public void LoadStartMinimized_ExplicitFalse_ReturnsFalse()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"StartMinimized\": false, \"TemperatureHistoryTheme\": \"Light\"}");
            var store = CreateStore();

            bool result = store.LoadStartMinimized();

            Assert.False(result);
        }

        [Fact]
        public void LoadStartMinimized_InvalidType_ReturnsFalseDoesNotThrow()
        {
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"StartMinimized\": \"abc\", \"TemperatureHistoryTheme\": \"Light\"}");
            var store = CreateStore();

            var ex = Record.Exception(() => store.LoadStartMinimized());

            Assert.Null(ex);
            Assert.False(store.LoadStartMinimized());
        }

        [Fact]
        public void SaveStartMinimized_CorruptedJson_CreatesBackupAndRecoversSettings()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{ invalid json }");

            var ex = Record.Exception(() => store.SaveStartMinimized(true));

            Assert.Null(ex);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Single(backupFiles);
            Assert.Equal("{ invalid json }", File.ReadAllText(backupFiles[0]));

            string activeJson = File.ReadAllText(settingsFilePath);
            Assert.Contains("\"StartMinimized\"", activeJson);
            Assert.Contains("true", activeJson);

            Assert.True(store.LoadStartMinimized());
            Assert.Equal(Color.White.ToArgb(), store.LoadIconTextColor().ToArgb());
            Assert.Equal(TemperatureHistoryTheme.Light, store.LoadTemperatureHistoryTheme());
        }

        [Fact]
        public void SaveStartMinimized_BackupFails_PreservesCorruptedSettingsFile()
        {
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{ invalid json }");
            string originalContent = File.ReadAllText(settingsFilePath);

            var store = new AppSettingsStore(settingsFilePath, (src, dest) => throw new IOException("Simulated copy failure"));

            var ex = Record.Exception(() => store.SaveStartMinimized(true));

            Assert.IsType<IOException>(ex);

            string currentContent = File.ReadAllText(settingsFilePath);
            Assert.Equal(originalContent, currentContent);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Empty(backupFiles);

            string[] tempFiles = Directory.GetFiles(_tempDirectory, "*.tmp");
            Assert.Empty(tempFiles);
        }

        [Fact]
        public void SaveStartMinimized_ValidJson_PreservesAllSettingsAndNoCorruptBackup()
        {
            var store = CreateStore();
            File.WriteAllText(GetSettingsFilePath(), "{\"IconTextColor\": \"#FF0000\", \"StartMinimized\": false, \"TemperatureHistoryTheme\": \"Dark\"}");

            var ex = Record.Exception(() => store.SaveStartMinimized(true));

            Assert.Null(ex);

            string json = File.ReadAllText(GetSettingsFilePath());
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#FF0000", json);
            Assert.Contains("\"StartMinimized\"", json);
            Assert.Contains("true", json);
            Assert.Contains("\"TemperatureHistoryTheme\"", json);
            Assert.Contains("\"Dark\"", json);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Empty(backupFiles);
        }

        [Fact]
        public void SaveStartMinimized_MissingFile_CreatesFileWithDefaultsAndNoCorruptBackup()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            Assert.False(File.Exists(settingsFilePath));

            var ex = Record.Exception(() => store.SaveStartMinimized(true));

            Assert.Null(ex);
            Assert.True(File.Exists(settingsFilePath));

            string json = File.ReadAllText(settingsFilePath);
            Assert.Contains("\"StartMinimized\"", json);
            Assert.Contains("true", json);
            Assert.Contains("\"IconTextColor\"", json);
            Assert.Contains("#FFFFFF", json);
            Assert.Contains("\"TemperatureHistoryTheme\"", json);
            Assert.Contains("\"Light\"", json);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Empty(backupFiles);
        }

        [Fact]
        public void SaveStartMinimized_AccessError_ThrowsExceptionAndNoRecovery()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{\"IconTextColor\": \"#FF0000\", \"StartMinimized\": false, \"TemperatureHistoryTheme\": \"Dark\"}");
            string originalContent = File.ReadAllText(settingsFilePath);

            var originalAttributes = File.GetAttributes(settingsFilePath);
            File.SetAttributes(settingsFilePath, FileAttributes.ReadOnly);

            try
            {
                var ex = Record.Exception(() => store.SaveStartMinimized(true));

                Assert.NotNull(ex);

                string currentContent = File.ReadAllText(settingsFilePath);
                Assert.Equal(originalContent, currentContent);

                string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
                Assert.Empty(backupFiles);

                string[] tempFiles = Directory.GetFiles(_tempDirectory, "*.tmp");
                Assert.Empty(tempFiles);
            }
            finally
            {
                File.SetAttributes(settingsFilePath, originalAttributes);
            }
        }

        [Fact]
        public void SaveStartMinimized_ValidJsonWithInvalidFieldValues_DoesNotCreateCorruptBackup()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{\"IconTextColor\": \"not-a-color\", \"TemperatureHistoryTheme\": \"Unknown\", \"StartMinimized\": false}");

            var ex = Record.Exception(() => store.SaveStartMinimized(true));

            Assert.Null(ex);

            Assert.True(store.LoadStartMinimized());

            Assert.Equal(Color.White.ToArgb(), store.LoadIconTextColor().ToArgb());
            Assert.Equal(TemperatureHistoryTheme.Light, store.LoadTemperatureHistoryTheme());

            string json = File.ReadAllText(settingsFilePath);
            Assert.Contains("\"StartMinimized\"", json);
            Assert.Contains("true", json);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Empty(backupFiles);

            string[] tempFiles = Directory.GetFiles(_tempDirectory, "*.tmp");
            Assert.Empty(tempFiles);
        }

        [Fact]
        public void SaveStartMinimized_FileLocked_ThrowsIOExceptionAndPreservesOriginalContent()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{\"IconTextColor\": \"#FF0000\", \"StartMinimized\": false, \"TemperatureHistoryTheme\": \"Dark\"}");
            string originalContent = File.ReadAllText(settingsFilePath);

            using (new FileStream(settingsFilePath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var ex = Record.Exception(() => store.SaveStartMinimized(true));

                Assert.IsType<IOException>(ex);
            }

            string currentContent = File.ReadAllText(settingsFilePath);
            Assert.Equal(originalContent, currentContent);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Empty(backupFiles);

            string[] tempFiles = Directory.GetFiles(_tempDirectory, "*.tmp");
            Assert.Empty(tempFiles);
        }

        [Fact]
        public void SaveIconTextColor_CorruptedJson_CreatesSingleBackupAndRecoversWithDefaults()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{ invalid json }");
            string originalContent = File.ReadAllText(settingsFilePath);

            var ex = Record.Exception(() => store.SaveIconTextColor(Color.FromArgb(255, 100, 50)));

            Assert.Null(ex);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Single(backupFiles);
            Assert.Equal(originalContent, File.ReadAllText(backupFiles[0]));

            string activeJson = File.ReadAllText(settingsFilePath);
            Assert.Contains("\"IconTextColor\"", activeJson);
            Assert.Contains("#FF6432", activeJson);
            Assert.Contains("\"TemperatureHistoryTheme\"", activeJson);
            Assert.Contains("\"Light\"", activeJson);
            Assert.Contains("\"StartMinimized\"", activeJson);
            Assert.Contains("false", activeJson);

            Assert.Equal(Color.FromArgb(255, 100, 50).ToArgb(), store.LoadIconTextColor().ToArgb());
            Assert.Equal(TemperatureHistoryTheme.Light, store.LoadTemperatureHistoryTheme());
            Assert.False(store.LoadStartMinimized());
        }

        [Fact]
        public void SaveTemperatureHistoryTheme_CorruptedJson_CreatesSingleBackupAndRecoversWithDefaults()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{ invalid json }");
            string originalContent = File.ReadAllText(settingsFilePath);

            var ex = Record.Exception(() => store.SaveTemperatureHistoryTheme(TemperatureHistoryTheme.Dark));

            Assert.Null(ex);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Single(backupFiles);
            Assert.Equal(originalContent, File.ReadAllText(backupFiles[0]));

            string activeJson = File.ReadAllText(settingsFilePath);
            Assert.Contains("\"TemperatureHistoryTheme\"", activeJson);
            Assert.Contains("\"Dark\"", activeJson);
            Assert.Contains("\"IconTextColor\"", activeJson);
            Assert.Contains("#FFFFFF", activeJson);
            Assert.Contains("\"StartMinimized\"", activeJson);
            Assert.Contains("false", activeJson);

            Assert.Equal(TemperatureHistoryTheme.Dark, store.LoadTemperatureHistoryTheme());
            Assert.Equal(Color.White.ToArgb(), store.LoadIconTextColor().ToArgb());
            Assert.False(store.LoadStartMinimized());
        }

        [Fact]
        public void LoadIconTextColor_CorruptedJson_CreatesSingleBackupAndRecoversWithDefaults()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{ invalid json }");
            string originalContent = File.ReadAllText(settingsFilePath);

            Color result = store.LoadIconTextColor();

            Assert.Equal(Color.White.ToArgb(), result.ToArgb());

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Single(backupFiles);
            Assert.Equal(originalContent, File.ReadAllText(backupFiles[0]));

            string activeJson = File.ReadAllText(settingsFilePath);
            Assert.Contains("\"IconTextColor\"", activeJson);
            Assert.Contains("#FFFFFF", activeJson);
            Assert.Contains("\"TemperatureHistoryTheme\"", activeJson);
            Assert.Contains("\"Light\"", activeJson);
            Assert.Contains("\"StartMinimized\"", activeJson);
            Assert.Contains("false", activeJson);
        }

        [Fact]
        public void LoadTemperatureHistoryTheme_CorruptedJson_CreatesSingleBackupAndRecoversWithDefaults()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{ invalid json }");
            string originalContent = File.ReadAllText(settingsFilePath);

            TemperatureHistoryTheme result = store.LoadTemperatureHistoryTheme();

            Assert.Equal(TemperatureHistoryTheme.Light, result);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Single(backupFiles);
            Assert.Equal(originalContent, File.ReadAllText(backupFiles[0]));

            string activeJson = File.ReadAllText(settingsFilePath);
            Assert.Contains("\"TemperatureHistoryTheme\"", activeJson);
            Assert.Contains("\"Light\"", activeJson);
            Assert.Contains("\"IconTextColor\"", activeJson);
            Assert.Contains("#FFFFFF", activeJson);
            Assert.Contains("\"StartMinimized\"", activeJson);
            Assert.Contains("false", activeJson);
        }

        [Fact]
        public void LoadStartMinimized_CorruptedJson_CreatesSingleBackupAndRecoversWithDefaults()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{ invalid json }");
            string originalContent = File.ReadAllText(settingsFilePath);

            bool result = store.LoadStartMinimized();

            Assert.False(result);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Single(backupFiles);
            Assert.Equal(originalContent, File.ReadAllText(backupFiles[0]));

            string activeJson = File.ReadAllText(settingsFilePath);
            Assert.Contains("\"StartMinimized\"", activeJson);
            Assert.Contains("false", activeJson);
            Assert.Contains("\"IconTextColor\"", activeJson);
            Assert.Contains("#FFFFFF", activeJson);
            Assert.Contains("\"TemperatureHistoryTheme\"", activeJson);
            Assert.Contains("\"Light\"", activeJson);
        }

        [Fact]
        public void LoadSettings_AfterRecovery_SubsequentReadsDoNotCreateAdditionalBackups()
        {
            var store = CreateStore();
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{ invalid json }");

            store.LoadIconTextColor();
            store.LoadTemperatureHistoryTheme();
            store.LoadStartMinimized();

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Single(backupFiles);

            store.LoadIconTextColor();
            store.LoadTemperatureHistoryTheme();
            store.LoadStartMinimized();

            backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Single(backupFiles);
        }

        [Fact]
        public void LoadIconTextColor_BackupFails_PreservesCorruptedSettingsFile()
        {
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{ invalid json }");
            string originalContent = File.ReadAllText(settingsFilePath);

            var store = new AppSettingsStore(settingsFilePath, (src, dest) => throw new IOException("Simulated copy failure"));

            Color result = store.LoadIconTextColor();

            Assert.Equal(Color.White, result);

            string currentContent = File.ReadAllText(settingsFilePath);
            Assert.Equal(originalContent, currentContent);

            string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
            Assert.Empty(backupFiles);
        }

        [Fact]
        public void LoadIconTextColor_AtomicWriteFails_PreservesCorruptedSettingsFile()
        {
            string settingsFilePath = GetSettingsFilePath();
            File.WriteAllText(settingsFilePath, "{ invalid json }");
            string originalContent = File.ReadAllText(settingsFilePath);

            var originalAttributes = File.GetAttributes(settingsFilePath);
            File.SetAttributes(settingsFilePath, FileAttributes.ReadOnly);

            try
            {
                var store = CreateStore();

                Color result = store.LoadIconTextColor();

                Assert.Equal(Color.White, result);

                string[] backupFiles = Directory.GetFiles(_tempDirectory, "settings.json.corrupt-*");
                Assert.Single(backupFiles);
                Assert.Equal(originalContent, File.ReadAllText(backupFiles[0]));

                string currentContent = File.ReadAllText(settingsFilePath);
                Assert.Equal(originalContent, currentContent);

                string[] tempFiles = Directory.GetFiles(_tempDirectory, "*.tmp");
                Assert.Empty(tempFiles);
            }
            finally
            {
                File.SetAttributes(settingsFilePath, originalAttributes);
            }
        }
    }
}