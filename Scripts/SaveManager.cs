using Godot;
using Godot.Collections;
using System.Collections.Generic;

public partial class SaveManager : Node
{
    private const int CurrentVersion = 1;

    [Export] public float AutosaveInterval { get; set; } = 10.0f;

    private readonly List<ISaveable> saveables = new();
    private double autosaveTimer = 0.0;

    public string SlotPath(int slot) => $"user://slot{slot}.json";

    public bool SlotExists(int slot) => FileAccess.FileExists(SlotPath(slot));

    public void RegisterSaveable(ISaveable item)
    {
        if (item != null && !saveables.Contains(item))
        {
            saveables.Add(item);
        }
    }

    public override void _Process(double delta)
    {
        if (saveables.Count == 0) return;

        autosaveTimer += delta;
        if (autosaveTimer >= AutosaveInterval)
        {
            autosaveTimer = 0.0;
            Save(0);
            GD.Print("[SaveManager] Automātiskā saglabāšana (autosave) pabeigta 0. vietā.");
        }
    }

    public void Save(int slot)
    {
        Dictionary allData = new()
        {
            ["version"] = CurrentVersion,
            ["timestamp"] = Time.GetUnixTimeFromSystem()
        };

        foreach (ISaveable item in saveables)
        {
            allData[item.SaveKey] = item.SaveState();
        }

        SaveSlotData(slot, allData);
    }

    public bool Load(int slot)
    {
        Dictionary allData = LoadSlotData(slot);
        if (allData.Count == 0) return false;

        if (!allData.ContainsKey("version") || allData["version"].AsInt32() != CurrentVersion)
        {
            GD.PrintErr($"[SaveManager] Nesaderīga faila versija {slot}. vietā (gaidīta v{CurrentVersion}) — ielāde atcelta!");
            return false;
        }

        foreach (ISaveable item in saveables)
        {
            if (allData.ContainsKey(item.SaveKey))
            {
                item.LoadState(allData[item.SaveKey].AsGodotDictionary());
            }
        }

        GD.Print($"[SaveManager] Veiksmīgi ielādēta {slot}. vieta.");
        return true;
    }

    public void SaveSlotData(int slot, Dictionary data)
    {
        string path = SlotPath(slot);
        using FileAccess file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (file != null)
        {
            file.StoreString(Json.Stringify(data, "    "));
            GD.Print($"[SaveManager] Saglabāta {slot}. vieta ({path})");
        }
    }

    public Dictionary LoadSlotData(int slot)
    {
        if (!SlotExists(slot)) return new Dictionary();

        using FileAccess file = FileAccess.Open(SlotPath(slot), FileAccess.ModeFlags.Read);
        if (file == null) return new Dictionary();

        Json json = new();
        Error err = json.Parse(file.GetAsText());
        if (err != Error.Ok)
        {
            GD.PrintErr($"[SaveManager] Bojāts JSON {slot}. vietā!");
            return new Dictionary();
        }

        return json.Data.AsGodotDictionary();
    }
}
