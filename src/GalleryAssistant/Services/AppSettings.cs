using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace GalleryAssistant.Services
{
    /// <summary>
    /// Preferences for the v2 library manager. This is stored in a new location/name and
    /// deliberately does not read or migrate data from earlier versions of the application.
    /// </summary>
    [DataContract]
    public sealed class AppSettings
    {
        [DataMember] public int SettingsVersion { get; set; }
        [DataMember] public string ExternalRoot { get; set; }
        [DataMember] public string GameRoot { get; set; }
        [DataMember] public string SelectedUid { get; set; }

        [DataMember] public string ThemeMode { get; set; }
        [DataMember] public string DisplayKind { get; set; }
        [DataMember] public int ThumbSize { get; set; }
        [DataMember] public bool SortDescending { get; set; }
        [DataMember] public bool LogExpanded { get; set; }

        [DataMember] public string ExportScope { get; set; }
        [DataMember] public bool ExportOverwrite { get; set; }
        [DataMember] public bool ExportDeleteBuiltIn { get; set; }

        [DataMember] public string DeleteMode { get; set; }
        [DataMember] public bool SuppressDeleteCompletionPrompt { get; set; }

        [DataMember] public string ZipScope { get; set; }
        [DataMember] public bool ZipIncludeOriginal { get; set; }
        [DataMember] public bool ZipIncludeThumbnail { get; set; }
        [DataMember] public bool ZipIncludePreview { get; set; }
        [DataMember] public bool ZipIncludeCache { get; set; }
        [DataMember] public bool ZipIncludeTn { get; set; }
        [DataMember] public bool ZipIncludeUp { get; set; }
        [DataMember] public bool ZipIncludeManifest { get; set; }
        [DataMember] public string ZipCompression { get; set; }
        [DataMember] public string LastZipDirectory { get; set; }

        [DataMember] public bool HasWindowBounds { get; set; }
        [DataMember] public double WindowWidth { get; set; }
        [DataMember] public double WindowHeight { get; set; }
        [DataMember] public double WindowLeft { get; set; }
        [DataMember] public double WindowTop { get; set; }
        [DataMember] public bool WindowMaximized { get; set; }

        public static string SettingsDirectory
        {
            get
            {
                string overrideDirectory = Environment.GetEnvironmentVariable("GALLERY_SETTINGS_DIR");
                if (!string.IsNullOrEmpty(overrideDirectory)) return overrideDirectory;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "PetitGalleryAssistant");
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(SettingsDirectory, "settings.json"); }
        }

        public AppSettings()
        {
            SetDefaults();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            SetDefaults();
        }

        private void SetDefaults()
        {
            ThemeMode = "System";
            DisplayKind = "Thumbnail";
            SettingsVersion = 0;
            ThumbSize = 200;
            SortDescending = true;
            LogExpanded = false;
            ExportScope = "OnlyNew";
            ExportOverwrite = false;
            ExportDeleteBuiltIn = false;
            DeleteMode = "Recycle";
            SuppressDeleteCompletionPrompt = false;
            ZipScope = "Selected";
            ZipIncludeOriginal = true;
            ZipIncludeThumbnail = true;
            ZipIncludePreview = true;
            ZipIncludeCache = false;
            ZipIncludeTn = false;
            ZipIncludeUp = false;
            ZipIncludeManifest = false;
            ZipCompression = "Fastest";
            HasWindowBounds = false;
            WindowWidth = 1360;
            WindowHeight = 860;
            WindowMaximized = false;
        }

        public void Normalize()
        {
            if (ThumbSize < 120) ThumbSize = 120;
            if (ThumbSize > 320) ThumbSize = 320;
            if (string.IsNullOrEmpty(ThemeMode)) ThemeMode = "System";
            if (string.IsNullOrEmpty(DisplayKind)) DisplayKind = "Thumbnail";
            if (string.IsNullOrEmpty(ExportScope)) ExportScope = "OnlyNew";
            if (string.IsNullOrEmpty(DeleteMode)) DeleteMode = "Recycle";
            if (string.IsNullOrEmpty(ZipScope)) ZipScope = "Selected";
            if (string.IsNullOrEmpty(ZipCompression)) ZipCompression = "Fastest";
            if (WindowWidth < 1000) WindowWidth = 1360;
            if (WindowHeight < 650) WindowHeight = 860;
        }

        private void ApplyMigrations()
        {
            if (SettingsVersion < 1)
            {
                // Migrate legacy settings once. Keep the schema independent of the release version.
                DisplayKind = "Thumbnail";
                SettingsVersion = 1;
            }
        }

        public static AppSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    var fresh = new AppSettings();
                    fresh.Normalize();
                    fresh.ApplyMigrations();
                    return fresh;
                }
                using (var stream = File.OpenRead(SettingsPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AppSettings));
                    var settings = (AppSettings)serializer.ReadObject(stream);
                    if (settings == null)
                    {
                        var fallbackSettings = new AppSettings();
                        fallbackSettings.Normalize();
                        fallbackSettings.ApplyMigrations();
                        return fallbackSettings;
                    }
                    settings.Normalize();
                    settings.ApplyMigrations();
                    return settings;
                }
            }
            catch (Exception)
            {
                var fallback = new AppSettings();
                fallback.Normalize();
                fallback.ApplyMigrations();
                return fallback;
            }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                string tempPath = SettingsPath + ".tmp";
                using (var stream = File.Create(tempPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AppSettings));
                    serializer.WriteObject(stream, this);
                }
                if (File.Exists(SettingsPath)) File.Delete(SettingsPath);
                File.Move(tempPath, SettingsPath);
            }
            catch (Exception)
            {
                // Settings are a convenience; never block the app because they cannot be saved.
            }
        }
    }
}
