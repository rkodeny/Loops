using System;
using System.Collections.Generic;
using System.Globalization;

namespace LoopsComplete
{
    public sealed class Mission
    {
        public readonly string Name, Brief;
        public readonly string[] Rows;
        public readonly int Seconds, Required, Width, Height, StartPlayer, StartRobot, Switch, Exit;
        public int Size { get { return Width * Height; } }

        public Mission(string name, string brief, int seconds, params string[] rows)
        {
            Name = name; Brief = brief; Seconds = seconds; Rows = rows;
            Width = rows[0].Length; Height = rows.Length;
            int p = -1, r = -1, s = -1, e = -1, req = 0;
            for (int y = 0; y < Height; y++)
            {
                if (rows[y].Length != Width) throw new ArgumentException("Uneven map: " + name);
                for (int x = 0; x < Width; x++)
                {
                    int i = y * Width + x;
                    switch (rows[y][x])
                    {
                        case 'P': p = i; break;
                        case 'R': r = i; break;
                        case 'S': s = i; break;
                        case 'E': e = i; break;
                        case 'A': req |= 1; break;
                        case 'B': req |= 2; break;
                    }
                }
            }
            if (p < 0 || r < 0 || s < 0 || e < 0) throw new ArgumentException("Missing marker: " + name);
            StartPlayer = p; StartRobot = r; Switch = s; Exit = e; Required = req;
        }

        public char Tile(int i) { return Rows[i / Width][i % Width]; }
        public bool CanEnter(int i, int mask, bool robot)
        {
            if (i < 0 || i >= Size) return false;
            char c = Tile(i);
            if (c == '#' || (c == 'r' && !robot) || (c == 'p' && robot)) return false;
            if (c == '1' && (mask & 1) == 0) return false;
            if (c == '2' && (mask & 2) == 0) return false;
            return true;
        }

        public int Move(int i, int a, int mask, bool robot)
        {
            int x = i % Width, y = i / Width;
            if (a == 0) y--; else if (a == 1) y++;
            else if (a == 2) x--; else if (a == 3) x++;
            if (x < 0 || x >= Width || y < 0 || y >= Height) return i;
            int n = y * Width + x;
            return CanEnter(n, mask, robot) ? n : i;
        }
        public int CircuitMask(int position, int mask)
        {
            char t = Tile(position);
            return mask | (t == 'A' ? 1 : t == 'B' ? 2 : 0);
        }
        public int Distance(int a, int b)
        {
            return Math.Abs(a % Width - b % Width) + Math.Abs(a / Width - b / Width);
        }
        public static Mission[] Campaign { get { return new Mission[] {
            new Mission("01 / THE AIRLOCK", "A temporal breach is repeating the station. ECHO must power the airlock. You must reach the cyan escape pad.", 35,
                "#############",
                "#P.........E#",
                "#...........#",
                "#..###.###..#",
                "#..#.....#..#",
                "#..#.....#..#",
                "#R.........S#",
                "#...........#",
                "#############"),
            new Mission("02 / THE DIVIDE", "The security bulkhead is locked. Stand on the amber circuit A to open it for ECHO. Then reach the exit once ECHO powers it.", 45,
                "#############",
                "#P...A.....E#",
                "#..........S#",
                "######1######",
                "#...........#",
                "#.###...###.#",
                "#R..........#",
                "#...........#",
                "#############"),
            new Mission("03 / THE REACTOR", "Restore both circuits in the upper service ring. ECHO must cross both bulkheads to reach the cooling terminal. Escape together.", 55,
                "#############",
                "#P...A.B...E#",
                "#.###...###.#",
                "#...#...#...#",
                "###1#####2###",
                "#...#...#...#",
                "#R...#.....S#",
                "#....#......#",
                "#############"),
            new Mission("04 / LAST TRANSMISSION", "Restore both circuits, avoid temporal fractures, and guide ECHO through the service routes. The final escape pod is waiting.", 60,
                "#############",
                "#P..A..#...E#",
                "#..#...#....#",
                "#..#...1.B..#",
                "#.###.###2###",
                "#R...p#..r.S#",
                "#..H...#....#",
                "#......#....#",
                "#############")
        }; } }
    }

    public struct StepResult
    {
        public int Position;
        public float Reward;
        public bool Success, Hazard;
        public StepResult(int p, float r, bool s, bool h) { Position = p; Reward = r; Success = s; Hazard = h; }
    }

    // Each state consists of (grid position, circuit bit mask). No path planner.
    // The policy is learned via experience; no route is encoded in the action selection.
    public sealed class QAgent
    {
        public readonly Mission Map;
        public readonly float[] Values;
        private readonly Random rng;
        public int Decisions;
        public float Epsilon { get { return Math.Max(.08f, .85f * (float)Math.Exp(-Decisions / 850.0)); } }
        public QAgent(Mission map, int seed)
        {
            Map = map; Values = new float[map.Size * 4 * 4]; rng = new Random(seed);
        }
        private int Key(int p, int mask, int a) { return (p * 4 + (mask & 3)) * 4 + a; }
        public int Choose(int p, int mask, bool randomOnly = false, bool greedy = false)
        {
            if (randomOnly || (!greedy && rng.NextDouble() < Epsilon)) return rng.Next(4);
            int start = rng.Next(4), best = start;
            for (int k = 1; k < 4; k++)
            {
                int a = (start + k) % 4;
                if (Values[Key(p, mask, a)] > Values[Key(p, mask, best)]) best = a;
            }
            return best;
        }
        public StepResult Transition(int p, int mask, int action)
        {
            int next = Map.Move(p, action, mask, true);
            bool hazard = Map.Tile(next) == 'H';
            if (hazard) return new StepResult(Map.StartRobot, -1f, false, true);
            bool success = next == Map.Switch;
            // Potential-based shaping accelerates exploration without supplying a path.
            const float gamma = .96f;
            float potential = -.045f * Map.Distance(p, Map.Switch);
            float nextPotential = success ? 0f : -.045f * Map.Distance(next, Map.Switch);
            float reward = (success ? 10f : next == p ? -.23f : -.05f)
                + gamma * nextPotential - potential;
            return new StepResult(next, reward, success, false);
        }
        public StepResult Act(int p, int mask, bool randomOnly = false, bool greedy = false, bool train = true)
        {
            int a = Choose(p, mask, randomOnly, greedy);
            StepResult result = Transition(p, mask, a);
            if (train && !randomOnly)
            {
                float future = 0f;
                if (!result.Success)
                {
                    future = Values[Key(result.Position, mask, 0)];
                    for (int i = 1; i < 4; i++) future = Math.Max(future, Values[Key(result.Position, mask, i)]);
                }
                int ki = Key(p, mask, a);
                Values[ki] += .24f * (result.Reward + .96f * future - Values[ki]);
                Decisions++;
            }
            return result;
        }

        public EpisodeResult Rollout(int mask, int maxSteps, bool train, bool randomOnly = false, bool greedy = false)
        {
            int p = Map.StartRobot; float total = 0;
            for (int i = 1; i <= maxSteps; i++)
            {
                StepResult r = Act(p, mask, randomOnly, greedy, train);
                p = r.Position; total += r.Reward;
                if (r.Success) return new EpisodeResult(true, i, total);
            }
            return new EpisodeResult(false, maxSteps, total);
        }
    }
    public struct EpisodeResult
    {
        public bool Success; public int Steps; public float Reward;
        public EpisodeResult(bool s, int t, float r) { Success = s; Steps = t; Reward = r; }
    }
    public sealed class EpisodeLog
    {
        public readonly List<EpisodeResult> Results = new List<EpisodeResult>();
        public int Wins { get { int n = 0; foreach (var r in Results) if (r.Success) n++; return n; } }
        public int RecentWins(int last)
        {
            int n = 0; for (int i = Math.Max(0, Results.Count - last); i < Results.Count; i++) if (Results[i].Success) n++;
            return n;
        }
        public string Csv(string mission, string mode)
        {
            var b = new System.Text.StringBuilder("mission,mode,episode,success,steps,reward\n");
            for (int i = 0; i < Results.Count; i++)
            {
                var r = Results[i];
                b.Append(mission.Replace(",", " ")).Append(',').Append(mode).Append(',').Append(i + 1).Append(',')
                    .Append(r.Success ? 1 : 0).Append(',').Append(r.Steps).Append(',')
                    .Append(r.Reward.ToString("F4", CultureInfo.InvariantCulture)).Append('\n');
            }
            return b.ToString();
        }
    }
}
