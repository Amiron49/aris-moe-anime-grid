using System.Text.Json.Nodes;

namespace Aris.Moe.Anime.Grid.Core.Grid;

public interface IAnimeRestrictionSerializer
{
    public IAnimeRestrictionDefinition For { get; }
    public IAnimeRestriction Create(JsonObject json);
    public JsonNode Serialize(IAnimeRestriction restriction);
}

public abstract class SpecificAnimeRestrictionSerializer<TAnimeRestriction, TValue> : IAnimeRestrictionSerializer
    where TAnimeRestriction : IAnimeRestriction
{
    public abstract IAnimeRestrictionDefinition For { get; }

    public IAnimeRestriction Create(JsonObject json)
    {
        var value = DeserializeValue(json["value"]!);
        return Create(value);
    }

    protected abstract TAnimeRestriction Create(TValue value);

    public JsonNode Serialize(IAnimeRestriction restriction)
    {
        var configValue = SerializeValue((TAnimeRestriction)restriction);
        
        return new JsonObject
        {
            { "type", For.Name },
            { "value", configValue }
        };
    }

    protected abstract JsonNode SerializeValue(TAnimeRestriction restriction);

    protected virtual TValue DeserializeValue(JsonNode valueJson)
    {
        return valueJson.GetValue<TValue>();
    }
}

public class SpecificAnimeRestrictionSerializer<TAnimeRestriction, TValue, TDefinition> : SpecificAnimeRestrictionSerializer<TAnimeRestriction, TValue>
    where TAnimeRestriction : IAnimeRestriction<TValue, TDefinition, TAnimeRestriction> 
    where TDefinition : IAnimeRestrictionDefinition 
{
    public override IAnimeRestrictionDefinition For => TDefinition.Instance;

    protected override TAnimeRestriction Create(TValue value)
    {
        return TAnimeRestriction.Create(value);
    }

    protected override JsonNode SerializeValue(TAnimeRestriction restriction)
    {
        return JsonValue.Create(restriction.Config)!;
    }
}