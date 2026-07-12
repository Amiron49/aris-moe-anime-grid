using System.Text.Json.Nodes;

namespace Aris.Moe.Anime.Grid.Core.Grid;

public class AnimeRestrictionSerializer(IEnumerable<IAnimeRestrictionSerializer> serializers)
{
    public JsonNode Serialize(IAnimeRestriction restriction)
    {
        var name = restriction.RestrictionDefinition.Name;
        var serializer = serializers.FirstOrDefault(s => s.For.Name == name) ??
                         throw new Exception($"No serializer found for restriction type '{name}'");
        
        return serializer.Serialize(restriction);
    }

    public IAnimeRestriction Deserialize(JsonObject json)
    {
        var type = json["type"]!.GetValue<string>();
        var serializer = serializers.FirstOrDefault(s => s.For.Name == type) ??
                         throw new Exception($"No serializer found for restriction type '{type}'");
        
        return serializer.Create(json);
    }
}
