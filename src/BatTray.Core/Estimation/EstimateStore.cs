using System.Text.Json;
using System.Text.Json.Serialization;
using BatTray.Core.Settings;

namespace BatTray.Core.Estimation;

/// <summary>Loads and saves battery estimates (default: %AppData%\KoratSolutions\BatTray\estimates.json).</summary>
public sealed class EstimateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public EstimateStore(string? path = null)
    {
        Path = path ?? System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "KoratSolutions", "BatTray", "estimates.json");
    }

    public string Path { get; }

    private bool _unreadable;

    /// <summary>Returns the saved estimates, or none when the file is missing or unreadable.</summary>
    public IReadOnlyList<BatteryEstimate> Load()
    {
        _unreadable = false;
        try
        {
            if (!File.Exists(Path))
                return [];
            return JsonSerializer.Deserialize<List<BatteryEstimate>>(File.ReadAllText(Path), JsonOptions) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _unreadable = true;
            CoreDiagnostics.Write($"Estimates file unreadable ({ex.Message}); starting without estimates.");
            return [];
        }
    }

    /// <summary>Writes the estimates atomically (temp file + replace).</summary>
    public void Save(IReadOnlyList<BatteryEstimate> estimates)
    {
        var directory = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        if (_unreadable)
        {
            UnreadableFile.Keep(Path);
            _unreadable = false;
        }
        var temp = Path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(estimates, JsonOptions));
        File.Move(temp, Path, overwrite: true);
    }
}
