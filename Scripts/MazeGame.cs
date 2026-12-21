using Godot;
using Godot.Collections;
using System;
using System.Collections.Generic;

public partial class MazeGame : Node2D, ISaveable
{
    public const int CellSize = 40;
    public string SaveKey => "meta_progress";

    // Īslaicīgie sesijas / mēģinājuma (run) dati:
    private int currentLevel = 1;
    private int lives = 3;
    private int runXp = 0;
    private bool runActive = true;

    // Pastāvīgie (meta-progress) dati — glabājas user://slot1.json:
    private int totalXp = 0;
    private int bestLevel = 1;
    private int runsCount = 0;

    private readonly MazeGenerator generator = new();
    private Node2D mazeContainer;
    private Player player;
    private SaveManager saveManager;
    private Label statusLabel;
    private Label messageLabel;

    public override void _Ready()
    {
        mazeContainer = GetNodeOrNull<Node2D>("MazeContainer");
        if (mazeContainer == null)
        {
            mazeContainer = new Node2D { Name = "MazeContainer" };
            AddChild(mazeContainer);
        }

        player = GetNodeOrNull<Player>("Player");
        saveManager = GetNodeOrNull<SaveManager>("SaveManager");
        statusLabel = GetNodeOrNull<Label>("HUD/StatusLabel");
        messageLabel = GetNodeOrNull<Label>("HUD/MessageLabel");

        if (saveManager != null)
        {
            saveManager.RegisterSaveable(this);
            saveManager.Load(1);
        }

        StartNewRun();
    }

    public override void _Process(double delta)
    {
        if (Input.IsActionJustPressed("regenerate"))
        {
            StartNewRun();
        }    }

    public void StartNewRun()
    {
        currentLevel = 1;
        lives = 3;
        runXp = 0;
        runActive = true;

        if (player != null)
        {
            player.SetPhysicsProcess(true);
            player.Modulate = Colors.White;
        }

        StartLevel();
        SetMessage("Sācies jauns mēģinājums! Sasniedz zaļo izeju (13, 13).");
    }

    private void StartLevel()
    {
        // GD.Randi() ir nejaušs katrā palaišanā; Time.GetTicksMsec() startā ir gandrīz vienāds, tāpēc labirints atkārtojās
        int seed = (int)(GD.Randi() % 1000000) + currentLevel * 97;
        int attempts = generator.GenerateValidMaze(seed);

        BuildMazeVisuals();
        SpawnExit();
        SpawnItemsAndHazards(seed);

        if (player != null)
        {
            player.GlobalPosition = GridToWorld(generator.StartPos);
        }

        bestLevel = Math.Max(bestLevel, currentLevel);
        UpdateHud();
        GD.Print($"[MazeGame] Līmenis {currentLevel} uzģenerēts ({attempts} mēģinājumi).");
    }

    private void BuildMazeVisuals()
    {
        foreach (Node child in mazeContainer.GetChildren())
        {
            child.QueueFree();
        }

        for (int x = 0; x < MazeGenerator.Width; x++)
        {
            for (int y = 0; y < MazeGenerator.Height; y++)
            {
                Vector2 topLeft = new(x * CellSize, y * CellSize);

                if (generator.GetCell(x, y) == 1)
                {
                    StaticBody2D wall = new()
                    {
                        Position = topLeft + new Vector2(CellSize / 2.0f, CellSize / 2.0f)
                    };
                    CollisionShape2D shape = new()
                    {
                        Shape = new RectangleShape2D { Size = new Vector2(CellSize, CellSize) }
                    };
                    wall.AddChild(shape);

                    ColorRect wallRect = new()
                    {
                        Size = new Vector2(CellSize - 2, CellSize - 2),
                        Position = new Vector2(-CellSize / 2.0f + 1, -CellSize / 2.0f + 1),
                        Color = new Color(0.18f, 0.2f, 0.25f)
                    };
                    wall.AddChild(wallRect);
                    mazeContainer.AddChild(wall);
                }
                else
                {
                    ColorRect floorRect = new()
                    {
                        Position = topLeft,
                        Size = new Vector2(CellSize - 2, CellSize - 2),
                        Color = new Color(0.28f, 0.31f, 0.36f)
                    };
                    mazeContainer.AddChild(floorRect);
                }
            }
        }
    }

    private void SpawnExit()
    {
        Area2D exitArea = new()
        {
            Name = "ExitZone",
            Position = GridToWorld(generator.ExitPos)
        };
        CollisionShape2D col = new()
        {
            Shape = new RectangleShape2D { Size = new Vector2(CellSize - 8, CellSize - 8) }
        };
        exitArea.AddChild(col);

        ColorRect rect = new()
        {
            Size = new Vector2(CellSize - 6, CellSize - 6),
            Position = new Vector2(-(CellSize - 6) / 2.0f, -(CellSize - 6) / 2.0f),
            Color = new Color(0.2f, 0.85f, 0.38f)
        };
        exitArea.AddChild(rect);
        exitArea.BodyEntered += OnExitReached;
        mazeContainer.AddChild(exitArea);
    }

    private void SpawnItemsAndHazards(int seed)
    {
        List<Vector2I> freeCells = generator.GetFreeFloorCells();
        Random rng = new Random(seed);

        // Sajaucam brīvo šūnu secību (Fisher-Yates shuffle)
        for (int i = freeCells.Count - 1; i > 0; i--)
        {
            int j = rng.Next(0, i + 1);
            (freeCells[i], freeCells[j]) = (freeCells[j], freeCells[i]);
        }

        int index = 0;
        List<Vector2I> collectibleCells = new();
        int collectibleCount = Math.Min(5, freeCells.Count);
        for (int i = 0; i < collectibleCount; i++)
        {
            collectibleCells.Add(freeCells[index]);
            CreateCollectible(GridToWorld(freeCells[index++]));
        }

        // Slazdu liek tikai tur, kur tas nenogriež ceļu uz izeju vai kristāliem
        HashSet<Vector2I> hazardCells = new();
        int hazardCount = 2 + currentLevel / 2;
        while (hazardCells.Count < hazardCount && index < freeCells.Count)
        {
            Vector2I cell = freeCells[index++];
            hazardCells.Add(cell);
            if (!AllReachable(hazardCells, collectibleCells))
            {
                hazardCells.Remove(cell);
                continue;
            }
            CreateHazard(GridToWorld(cell));
        }
    }

    // Jaunā līmeņa zonas fizika vienu soli vēl redz spēlētāju vecajā pozīcijā (pie iepriekšējās izejas),
    // tāpēc pārbaudām īsto attālumu, citādi izejas vai slazdi nostrādā, spēlētājam tiem nepieskaroties
    private static bool IsActuallyTouching(Node2D body, Node2D area)
    {
        return body.GlobalPosition.DistanceTo(area.GlobalPosition) <= 30.0f;
    }

    private bool AllReachable(HashSet<Vector2I> blocked, List<Vector2I> collectibleCells)
    {
        bool[,] visited = generator.ReachableCells(blocked);
        if (!visited[generator.ExitPos.X, generator.ExitPos.Y]) return false;
        foreach (Vector2I cell in collectibleCells)
        {
            if (!visited[cell.X, cell.Y]) return false;
        }
        return true;
    }

    private void CreateCollectible(Vector2 pos)
    {
        Area2D item = new() { Position = pos };
        CollisionShape2D col = new() { Shape = new CircleShape2D { Radius = 10.0f } };
        item.AddChild(col);

        ColorRect visual = new()
        {
            Size = new Vector2(16, 16),
            Position = new Vector2(-8, -8),
            Color = new Color(0.98f, 0.82f, 0.18f)
        };
        item.AddChild(visual);

        item.BodyEntered += body =>
        {
            if (!runActive || body is not Player || !IsActuallyTouching(body, item)) return;
            runXp += 15;
            SetMessage("Savākts materiāls (+15 XP)!");
            UpdateHud();
            item.QueueFree();
        };

        mazeContainer.AddChild(item);
    }

    private void CreateHazard(Vector2 pos)
    {
        Area2D hazard = new() { Position = pos };
        CollisionShape2D col = new() { Shape = new CircleShape2D { Radius = 11.0f } };
        hazard.AddChild(col);

        ColorRect visual = new()
        {
            Size = new Vector2(20, 20),
            Position = new Vector2(-10, -10),
            Color = new Color(0.92f, 0.22f, 0.25f)
        };
        hazard.AddChild(visual);

        hazard.BodyEntered += body =>
        {
            if (!runActive || body is not Player || !IsActuallyTouching(body, hazard)) return;
            lives--;
            SetMessage($"Uzkāpi uz slazda! Atlikušas dzīvības: {lives}");
            hazard.QueueFree();

            if (lives <= 0)
            {
                OnRunFailed();
            }
            else
            {
                UpdateHud();
            }
        };

        mazeContainer.AddChild(hazard);
    }

    private void OnExitReached(Node2D body)
    {
        if (!runActive || body is not Player) return;
        if (body.GlobalPosition.DistanceTo(GridToWorld(generator.ExitPos)) > CellSize) return;

        // Bonuss iet mēģinājuma XP; kopējam XP to pieskaita OnRunFailed(), lai tas netiktu skaitīts divreiz
        runXp += 25;
        currentLevel++;
        bestLevel = Math.Max(bestLevel, currentLevel);

        saveManager?.Save(1);

        SetMessage($"Līmenis pabeigts! Pārejam uz {currentLevel}. līmeni (+25 XP).");
        CallDeferred(nameof(StartLevel));
    }

    private void OnRunFailed()
    {
        runActive = false;
        if (player != null)
        {
            player.SetPhysicsProcess(false);
            player.Modulate = new Color(0.5f, 0.5f, 0.5f, 0.7f);
        }

        // Pieskaitām mēģinājuma XP pastāvīgajam progresam un saglabājam JSON failā
        totalXp += runXp;
        bestLevel = Math.Max(bestLevel, currentLevel);
        runsCount++;
        saveManager?.Save(1);

        UpdateHud();
        SetMessage($"MĒĢINĀJUMS BEIDZIES {currentLevel}. līmenī!\nKopējais XP saglabāts ({totalXp}). Nospied R jaunam mēģinājumam.");
    }

    public Dictionary SaveState()
    {
        return new Dictionary
        {
            ["total_xp"] = totalXp,
            ["best_level"] = bestLevel,
            ["runs_count"] = runsCount
        };
    }

    public void LoadState(Dictionary state)
    {
        if (state.ContainsKey("total_xp")) totalXp = state["total_xp"].AsInt32();
        if (state.ContainsKey("best_level")) bestLevel = state["best_level"].AsInt32();
        if (state.ContainsKey("runs_count")) runsCount = state["runs_count"].AsInt32();
    }

    private void UpdateHud()
    {
        if (statusLabel == null) return;

        statusLabel.Text =
            $"=== MĒĢINĀJUMS (RUN) ===\n" +
            $"Līmenis: {currentLevel}\n" +
            $"Dzīvības: {lives} / 3\n" +
            $"Mēģinājuma XP: {runXp}\n\n" +
            $"=== META-PROGRESS (JSON) ===\n" +
            $"Kopējais XP: {totalXp}\n" +
            $"Rekorda līmenis: {bestLevel}\n" +
            $"Mēģinājumi: {runsCount}\n\n" +
            $"[WASD — kustība | R — jauns mēģinājums]";
    }

    private void SetMessage(string text)
    {
        if (messageLabel != null)
        {
            messageLabel.Text = text;
        }
        GD.Print($"[MazeGame] {text}");
    }

    private Vector2 GridToWorld(Vector2I cell)
    {
        return new Vector2(cell.X * CellSize + CellSize / 2.0f, cell.Y * CellSize + CellSize / 2.0f);
    }
}
