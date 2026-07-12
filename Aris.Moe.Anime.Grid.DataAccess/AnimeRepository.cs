using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Microsoft.EntityFrameworkCore;

namespace Aris.Moe.Anime.Grid.DataAccess;

public class AnimeRepository(GridDbContext context) : IAnimeRepository
{
    public async Task<AnimeInfo[]> GetAll()
    {
        var dbAnimes = await context.Animes
            .Include(a => a.Genres)
            .Include(a => a.Tags)
            .Include(a => a.MainStudio)
            .Include(a => a.Relations)
                .ThenInclude(r => r.RelatedAnime)
            .ToListAsync();

        var cache = new Dictionary<int, AnimeInfo>();
        return dbAnimes.Select(a => a.MapToCore(cache)).ToArray();
    }

    public async Task InsertOrUpdate(AnimeInfo[] anime)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();

        try
        {
            await InsertOrUpdateCore(anime);
            await transaction.CommitAsync();
        }
        catch (Exception)
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private async Task InsertOrUpdateCore(AnimeInfo[] anime)
    {
        var (existingGenres, existingTags) = await CreateOrUpdateGenresAndTags(anime);
        var studios = await InsertOrUpdateAnimeStudio(anime);

        // 3. Upsert Animes
        var animeIds = anime.Select(a => a.Id).ToList();
        var existingAnimes = await context.Animes
            .Include(a => a.Genres)
            .Include(a => a.Tags)
            .Include(a => a.Relations)
            .Where(a => animeIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id);

        foreach (var coreAnime in anime)
        {
            if (!existingAnimes.TryGetValue(coreAnime.Id, out var dbAnime))
            {
                dbAnime = new DbAnimeInfo { Id = coreAnime.Id };
                context.Animes.Add(dbAnime);
                existingAnimes[dbAnime.Id] = dbAnime;
            }

            dbAnime.TitleRomanji = coreAnime.TitleRomanji;
            dbAnime.TitleEnglish = coreAnime.TitleEnglish;
            dbAnime.TitleUserPreferred = coreAnime.TitleUserPreferred;
            dbAnime.TitleSynonyms = coreAnime.TitleSynonyms;
            dbAnime.Year = coreAnime.Year;
            dbAnime.Format = coreAnime.Format;
            dbAnime.Source = coreAnime.Source;
            dbAnime.ImageUrl = coreAnime.ImageUrl;
            dbAnime.Score = coreAnime.Score;
            dbAnime.Popularity = coreAnime.Popularity;
            dbAnime.MainStudio = studios.First(s => s.Name == coreAnime.MainStudio);

            // Update Genres
            dbAnime.Genres.Clear();
            foreach (var genreName in coreAnime.Genres)
            {
                dbAnime.Genres.Add(existingGenres.First(g => g.Name == genreName));
            }

            // Update Tags
            dbAnime.Tags.Clear();
            foreach (var tagName in coreAnime.Tags)
            {
                dbAnime.Tags.Add(existingTags.First(t => t.Name == tagName));
            }
        }

        // 4. Save to ensure all animes exist before setting relations
        await context.SaveChangesAsync();

        // 5. Update Relations
        foreach (var coreAnime in anime)
        {
            var dbAnime = existingAnimes[coreAnime.Id];

            dbAnime.Relations.Clear();
            foreach (var coreRelation in coreAnime.Relations)
            {
                dbAnime.Relations.Add(new DbRelation
                {
                    ParentAnimeId = dbAnime.Id,
                    RelatedAnimeId = coreRelation.Related.Id,
                    RelationType = coreRelation.RelationType
                });
            }
        }

        await context.SaveChangesAsync();
    }

    private async Task<(List<DbGenre> existingGenres, List<DbTag> existingTags)> CreateOrUpdateGenresAndTags(AnimeInfo[] anime)
    {
        var potentialNewGenreNames = anime.SelectMany(a => a.Genres).Distinct().ToList();
        var potentialNewTagNames = anime.SelectMany(a => a.Tags).Distinct().ToList();

        var existingGenres = await context.Genres.Where(g => potentialNewGenreNames.Contains(g.Name)).ToListAsync();
        var existingTags = await context.Tags.Where(t => potentialNewTagNames.Contains(t.Name)).ToListAsync();

        var newGenreNames = potentialNewGenreNames.Except(existingGenres.Select(x => x.Name));
        foreach (var genreName in newGenreNames)
        {
            var newGenre = new DbGenre { Name = genreName };
            context.Genres.Add(newGenre);
            existingGenres.Add(newGenre);
        }

        var newTagNames = potentialNewTagNames.Except(existingTags.Select(x => x.Name));
        foreach (var tagName in newTagNames)
        {
            var newTag = new DbTag { Name = tagName };
            context.Tags.Add(newTag);
            existingTags.Add(newTag);
        }

        return (existingGenres, existingTags);
    }

    private async Task<List<DbStudio>> InsertOrUpdateAnimeStudio(AnimeInfo[] anime)
    {
        var potentialNewStudioNames = anime.Select(a => a.MainStudio).Distinct().ToList();
        
        var existingStudios = await context.Studios.Where(s => potentialNewStudioNames.Contains(s.Name)).ToListAsync();
        
        var newStudioNames = potentialNewStudioNames.Except(existingStudios.Select(x => x.Name));
        foreach (var studioName in newStudioNames)
        {
            var newStudio = new DbStudio { Name = studioName };
            context.Studios.Add(newStudio);
            existingStudios.Add(newStudio);
        }

        return existingStudios;
    }
}
