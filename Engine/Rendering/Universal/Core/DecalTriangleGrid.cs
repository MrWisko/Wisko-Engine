using System.Runtime.CompilerServices;
using Wisko.Engine.Math;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// A uniform grid over a mesh's triangles: which triangles may touch a box, so a decal on a large
/// mesh (a city tile of tens of thousands of triangles) clips only the triangles near it instead of every one. Built
/// once per mesh (cached by its index list) and used only for meshes above <see cref="MinTriangles"/>; the candidates
/// come back in ascending order, so the decal's triangles are exactly those of a full pass, in the same order.
/// </summary>
internal sealed class DecalTriangleGrid
{
    public const int MinTriangles = 4096;
    private const int MaxCellsPerAxis = 128;
    private const int MaxCellsPerTriangle = 4096;

    private static readonly ConditionalWeakTable<object, DecalTriangleGrid> Cache = new();

    private readonly Vector3 _min;
    private readonly float _cell;
    private readonly int _nx, _ny, _nz;
    private readonly int[] _start;
    private readonly int[]? _items;
    private readonly int[] _large;
    private int[] _stamp;
    private int _query;

    private DecalTriangleGrid(IReadOnlyList<Vector3> positions, IReadOnlyList<uint> indices)
    {
        var triangles = indices.Count / 3;
        _stamp = new int[triangles];
        var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        foreach (var p in positions)
        {
            min = Min(min, p);
            max = Max(max, p);
        }

        var extent = max - min;
        var longest = MathF.Max(extent.X, MathF.Max(extent.Y, extent.Z));
        var perAxis = global::System.Math.Clamp((int)MathF.Ceiling(MathF.Cbrt(triangles / 4f)), 1, MaxCellsPerAxis);
        _cell = MathF.Max(longest / perAxis, 1e-3f);
        _min = min;
        _nx = global::System.Math.Max(1, (int)MathF.Ceiling(extent.X / _cell) + 1);
        _ny = global::System.Math.Max(1, (int)MathF.Ceiling(extent.Y / _cell) + 1);
        _nz = global::System.Math.Max(1, (int)MathF.Ceiling(extent.Z / _cell) + 1);

        // Two passes (count, then fill) into one flat array; triangles spanning very many cells go in a list of their own.
        var counts = new int[_nx * _ny * _nz + 1];
        var large = new List<int>();
        for (var pass = 0; pass < 2; pass++)
        {
            var fill = pass == 1 ? (int[])counts.Clone() : null;
            for (var t = 0; t < triangles; t++)
            {
                if (!Range(positions, indices, t, out var lo, out var hi))
                {
                    continue;
                }

                var span = (long)(hi.X - lo.X + 1) * (hi.Y - lo.Y + 1) * (hi.Z - lo.Z + 1);
                if (span > MaxCellsPerTriangle)
                {
                    if (pass == 0)
                    {
                        large.Add(t);
                    }

                    continue;
                }

                for (var z = lo.Z; z <= hi.Z; z++)
                {
                    for (var y = lo.Y; y <= hi.Y; y++)
                    {
                        for (var x = lo.X; x <= hi.X; x++)
                        {
                            var cell = (z * _ny + y) * _nx + x;
                            if (pass == 0)
                            {
                                counts[cell + 1]++;
                            }
                            else
                            {
                                _items![fill![cell]++] = t;
                            }
                        }
                    }
                }
            }

            if (pass == 0)
            {
                for (var i = 1; i < counts.Length; i++)
                {
                    counts[i] += counts[i - 1];
                }

                _items = new int[counts[^1]];
            }
        }

        _start = counts;
        _large = [.. large];
    }

    /// <summary>The grid for this mesh (null: small enough for a full pass).</summary>
    public static DecalTriangleGrid? For(IReadOnlyList<Vector3> positions, IReadOnlyList<uint> indices)
    {
        if (indices.Count / 3 < MinTriangles)
        {
            return null;
        }

        lock (Cache)
        {
            return Cache.GetValue(indices, _ => new DecalTriangleGrid(positions, indices));
        }
    }

    /// <summary>The triangles (index / 3) whose bounds may meet the mesh-space box, ascending, each once.</summary>
    public List<int> Candidates(Vector3 boxMin, Vector3 boxMax)
    {
        var result = new List<int>();
        lock (this)
        {
            _query++;
            if (_query == int.MaxValue)
            {
                _stamp = new int[_stamp.Length];
                _query = 1;
            }

            var lo = CellOf(boxMin);
            var hi = CellOf(boxMax);
            for (var z = lo.Z; z <= hi.Z; z++)
            {
                for (var y = lo.Y; y <= hi.Y; y++)
                {
                    for (var x = lo.X; x <= hi.X; x++)
                    {
                        var cell = (z * _ny + y) * _nx + x;
                        for (var i = _start[cell]; i < _start[cell + 1]; i++)
                        {
                            var t = _items![i];
                            if (_stamp[t] != _query)
                            {
                                _stamp[t] = _query;
                                result.Add(t);
                            }
                        }
                    }
                }
            }

            foreach (var t in _large)
            {
                if (_stamp[t] != _query)
                {
                    _stamp[t] = _query;
                    result.Add(t);
                }
            }
        }

        result.Sort();
        return result;
    }

    private (int X, int Y, int Z) CellOf(Vector3 p) => (
        global::System.Math.Clamp((int)MathF.Floor((p.X - _min.X) / _cell), 0, _nx - 1),
        global::System.Math.Clamp((int)MathF.Floor((p.Y - _min.Y) / _cell), 0, _ny - 1),
        global::System.Math.Clamp((int)MathF.Floor((p.Z - _min.Z) / _cell), 0, _nz - 1));

    private bool Range(IReadOnlyList<Vector3> positions, IReadOnlyList<uint> indices, int t, out (int X, int Y, int Z) lo, out (int X, int Y, int Z) hi)
    {
        lo = hi = default;
        var i0 = (int)indices[t * 3];
        var i1 = (int)indices[t * 3 + 1];
        var i2 = (int)indices[t * 3 + 2];
        if (i0 >= positions.Count || i1 >= positions.Count || i2 >= positions.Count)
        {
            return false;
        }

        var a = positions[i0];
        var b = positions[i1];
        var c = positions[i2];
        lo = CellOf(Min(a, Min(b, c)));
        hi = CellOf(Max(a, Max(b, c)));
        return true;
    }

    private static Vector3 Min(Vector3 a, Vector3 b) => new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Min(a.Z, b.Z));

    private static Vector3 Max(Vector3 a, Vector3 b) => new(MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y), MathF.Max(a.Z, b.Z));
}
