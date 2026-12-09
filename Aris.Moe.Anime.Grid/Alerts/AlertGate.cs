using Aris.Moe.Anime.Grid.Core.Alerts;

namespace Aris.Moe.Anime.Grid.Alerts;

/// <summary>
/// Lets one alert of each kind through per cooldown and counts the ones it holds back.
/// </summary>
public class AlertGate
{
    private readonly Lock _lock = new();
    private readonly Dictionary<AlertKind, (DateTimeOffset SentAt, int HeldBack)> _last = new();

    /// <summary>
    /// Whether an alert of this kind may go out now. When it may, <paramref name="heldBack"/> says how many were held
    /// back since the last one.
    /// </summary>
    public bool TryPass(AlertKind kind, DateTimeOffset now, TimeSpan cooldown, out int heldBack)
    {
        lock (_lock)
        {
            if (_last.TryGetValue(kind, out var last) && now - last.SentAt < cooldown)
            {
                _last[kind] = last with { HeldBack = last.HeldBack + 1 };
                heldBack = 0;
                return false;
            }

            heldBack = last.HeldBack;
            _last[kind] = (now, 0);
            return true;
        }
    }
}
