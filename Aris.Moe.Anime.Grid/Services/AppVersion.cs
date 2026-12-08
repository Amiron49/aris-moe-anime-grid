using System.Reflection;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// The running release: the calendar version the deploy workflow builds in (2026.12.08.1), or "dev" for local builds.
/// </summary>
public static class AppVersion
{
    public static string Current { get; } = Read();

    private static string Read()
    {
        var version = typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        // Local builds get "1.0.0+<commit>"; only releases carry a real version.
        if (string.IsNullOrEmpty(version) || version.StartsWith("1.0.0"))
            return "dev";
        var plus = version.IndexOf('+');
        return plus < 0 ? version : version[..plus];
    }
}
