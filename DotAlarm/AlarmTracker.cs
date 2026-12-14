using System.Collections.Generic;

namespace DotAlarm;

/// <summary>One of your DoTs on one enemy.</summary>
public readonly record struct DotInfo(ulong EnemyId, string EnemyName, float Remaining, bool Targetable);

/// <summary>Decides when the alarm goes off: once per DoT application, again only after a refresh.</summary>
public sealed class AlarmTracker
{
    private readonly HashSet<ulong> warned = [];

    /// <summary>Every SCH DoT lasts 30s, so the one with the most time left is the one applied last.</summary>
    public static DotInfo? Newest(IReadOnlyList<DotInfo> dots)
    {
        DotInfo? newest = null;
        foreach (var dot in dots)
        {
            if (newest == null || dot.Remaining > newest.Value.Remaining)
                newest = dot;
        }
        return newest;
    }

    /// <returns>True if the sound should play now.</returns>
    public bool Update(IReadOnlyList<DotInfo> dots, float warnSeconds, bool allEnemies)
    {
        // Forget enemies whose DoT was refreshed or is gone, so they can warn again.
        warned.RemoveWhere(id =>
        {
            foreach (var dot in dots)
            {
                if (dot.EnemyId == id)
                    return dot.Remaining > warnSeconds;
            }
            return true;
        });

        var newest = Newest(dots);
        var fire = false;
        foreach (var dot in dots)
        {
            if (!allEnemies && dot.EnemyId != newest?.EnemyId)
                continue;
            // Can't reapply while the boss is untargetable; if it returns in time, warn then.
            if (dot.Targetable && dot.Remaining <= warnSeconds && warned.Add(dot.EnemyId))
                fire = true;
        }
        return fire;
    }
}
