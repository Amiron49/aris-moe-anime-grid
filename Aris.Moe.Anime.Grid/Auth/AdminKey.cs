using System.Security.Cryptography;
using System.Text;

namespace Aris.Moe.Anime.Grid.Auth;

public class AdminOptions
{
    public const string SectionName = "Admin";

    /// <summary>
    /// Requests with a matching X-Admin-Key header get the admin role. Admin access is disabled while this is empty.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;
}

public static class AdminKey
{
    public const string HeaderName = "X-Admin-Key";
    public const string Role = "create";
    public const string Policy = "Admin";

    public static bool Matches(string? configured, string? provided)
    {
        if (string.IsNullOrEmpty(configured) || string.IsNullOrEmpty(provided))
            return false;

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(configured), Encoding.UTF8.GetBytes(provided));
    }
}
