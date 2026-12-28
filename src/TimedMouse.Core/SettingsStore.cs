using System.Text.Json;

namespace TimedMouse.Core;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly string _directory;
    private readonly string _filePath;

    public SettingsStore(string? directory = null)
    {
        // The environment override keeps automated UI tests away from the
        // user's real configuration and also enables portable test setups.
        var environmentOverride = Environment.GetEnvironmentVariable("TIMEDMOUSE_SETTINGS_DIR");
        _directory = directory
            ?? (!string.IsNullOrWhiteSpace(environmentOverride)
                ? environmentOverride
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimedMouse"));
        _filePath = Path.Combine(_directory, "settings.json");
    }

    public string FilePath => _filePath;

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(_filePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions) ?? new AppSettings();
            settings.Normalize();
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // A damaged or unreadable settings file must never prevent the
            // widget from starting; fall back to the known-good defaults.
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        settings.Normalize();
        Directory.CreateDirectory(_directory);

        var json = JsonSerializer.Serialize(settings, SerializerOptions);
        var temporaryPath = _filePath + ".tmp";
        File.WriteAllText(temporaryPath, json);
        File.Move(temporaryPath, _filePath, overwrite: true);
    }
}
