namespace AcademyLife.Core;

public enum Tile { Floor, Block, Shield }

public sealed class ArenaMap
{
    public const int Width = 24, Height = 18;
    public Tile[] Tiles { get; } = new Tile[Width * Height];
    readonly int[][] neighbors = new int[Width * Height][];
    readonly Dictionary<int, int[]> distances = [];

    public ArenaMap(ulong seed)
    {
        var rng = new RandomStream { State = seed };
        // Every even row and column stays traversable. All remaining odd cells touch this network.
        for (int y = 1; y < Height - 1; y += 2)
            for (int x = 3; x < Width - 3; x += 2)
                if (rng.Chance(0.55)) Tiles[y * Width + x] = Tile.Block;
        for (int i = 0; i < Tiles.Length; i++)
            if (Tiles[i] == Tile.Floor && rng.Chance(.12)) Tiles[i] = Tile.Shield;
        for (int cell = 0; cell < Tiles.Length; cell++)
        {
            int x = cell % Width, y = cell / Width;
            List<int> next = [];
            if (x > 0) next.Add(cell - 1);
            if (x + 1 < Width) next.Add(cell + 1);
            if (y > 0) next.Add(cell - Width);
            if (y + 1 < Height) next.Add(cell + Width);
            neighbors[cell] = next.Where(n => Tiles[n] != Tile.Block).ToArray();
        }
    }

    public IReadOnlyList<int> Neighbors(int cell) => neighbors[cell];
    public static int Range(int a, int b) => Math.Abs(a % Width - b % Width) + Math.Abs(a / Width - b / Width);
    public int Distance(int from, int to)
    {
        if (Tiles[from] == Tile.Block || Tiles[to] == Tile.Block) return int.MaxValue;
        if (!distances.TryGetValue(to, out var steps))
        {
            steps = new int[Tiles.Length];
            Array.Fill(steps, int.MaxValue);
            steps[to] = 0;
            Queue<int> queue = new();
            queue.Enqueue(to);
            while (queue.TryDequeue(out int cell))
                foreach (int n in neighbors[cell])
                    if (steps[n] == int.MaxValue) { steps[n] = steps[cell] + 1; queue.Enqueue(n); }
            distances[to] = steps;
        }
        return steps[from];
    }

    // Occupancy only breaks ties between shortest routes. Even a full corridor
    // is passable: a player on a cell is not a map obstacle.
    internal int NextStep(int from, int goal, Func<int, int> penalty)
    {
        int distance = Distance(from, goal);
        if (distance is 0 or int.MaxValue) return from;
        int next = from, best = int.MaxValue;
        foreach (int cell in neighbors[from])
        {
            if (Distance(cell, goal) >= distance) continue;
            int score = penalty(cell);
            if (score >= best) continue;
            next = cell;
            best = score;
        }
        return next;
    }
}
