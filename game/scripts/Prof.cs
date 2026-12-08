using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace DatacenterArchitect;

/// <summary>
/// Section timer for the benchmark: <c>using var _ = Prof.Go("name");</c> adds the time of the block under that name.
/// Off (one bool check, no allocation) unless <see cref="On"/> is set, which only <c>--bench</c> does.
/// </summary>
public static class Prof
{
    public static bool On;
    static readonly Dictionary<string, (double total, int calls, double max)> _t = new();

    public readonly struct Scope : IDisposable
    {
        readonly string _name; readonly long _start;
        internal Scope(string name) { _name = name; _start = Stopwatch.GetTimestamp(); }
        public void Dispose()
        {
            if (_name == null) return;
            var ms = (Stopwatch.GetTimestamp() - _start) * 1000.0 / Stopwatch.Frequency;
            var (t, n, m) = _t.TryGetValue(_name, out var v) ? v : (0, 0, 0);
            _t[_name] = (t + ms, n + 1, Math.Max(m, ms));
        }
    }

    public static Scope Go(string name) => On ? new Scope(name) : default;
    public static void Reset() => _t.Clear();

    /// <summary>The sections that took most time, as JSON: total ms per frame, calls per frame and the slowest call.</summary>
    public static string Report(int frames, int top = 25) =>
        "{" + string.Join(", ", _t.OrderByDescending(kv => kv.Value.total).Take(top).Select(kv =>
            $"\"{kv.Key}\": [{F(kv.Value.total / Math.Max(1, frames))}, {F(kv.Value.calls / (double)Math.Max(1, frames))}, {F(kv.Value.max)}]")) + "}";
    static string F(double v) => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
}
