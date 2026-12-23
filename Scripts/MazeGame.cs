using Godot;
using Godot.Collections;
using System;
using System.Collections.Generic;

public partial class MazeGame : Node2D, ISaveable
{
    public const int CellSize = 40;
    private const int MaxLives = 3;
    public string SaveKey => "meta_progress";

    // Viena ierobežota "akmens pazemes" palete visai spēlei
    private static readonly Color Mortar = new("2e241c");
    private static readonly Color Stone = new("4a3b30");
    private static readonly Color StoneLight = new("5e4b3c");
    private static readonly Color Grout = new("a8936b");
    private static readonly Color SandA = new("c9b48a");
    private static readonly Color SandB = new("c0ab81");
    private static readonly Color Amber = new("e8a33a");
    private static readonly Color AmberLight = new("f5c46a");
    private static readonly Color Steel = new("8a8f96");
    private static readonly Color SteelDark = new("5a5e64");
    private static readonly Color Brass = new("d4b04c");
    private static readonly Color HeartRed = new("b8423a");
    private static readonly Color Wood = new("7a4f2a");
    private static readonly Color WoodDark = new("553519");
    private static readonly Color Doorway = new("1a120c");
    private static readonly Color Cream = new("efe3c8");
    private static readonly Color Ink = new("2b1d14");

    // Īslaicīgie sesijas / mēģinājuma (run) dati:
    private int currentLevel = 1;
    private int lives = MaxLives;
    private int runXp = 0;
    private bool runActive = true;
    private bool hasKey = false;
    private double timeLeft = 0.0;

    // Pastāvīgie (meta-progress) dati — glabājas user://slot1.json:
    private int totalXp = 0;
    private int bestLevel = 1;
    private int runsCount = 0;

    private readonly MazeGenerator generator = new();
    private readonly Random rng = new();
    private Node2D mazeContainer;
    private Player player;
    private SaveManager saveManager;
    private Label statusLabel;
    private Label messageLabel;
    private ColorRect fadeRect;
    private ShaderMaterial fogMaterial;
    private Camera2D camera;
    private Node2D exitVisual;
    private readonly List<Polygon2D> heartIcons = new();
    private float shakeStrength = 0.0f;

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
        statusLabel = GetNodeOrNull<Label>("HUD/Panel/StatusLabel");
        messageLabel = GetNodeOrNull<Label>("HUD/Panel/MessageLabel");
        fadeRect = GetNodeOrNull<ColorRect>("FadeLayer/Fade");

        SetupCamera();
        SetupFog();
        SetupPlayerLook();
        SetupHearts(GetNodeOrNull<Control>("HUD/Panel"));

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
        }

        UpdateFog();
        UpdateShake(delta);

        if (!runActive) return;

        timeLeft -= delta;
        if (timeLeft <= 0.0)
        {
            timeLeft = LevelTime();
            SetMessage("Laiks beidzās! -1 dzīvība, taimeris sākas no jauna.");
            Damage();
        }
        UpdateHud();
    }

    public void StartNewRun()
    {
        currentLevel = 1;
        lives = MaxLives;
        runXp = 0;
        runActive = true;

        if (player != null)
        {
            player.SetPhysicsProcess(true);
            player.Modulate = Colors.White;
        }

        StartLevel();
        SetMessage("Jauns mēģinājums. Atrodi atslēgu un tiec līdz durvīm.");
    }

    private void StartLevel()
    {
        int seed = (int)(GD.Randi() % 1000000) + currentLevel * 97;
        int attempts = generator.GenerateValidMaze(seed);

        hasKey = false;
        timeLeft = LevelTime();

        BuildMazeVisuals();
        SpawnExit();
        SpawnPickupsAndHazards(seed);

        if (player != null)
        {
            player.GlobalPosition = GridToWorld(generator.StartPos);
        }

        bestLevel = Math.Max(bestLevel, currentLevel);
        UpdateHud();
        FadeIn();
        GD.Print($"[MazeGame] Līmenis {currentLevel} uzģenerēts ({attempts} mēģinājumi).");
    }

    private double LevelTime() => Math.Max(20.0, 45.0 - (currentLevel - 1) * 2.0);

    private float FogRadius() => Math.Max(80.0f, 140.0f - (currentLevel - 1) * 6.0f);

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
                    wall.AddChild(new CollisionShape2D
                    {
                        Shape = new RectangleShape2D { Size = new Vector2(CellSize, CellSize) }
                    });
                    AddBricks(wall, x, y);
                    mazeContainer.AddChild(wall);
                }
                else
                {
                    AddFloorTile(topLeft, x, y);
                }
            }
        }
    }

    private static void AddBricks(Node2D wall, int x, int y)
    {
        Vector2 o = new(-CellSize / 2.0f, -CellSize / 2.0f);
        wall.AddChild(new ColorRect { Position = o, Size = new Vector2(CellSize, CellSize), Color = Mortar });

        // Trīs ķieģeļu rindas; katra otrā rinda nobīdīta, kā īstā mūrī
        const float rowH = CellSize / 3.0f;
        for (int row = 0; row < 3; row++)
        {
            bool shifted = (row + y) % 2 == 1;
            float start = shifted ? -CellSize / 2.0f : 0.0f;
            for (float bx = start; bx < CellSize; bx += CellSize / 2.0f)
            {
                float left = Math.Max(bx, 0.0f);
                float right = Math.Min(bx + CellSize / 2.0f, CellSize);
                if (right - left < 4.0f) continue;

                // Neliela, bet noteikta toņa atšķirība katram ķieģelim
                bool light = ((x * 7 + y * 13 + row * 5 + (int)bx) & 3) == 0;
                wall.AddChild(new ColorRect
                {
                    Position = o + new Vector2(left + 1, row * rowH + 1),
                    Size = new Vector2(right - left - 2, rowH - 2),
                    Color = light ? StoneLight : Stone
                });
            }
        }
    }

    private void AddFloorTile(Vector2 topLeft, int x, int y)
    {
        mazeContainer.AddChild(new ColorRect { Position = topLeft, Size = new Vector2(CellSize, CellSize), Color = Grout });
        mazeContainer.AddChild(new ColorRect
        {
            Position = topLeft + new Vector2(1, 1),
            Size = new Vector2(CellSize - 2, CellSize - 2),
            Color = ((x * 3 + y * 5) % 4 == 0) ? SandB : SandA
        });
    }

    private void SpawnExit()
    {
        Area2D exitArea = new()
        {
            Name = "ExitZone",
            Position = GridToWorld(generator.ExitPos)
        };
        exitArea.AddChild(new CollisionShape2D
        {
            Shape = new RectangleShape2D { Size = new Vector2(CellSize - 8, CellSize - 8) }
        });

        exitVisual = new Node2D();
        DrawDoor(exitVisual, false);
        exitArea.AddChild(exitVisual);

        exitArea.BodyEntered += OnExitReached;
        mazeContainer.AddChild(exitArea);
    }

    private static void DrawDoor(Node2D door, bool open)
    {
        foreach (Node child in door.GetChildren())
        {
            child.QueueFree();
        }

        const float h = 17.0f;
        door.AddChild(new ColorRect { Position = new Vector2(-h - 2, -h - 2), Size = new Vector2(2 * h + 4, 2 * h + 4), Color = WoodDark });

        if (open)
        {
            // Atvērtas durvis: tumša eja ar kāpnēm uz leju
            door.AddChild(new ColorRect { Position = new Vector2(-h, -h), Size = new Vector2(2 * h, 2 * h), Color = Doorway });
            for (int i = 0; i < 3; i++)
            {
                float y = -h + 8 + i * 9;
                float inset = 4 + i * 3;
                door.AddChild(new ColorRect { Position = new Vector2(-h + inset, y), Size = new Vector2(2 * (h - inset), 3), Color = Stone });
            }
            return;
        }

        // Aizslēgtas durvis: trīs dēļi un misiņa slēdzene
        float plankW = 2 * h / 3.0f;
        for (int i = 0; i < 3; i++)
        {
            door.AddChild(new ColorRect
            {
                Position = new Vector2(-h + i * plankW + 1, -h),
                Size = new Vector2(plankW - 2, 2 * h),
                Color = Wood
            });
        }
        door.AddChild(new ColorRect { Position = new Vector2(4, -2), Size = new Vector2(5, 6), Color = Brass });
    }

    private void SpawnPickupsAndHazards(int seed)
    {
        List<Vector2I> freeCells = generator.GetFreeFloorCells();
        Random levelRng = new Random(seed);

        // Sajaucam brīvo šūnu secību (Fisher-Yates shuffle)
        for (int i = freeCells.Count - 1; i > 0; i--)
        {
            int j = levelRng.Next(0, i + 1);
            (freeCells[i], freeCells[j]) = (freeCells[j], freeCells[i]);
        }

        int index = 0;
        List<Vector2I> mustReach = new();

        if (index < freeCells.Count)
        {
            mustReach.Add(freeCells[index]);
            CreatePickup(GridToWorld(freeCells[index++]), PickupKind.Key);
        }

        int crystalCount = Math.Min(5, freeCells.Count - index);
        for (int i = 0; i < crystalCount; i++)
        {
            mustReach.Add(freeCells[index]);
            CreatePickup(GridToWorld(freeCells[index++]), PickupKind.Crystal);
        }

        if (index < freeCells.Count && levelRng.NextDouble() < 0.4)
        {
            mustReach.Add(freeCells[index]);
            CreatePickup(GridToWorld(freeCells[index++]), PickupKind.Heart);
        }

        // Slazdu liek tikai tur, kur tas nenogriež ceļu uz izeju, atslēgu vai priekšmetiem
        HashSet<Vector2I> hazardCells = new();
        int hazardCount = 3 + currentLevel;
        while (hazardCells.Count < hazardCount && index < freeCells.Count)
        {
            Vector2I cell = freeCells[index++];
            hazardCells.Add(cell);
            if (!AllReachable(hazardCells, mustReach))
            {
                hazardCells.Remove(cell);
                continue;
            }
            CreateHazard(GridToWorld(cell));
        }
    }

    private enum PickupKind { Crystal, Key, Heart }

    private void CreatePickup(Vector2 pos, PickupKind kind)
    {
        Area2D item = new() { Position = pos };
        item.AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = 10.0f } });

        Color burstColor;
        switch (kind)
        {
            case PickupKind.Key:
                Node2D key = new() { Scale = new Vector2(1.5f, 1.5f) };
                key.AddChild(new Polygon2D { Polygon = KeyShape(), Color = Brass });
                key.AddChild(new Polygon2D { Polygon = Circle(2.0f, 8), Position = new Vector2(-6, 0), Color = Ink });
                item.AddChild(key);
                burstColor = Brass;
                break;
            case PickupKind.Heart:
                item.AddChild(new Polygon2D { Polygon = HeartShape(9.0f), Color = HeartRed });
                burstColor = HeartRed;
                break;
            default:
                // Slīpēts kristāls: tumšāka un gaišāka šķautne, bez spīduma
                item.AddChild(new Polygon2D
                {
                    Polygon = new[] { new Vector2(0, -10), new Vector2(7, -2), new Vector2(0, 10), new Vector2(-7, -2) },
                    Color = Amber
                });
                item.AddChild(new Polygon2D
                {
                    Polygon = new[] { new Vector2(0, -10), new Vector2(0, 10), new Vector2(-7, -2) },
                    Color = AmberLight
                });
                burstColor = AmberLight;
                break;
        }

        item.BodyEntered += body =>
        {
            if (!runActive || body is not Player || !IsActuallyTouching(body, item)) return;

            switch (kind)
            {
                case PickupKind.Crystal:
                    runXp += 15;
                    SetMessage("Kristāls: +15 XP.");
                    break;
                case PickupKind.Key:
                    hasKey = true;
                    DrawDoor(exitVisual, true);
                    SetMessage("Atslēga atrasta. Durvis ir vaļā.");
                    break;
                case PickupKind.Heart:
                    if (lives < MaxLives) lives++;
                    SetMessage("Sirds: +1 dzīvība.");
                    break;
            }

            Sparkle(item.GlobalPosition, burstColor);
            UpdateHud();
            item.QueueFree();
        };

        mazeContainer.AddChild(item);
    }

    private void CreateHazard(Vector2 pos)
    {
        Area2D hazard = new() { Position = pos };
        hazard.AddChild(new CollisionShape2D { Shape = new CircleShape2D { Radius = 11.0f } });

        // Grīdas plāksne ar četriem tērauda smailēm
        hazard.AddChild(new ColorRect { Position = new Vector2(-13, -13), Size = new Vector2(26, 26), Color = SteelDark });
        Vector2[] offsets = { new(-6, -6), new(6, -6), new(-6, 6), new(6, 6) };
        foreach (Vector2 o in offsets)
        {
            hazard.AddChild(new Polygon2D
            {
                Polygon = new[] { new Vector2(0, -5), new Vector2(4, 4), new Vector2(-4, 4) },
                Position = o,
                Color = Steel
            });
        }

        hazard.BodyEntered += body =>
        {
            if (!runActive || body is not Player || !IsActuallyTouching(body, hazard)) return;
            SetMessage($"Smailes! Atlikušas dzīvības: {lives - 1}");
            hazard.QueueFree();
            Damage();
        };

        mazeContainer.AddChild(hazard);
    }

    private static Vector2[] KeyShape()
    {
        return new[]
        {
            new Vector2(-10, -5), new Vector2(-2, -5), new Vector2(-1, -2), new Vector2(10, -2),
            new Vector2(10, 4), new Vector2(7, 4), new Vector2(7, 2), new Vector2(4, 2),
            new Vector2(4, 4), new Vector2(-1, 4), new Vector2(-2, 5), new Vector2(-10, 5)
        };
    }

    private static Vector2[] HeartShape(float s)
    {
        float k = s / 9.0f;
        return new[]
        {
            new Vector2(0, 8) * k, new Vector2(-8, 0) * k, new Vector2(-9, -4) * k, new Vector2(-6, -8) * k,
            new Vector2(-2, -7) * k, new Vector2(0, -4) * k, new Vector2(2, -7) * k, new Vector2(6, -8) * k,
            new Vector2(9, -4) * k, new Vector2(8, 0) * k
        };
    }

    private static Vector2[] Circle(float radius, int points)
    {
        Vector2[] circle = new Vector2[points];
        for (int i = 0; i < points; i++)
        {
            float a = Mathf.Tau * i / points;
            circle[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
        }
        return circle;
    }

    private void Damage()
    {
        lives--;
        shakeStrength = 5.0f;
        if (player != null)
        {
            Tween flash = player.CreateTween();
            flash.TweenProperty(player, "modulate", new Color(1, 0.45f, 0.4f), 0.06);
            flash.TweenProperty(player, "modulate", Colors.White, 0.2);
        }

        if (lives <= 0)
        {
            OnRunFailed();
        }
        else
        {
            UpdateHud();
        }
    }

    private void OnExitReached(Node2D body)
    {
        if (!runActive || body is not Player) return;
        if (body.GlobalPosition.DistanceTo(GridToWorld(generator.ExitPos)) > CellSize) return;

        if (!hasKey)
        {
            SetMessage("Durvis ir aizslēgtas. Vajag atslēgu.");
            return;
        }

        // Bonuss iet mēģinājuma XP; kopējam XP to pieskaita OnRunFailed(), lai tas netiktu skaitīts divreiz
        runXp += 25;
        currentLevel++;
        bestLevel = Math.Max(bestLevel, currentLevel);

        saveManager?.Save(1);

        SetMessage($"Līmenis pabeigts: +25 XP. Tālāk {currentLevel}. līmenis.");
        CallDeferred(nameof(StartLevel));
    }

    private void OnRunFailed()
    {
        runActive = false;
        lives = 0;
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
        SetMessage($"Mēģinājums beidzās {currentLevel}. līmenī. Kopējais XP saglabāts ({totalXp}). Spied R, lai sāktu no jauna.");
    }

    // Jaunā līmeņa zonas fizika vienu soli vēl redz spēlētāju vecajā pozīcijā (pie iepriekšējās izejas),
    // tāpēc pārbaudām īsto attālumu, citādi izejas vai slazdi nostrādā, spēlētājam tiem nepieskaroties
    private static bool IsActuallyTouching(Node2D body, Node2D area)
    {
        return body.GlobalPosition.DistanceTo(area.GlobalPosition) <= 30.0f;
    }

    private bool AllReachable(HashSet<Vector2I> blocked, List<Vector2I> mustReach)
    {
        bool[,] visited = generator.ReachableCells(blocked);
        if (!visited[generator.ExitPos.X, generator.ExitPos.Y]) return false;
        foreach (Vector2I cell in mustReach)
        {
            if (!visited[cell.X, cell.Y]) return false;
        }
        return true;
    }

    private void SetupPlayerLook()
    {
        if (player == null) return;
        player.ZIndex = 5;
        player.GetNodeOrNull("Visual")?.QueueFree();
        player.AddChild(new Polygon2D { Polygon = Circle(12.0f, 20), Color = Ink });
        player.AddChild(new Polygon2D { Polygon = Circle(10.0f, 20), Color = Cream });
    }

    private void SetupHearts(Control panel)
    {
        if (panel == null) return;
        for (int i = 0; i < MaxLives; i++)
        {
            Node2D holder = new() { Position = new Vector2(32 + i * 28, 34) };
            holder.AddChild(new Polygon2D { Polygon = HeartShape(11.0f), Color = Ink });
            Polygon2D fill = new() { Polygon = HeartShape(9.0f), Color = HeartRed };
            holder.AddChild(fill);
            heartIcons.Add(fill);
            panel.AddChild(holder);
        }
    }

    private void SetupCamera()
    {
        camera = new Camera2D { AnchorMode = Camera2D.AnchorModeEnum.FixedTopLeft };
        AddChild(camera);
        camera.MakeCurrent();
    }

    private void UpdateShake(double delta)
    {
        if (camera == null) return;
        if (shakeStrength > 0.1f)
        {
            camera.Offset = new Vector2(
                (float)(rng.NextDouble() * 2 - 1) * shakeStrength,
                (float)(rng.NextDouble() * 2 - 1) * shakeStrength);
            shakeStrength = Mathf.Lerp(shakeStrength, 0.0f, (float)(14.0 * delta));
        }
        else
        {
            camera.Offset = Vector2.Zero;
        }
    }

    private void SetupFog()
    {
        // Silta lāpas gaisma: tumsa ar mīkstu malu, kas nedaudz plīvo
        Shader shader = new()
        {
            Code = @"
shader_type canvas_item;
uniform vec2 player_pos;
uniform vec2 rect_size;
uniform float radius = 130.0;
void fragment() {
    float flicker = sin(TIME * 7.0) * 2.0 + sin(TIME * 13.0) * 1.5;
    float d = distance(UV * rect_size, player_pos);
    float a = smoothstep(radius * 0.45, radius + flicker, d);
    COLOR = vec4(0.07, 0.045, 0.03, a * 0.96);
}"
        };
        fogMaterial = new ShaderMaterial { Shader = shader };
        Vector2 size = new(MazeGenerator.Width * CellSize, MazeGenerator.Height * CellSize);
        ColorRect fog = new()
        {
            Size = size,
            Material = fogMaterial,
            ZIndex = 20,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        fogMaterial.SetShaderParameter("rect_size", size);
        AddChild(fog);
    }

    private void UpdateFog()
    {
        if (fogMaterial == null || player == null) return;
        fogMaterial.SetShaderParameter("player_pos", player.GlobalPosition);
        fogMaterial.SetShaderParameter("radius", runActive ? FogRadius() : 2000.0f);
    }

    private void FadeIn()
    {
        if (fadeRect == null) return;
        fadeRect.Color = new Color(Doorway, 1.0f);
        Tween t = fadeRect.CreateTween();
        t.TweenProperty(fadeRect, "color:a", 0.0f, 0.3);
    }

    private void Sparkle(Vector2 pos, Color color)
    {
        CpuParticles2D particles = new()
        {
            GlobalPosition = pos,
            Emitting = true,
            OneShot = true,
            Amount = 8,
            Lifetime = 0.35,
            Explosiveness = 1.0f,
            Direction = Vector2.Up,
            Spread = 180.0f,
            Gravity = Vector2.Zero,
            InitialVelocityMin = 40.0f,
            InitialVelocityMax = 80.0f,
            ScaleAmountMin = 2.0f,
            ScaleAmountMax = 3.0f,
            Color = color,
            ZIndex = 6
        };
        particles.Finished += particles.QueueFree;
        AddChild(particles);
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
        for (int i = 0; i < heartIcons.Count; i++)
        {
            heartIcons[i].Color = i < lives ? HeartRed : Mortar;
        }

        if (statusLabel == null) return;

        statusLabel.Text =
            $"Līmenis {currentLevel}\n" +
            $"Laiks: {Math.Max(0, Math.Ceiling(timeLeft))} s\n" +
            $"Atslēga: {(hasKey ? "atrasta" : "nav")}\n" +
            $"XP šajā mēģinājumā: {runXp}\n\n" +
            $"Kopējais progress\n" +
            $"Kopējais XP: {totalXp}\n" +
            $"Rekorda līmenis: {bestLevel}\n" +
            $"Mēģinājumi: {runsCount}\n\n" +
            $"WASD — kustība, R — jauns mēģinājums";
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
