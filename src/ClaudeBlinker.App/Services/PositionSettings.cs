using System.IO;
using System.Text.Json;

namespace ClaudeBlinker.Services;

public class PositionSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ClaudeCodeTaskbarWatcher", "position.json");

    public double Left { get; set; } = -1;
    public double Top { get; set; } = -1;

    public static PositionSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                return JsonSerializer.Deserialize<PositionSettings>(json) ?? new PositionSettings();
            }
        }
        catch { }
        return new PositionSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch { }
    }

    public bool HasSavedPosition => Left >= 0 && Top >= 0;
}
