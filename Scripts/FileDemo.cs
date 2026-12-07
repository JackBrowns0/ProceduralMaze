using Godot;
using Godot.Collections;

public partial class FileDemo : Node
{
    public override void _Ready()
    {
        SaveManager saveManager = new();

        saveManager.SaveJson("Anna", 5, 150);

        Dictionary loaded = saveManager.LoadJson();
        saveManager.Free();

        string name = loaded["player_name"].AsString();
        int level = loaded["level"].AsInt32();
        int score = loaded["score"].AsInt32();

        GD.Print($"[FileDemo] Ielādēts — Spēlētājs: {name}, Līmenis: {level} (+1 = {level + 1}), Punkti: {score}");
    }
}
