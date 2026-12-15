namespace Tetris;

public static class Tetromino
{
    public const int Count = 7;

    public const int I = 0;
    public const int J = 1;
    public const int L = 2;
    public const int O = 3;
    public const int S = 4;
    public const int T = 5;
    public const int Z = 6;

    private static readonly int[][,] Base =
    {
        new int[,] { {0,0,0,0}, {1,1,1,1}, {0,0,0,0}, {0,0,0,0} }, // I
        new int[,] { {0,0,0,0}, {1,0,0,0}, {1,1,1,0}, {0,0,0,0} }, // J
        new int[,] { {0,0,0,0}, {0,0,1,0}, {1,1,1,0}, {0,0,0,0} }, // L
        new int[,] { {0,0,0,0}, {0,1,1,0}, {0,1,1,0}, {0,0,0,0} }, // O
        new int[,] { {0,0,0,0}, {0,1,1,0}, {1,1,0,0}, {0,0,0,0} }, // S
        new int[,] { {0,0,0,0}, {0,1,0,0}, {1,1,1,0}, {0,0,0,0} }, // T
        new int[,] { {0,0,0,0}, {1,1,0,0}, {0,1,1,0}, {0,0,0,0} }, // Z
    };

    /// <summary>Rotations[тип][поворот] -> матрица 4x4.</summary>
    private static readonly int[][][,] Rotations = Build();

    private static int[][][,] Build()
    {
        var all = new int[Count][][,];
        for (int t = 0; t < Count; t++)
        {
            all[t] = new int[4][,];
            var m = Base[t];
            for (int r = 0; r < 4; r++)
            {
                all[t][r] = m;
                m = RotateCw(m);
            }
        }
        return all;
    }

    private static int[,] RotateCw(int[,] m)
    {
        var res = new int[4, 4];
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++)
                res[x, 3 - y] = m[y, x];
        return res;
    }

    public static int[,] Get(int type, int rotation) => Rotations[type][rotation];
}