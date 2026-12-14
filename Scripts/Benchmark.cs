using Godot;
using System.Collections.Generic;

public partial class Benchmark : Node
{
    [Export] public bool UseDictionaryLookup { get; set; } = false;
    [Export] public int ObjectCount { get; set; } = 800;

    private readonly List<Vector2I> activeCells = new();
    private readonly Dictionary<Vector2I, int> cellLookup = new();
    private double logTimer = 0.0;
    private int lastCount = -1;

    public override void _Ready()
    {
        RunComplexityTest(200);
        RunComplexityTest(2000);

        RebuildCollections();
    }

    private void RebuildCollections()
    {
        activeCells.Clear();
        cellLookup.Clear();
        for (int i = 0; i < ObjectCount; i++)
        {
            Vector2I pos = new(i % 40, i / 40);
            activeCells.Add(pos);
            cellLookup[pos] = i;
        }
        lastCount = ObjectCount;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // Pārslēdz tikai vienu reizi uz taustiņa nospiešanu, nevis katrā kadrā, kamēr Space ir nospiests
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Space)
        {
            UseDictionaryLookup = !UseDictionaryLookup;
            GD.Print($"[Benchmark] Režīms pārslēgts: UseDictionaryLookup = {UseDictionaryLookup}");
        }
    }

    public override void _Process(double delta)
    {
        if (lastCount != ObjectCount)
        {
            RebuildCollections();
        }

        ulong t0 = Time.GetTicksUsec();
        int found = 0;

        if (!UseDictionaryLookup)
        {
            for (int i = 0; i < activeCells.Count; i++)
            {
                Vector2I target = activeCells[i];
                for (int j = 0; j < activeCells.Count; j++)
                {
                    if (activeCells[j] == target)
                    {
                        found++;
                        break;
                    }
                }
            }
        }
        else
        {
            for (int i = 0; i < activeCells.Count; i++)
            {
                Vector2I target = activeCells[i];
                if (cellLookup.ContainsKey(target))
                {
                    found++;
                }
            }
        }

        ulong frameWorkUsec = Time.GetTicksUsec() - t0;

        logTimer += delta;
        if (logTimer >= 1.0)
        {
            logTimer = 0.0;
            string mode = UseDictionaryLookup ? "Dictionary O(n)" : "List ligzdotais O(n²)";
            GD.Print($"[Benchmark N={ObjectCount}] {mode} -> {frameWorkUsec} μs kadrā | FPS: {Engine.GetFramesPerSecond()} (atrasti={found})");
        }
    }

    private void RunComplexityTest(int n)
    {
        List<int> data = new(n);
        for (int i = 0; i < n; i++) data.Add(i % 50);

        ulong t0 = Time.GetTicksUsec();
        long linRes = LinearPass(data);
        ulong linearUsec = Time.GetTicksUsec() - t0;

        ulong t1 = Time.GetTicksUsec();
        long quadRes = QuadraticPass(data);
        ulong quadUsec = Time.GetTicksUsec() - t1;

        GD.Print($"[Benchmark n={n}] LinearPass O(n): {linearUsec} μs (sum={linRes}) | QuadraticPass O(n²): {quadUsec} μs (matches={quadRes})");
    }

    private long LinearPass(List<int> data)
    {
        long sum = 0;
        for (int i = 0; i < data.Count; i++)
        {
            sum += data[i];
        }
        return sum;
    }

    private long QuadraticPass(List<int> data)
    {
        long matches = 0;
        for (int i = 0; i < data.Count; i++)
        {
            for (int j = 0; j < data.Count; j++)
            {
                if (data[i] == data[j]) matches++;
            }
        }
        return matches;
    }
}
