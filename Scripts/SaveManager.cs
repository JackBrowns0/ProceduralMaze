using Godot;
using Godot.Collections;

public partial class SaveManager : Node
{
    private const string ScorePath = "user://score.bin";
    private const string JsonPath = "user://save.json";

    public void SaveScore(int score)
    {
        using FileAccess file = FileAccess.Open(ScorePath, FileAccess.ModeFlags.Write);
        if (file != null)
        {
            file.Store32((uint)score);
            GD.Print($"[SaveManager] Rezultāts {score} saglabāts failā {ScorePath}");
        }
        else
        {
            GD.PrintErr($"[SaveManager] Neizdevās atvērt {ScorePath} rakstīšanai!");
        }
    }

    public int LoadScore()
    {
        if (!FileAccess.FileExists(ScorePath))
        {
            GD.Print("[SaveManager] Saglabāšanas fails vēl neeksistē — atgriežam 0.");
            return 0;
        }

        using FileAccess file = FileAccess.Open(ScorePath, FileAccess.ModeFlags.Read);
        if (file != null)
        {
            int loaded = (int)file.Get32();
            GD.Print($"[SaveManager] Ielādēts rezultāts: {loaded}");
            return loaded;
        }
        return 0;
    }

    public void SaveJson(string playerName, int level, int score)
    {
        Dictionary saveData = new()
        {
            ["player_name"] = playerName,
            ["level"] = level,
            ["score"] = score
        };

        string jsonText = Json.Stringify(saveData, "    ");

        using FileAccess file = FileAccess.Open(JsonPath, FileAccess.ModeFlags.Write);
        if (file != null)
        {
            file.StoreString(jsonText);
            GD.Print($"[SaveManager] JSON saglabāts failā {JsonPath}:\n{jsonText}");
        }
    }

    public Dictionary LoadJson()
    {
        if (!FileAccess.FileExists(JsonPath))
        {
            GD.PrintErr($"[SaveManager] Fails {JsonPath} nav atrasts — lietojam noklusējumus.");
            return CreateDefaultData();
        }

        using FileAccess file = FileAccess.Open(JsonPath, FileAccess.ModeFlags.Read);
        if (file == null) return CreateDefaultData();

        string text = file.GetAsText();
        Json json = new();
        Error err = json.Parse(text);

        if (err != Error.Ok)
        {
            GD.PrintErr($"[SaveManager] Bojāts JSON fails (rinda {json.GetErrorLine()}: {json.GetErrorMessage()}) — lietojam noklusējumus!");
            return CreateDefaultData();
        }

        return json.Data.AsGodotDictionary();
    }

    private Dictionary CreateDefaultData()
    {
        return new Dictionary
        {
            ["player_name"] = "Viesis",
            ["level"] = 1,
            ["score"] = 0
        };
    }
}
