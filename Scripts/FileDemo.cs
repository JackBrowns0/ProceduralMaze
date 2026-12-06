using Godot;

public partial class FileDemo : Node
{
    private const string TextPath = "user://save.txt";

    public override void _Ready()
    {
        using (FileAccess writeFile = FileAccess.Open(TextPath, FileAccess.ModeFlags.Write))
        {
            if (writeFile != null)
            {
                writeFile.StoreString("Sveiks, fails! Šis teksts glabājas diskā.");
            }
        }

        if (FileAccess.FileExists(TextPath))
        {
            using FileAccess readFile = FileAccess.Open(TextPath, FileAccess.ModeFlags.Read);
            if (readFile != null)
            {
                GD.Print("[FileDemo] Nolasītais teksts: ", readFile.GetAsText());
            }
        }

        GD.Print("[FileDemo] Pilnais ceļš diskā: ", ProjectSettings.GlobalizePath("user://"));

        SaveManager saveManager = new();
        saveManager.SaveScore(150);
        int score = saveManager.LoadScore();
        saveManager.Free();
        GD.Print("[FileDemo] Pašreizējais rekords: ", score);
    }
}
