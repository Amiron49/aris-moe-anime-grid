using System.Text.Json.Nodes;

namespace Aris.Moe.Anime.Grid.Core.Grid;

public interface IAnimeRestrictionSerializer
{
    public IAnimeRestrictionDefinition For { get; }
    public IAnimeRestriction Create(JsonObject json);
    public JsonNode Serialize(IAnimeRestriction restriction);
}