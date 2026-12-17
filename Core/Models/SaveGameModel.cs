using System;

namespace Helion.Models;

public enum SaveVersion
{
    Undefined,
    Initial = 1,
    Version_12 = 2
}

public class SaveGameModel
{
    public GameFilesModel Files { get; set; }

    public string Text { get; set; } = string.Empty;
    public string MapName { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public string WorldFile { get; set; } = string.Empty;
    public string ImageFile { get; set; } = string.Empty;
    public string AppVersion { get; set; } = string.Empty;
    public int Version { get; set; }

    public SaveGameStats? SaveGameStats;
}
