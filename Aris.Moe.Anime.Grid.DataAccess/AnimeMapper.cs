using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.DataAccess.Models;

namespace Aris.Moe.Anime.Grid.DataAccess;

public static class AnimeMapper
{
    public static AnimeInfo MapToCore(this DbAnimeInfo db, Dictionary<int, AnimeInfo> cache)
    {
        if (cache.TryGetValue(db.Id, out var cached))
            return cached;

        var core = new AnimeInfo
        {
            Id = db.Id,
            TitleRomanji = db.TitleRomanji,
            TitleEnglish = db.TitleEnglish,
            TitleUserPreferred = db.TitleUserPreferred,
            TitleSynonyms = db.TitleSynonyms,
            Year = db.Year,
            Format = db.Format,
            Source = db.Source,
            ImageUrl = db.ImageUrl,
            Genres = db.Genres.Select(g => g.Name).ToArray(),
            Tags = db.Tags.Select(t => t.Name).ToArray(),
            Score = db.Score,
            Popularity = db.Popularity,
            MainStudio = db.MainStudio.Name,
            Relations = []
        };

        cache[db.Id] = core;

        core.Relations = db.Relations.Select(r => new Relation
        {
            RelationType = r.RelationType,
            Related = r.RelatedAnime.MapToCore(cache)
        }).ToArray();

        return core;
    }
}
