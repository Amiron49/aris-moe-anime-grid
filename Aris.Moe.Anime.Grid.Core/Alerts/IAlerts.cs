namespace Aris.Moe.Anime.Grid.Core.Alerts;

/// <summary>
/// The kinds of alert. Each kind has its own cooldown, so one noisy problem can't hide another.
/// </summary>
public enum AlertKind
{
    AnimeDatabaseUpdateFailed,
    AnimeDatabaseStale,
    PopularityUpdateFailed,
    ReplicationFailed,
    Error,
    DatabaseSizeWarning,
    DatabaseFull
}

/// <summary>
/// Tells the operator about a problem (a Discord webhook in production). Never blocks and never throws. Messages must
/// not contain secrets or anything about a player: no IDs, addresses, names or tokens.
/// </summary>
public interface IAlerts
{
    void Raise(AlertKind kind, string message);
}
