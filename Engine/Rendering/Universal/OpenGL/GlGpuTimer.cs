using OpenTK.Graphics.OpenGL4;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// GPU time of a stretch of the frame, from two GL timestamp queries per frame read a few frames later (the GPU works
/// behind the CPU, so a result is only waited for when it is ready: never a stall). Timestamps, not TIME_ELAPSED, so it
/// can run while someone else (the benchmark) has an elapsed-time query open. Results are milliseconds or null.
/// </summary>
internal sealed class GlGpuTimer : IDisposable
{
    private const int Slots = 4;
    private readonly int[] _begin = new int[Slots];
    private readonly int[] _end = new int[Slots];
    private readonly bool[] _pending = new bool[Slots];
    private int _next;
    private bool _created;
    private bool _open;

    /// <summary>The newest result (ms), or null before the first one arrives.</summary>
    public double? LastMilliseconds { get; private set; }

    public void Begin()
    {
        if (!_created)
        {
            GL.GenQueries(Slots, _begin);
            GL.GenQueries(Slots, _end);
            _created = true;
        }

        Poll();
        if (_pending[_next])
        {
            // Still in flight four frames later: skip this frame rather than wait.
            return;
        }

        GL.QueryCounter(_begin[_next], QueryCounterTarget.Timestamp);
        _open = true;
    }

    public void End()
    {
        if (!_open)
        {
            return;
        }

        GL.QueryCounter(_end[_next], QueryCounterTarget.Timestamp);
        _pending[_next] = true;
        _next = (_next + 1) % Slots;
        _open = false;
    }

    private void Poll()
    {
        for (var i = 0; i < Slots; i++)
        {
            if (!_pending[i])
            {
                continue;
            }

            GL.GetQueryObject(_end[i], GetQueryObjectParam.QueryResultAvailable, out int ready);
            if (ready == 0)
            {
                continue;
            }

            GL.GetQueryObject(_begin[i], GetQueryObjectParam.QueryResult, out long t0);
            GL.GetQueryObject(_end[i], GetQueryObjectParam.QueryResult, out long t1);
            _pending[i] = false;
            if (t1 >= t0)
            {
                LastMilliseconds = (t1 - t0) / 1_000_000.0;
            }
        }
    }

    public void Dispose()
    {
        if (_created)
        {
            GL.DeleteQueries(Slots, _begin);
            GL.DeleteQueries(Slots, _end);
            _created = false;
        }
    }
}
