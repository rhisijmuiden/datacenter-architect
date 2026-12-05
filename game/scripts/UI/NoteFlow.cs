using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.UI;

/// <summary>
/// Keeps the toast corner calm when a lot happens at once (playtest, 2026-12-05). Pure and time-driven so it can be
/// tested: the HUD asks <see cref="Decide"/> for every new kind of message and <see cref="Chime"/> before it plays a sound.
/// <list type="bullet">
/// <item>At most <see cref="Burst"/> new toasts per <see cref="Window"/> seconds; more news goes into one summary toast
/// ("6 more messages", counts per kind, click opens Overview › Messages).</item>
/// <item>Trouble (red) gets its own toast a little longer (<see cref="BadBurst"/>) and pushes good news or notices off
/// screen first, so a problem is never hidden behind "building done".</item>
/// <item>One chime per <see cref="ChimeGap"/> seconds, and none for the summary.</item>
/// <item>Notices fade after <see cref="InfoSeconds"/>, trouble stays <see cref="BadSeconds"/>.</item>
/// </list>
/// </summary>
public sealed class NoteFlow
{
    public const int MaxShown = 3, Burst = 3, BadBurst = 5;
    public const double Window = 8, ChimeGap = 2.5, InfoSeconds = 6, BadSeconds = 10;

    public enum Act { Show, Summary }

    readonly List<(double at, NoteTone tone)> _recent = new();
    double _lastChime = double.NegativeInfinity;

    /// <summary>Messages folded into the summary since it last cleared, per kind.</summary>
    public int Bad { get; private set; }
    public int Info { get; private set; }
    public int Good { get; private set; }
    public int Folded => Bad + Info + Good;

    /// <summary>The worst kind in the summary: its border colour.</summary>
    public NoteTone Worst => Bad > 0 ? NoteTone.Bad : Info > 0 ? NoteTone.Info : NoteTone.Good;

    /// <summary>Whether a new kind of message gets its own toast or goes into the summary.</summary>
    public Act Decide(double now, NoteTone tone)
    {
        _recent.RemoveAll(r => now - r.at > Window);
        var shown = _recent.Count;
        var bad = _recent.Count(r => r.tone == NoteTone.Bad);
        var own = tone == NoteTone.Bad ? bad < BadBurst && shown < BadBurst : shown < Burst;
        if (own) { _recent.Add((now, tone)); return Act.Show; }
        switch (tone)
        {
            case NoteTone.Bad: Bad++; break;
            case NoteTone.Good: Good++; break;
            default: Info++; break;
        }
        return Act.Summary;
    }

    /// <summary>The summary toast left the screen (faded or clicked): start counting again.</summary>
    public void ClearSummary() { Bad = Info = Good = 0; }

    /// <summary>True when a chime may play now (and counts it).</summary>
    public bool Chime(double now)
    {
        if (now - _lastChime < ChimeGap) return false;
        _lastChime = now;
        return true;
    }

    /// <summary>How long a toast of this kind stays before it fades.</summary>
    public static double Seconds(NoteTone tone) => tone == NoteTone.Bad ? BadSeconds : InfoSeconds;

    /// <summary>
    /// Which shown toast to take off when there are too many: the oldest notice or good news when the new one is
    /// trouble, else simply the oldest. <paramref name="tones"/> runs oldest first; -1 = none (keep them).
    /// </summary>
    public static int Evict(IReadOnlyList<NoteTone> tones, NoteTone incoming)
    {
        if (tones.Count < MaxShown) return -1;
        if (incoming == NoteTone.Bad)
            for (var i = 0; i < tones.Count; i++)
                if (tones[i] != NoteTone.Bad) return i;
        return 0;
    }
}
