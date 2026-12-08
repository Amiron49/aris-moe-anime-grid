namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Share links name a grid by its id, written as 22 URL-safe characters. Grid ids are random (122 bits), so a link
/// can't be guessed from another one.
/// </summary>
public static class ShareIds
{
    public static string Encode(Guid id) =>
        Convert.ToBase64String(id.ToByteArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static Guid? Decode(string? shareId)
    {
        if (shareId is not { Length: 22 })
            return null;
        try
        {
            var bytes = Convert.FromBase64String(shareId.Replace('-', '+').Replace('_', '/') + "==");
            return bytes.Length == 16 ? new Guid(bytes) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
