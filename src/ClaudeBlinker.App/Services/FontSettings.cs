using System.IO;
using System.Text.Json;

namespace ClaudeBlinker.Services;

public class FontSettings
{
    public string FontFamily { get; set; } = "Pretendard";
    public double FontSize   { get; set; } = 14;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ClaudeCodeTaskbarWatcher", "font.json");

    public static FontSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<FontSettings>(File.ReadAllText(FilePath)) ?? new FontSettings();
        }
        catch { }
        return new FontSettings();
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
}
