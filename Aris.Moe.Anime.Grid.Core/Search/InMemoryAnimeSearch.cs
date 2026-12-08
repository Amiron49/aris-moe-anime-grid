using System.Collections.Concurrent;
using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Grid;

namespace Aris.Moe.Anime.Grid.Core.Search;

/// <summary>
/// Searches all anime in memory. The index is built from <see cref="IAnimeRepository.GetAll"/> and rebuilt whenever the
/// repository returns a new array (after a reload).
/// </summary>
public class InMemoryAnimeSearch(IAnimeRepository repository) : IAnimeSearch
{
    public const int MinimumQueryLength = 2;

    private readonly Lock _buildLock = new();
    private volatile SearchIndex? _index;

    public async Task<AnimeInfo[]> Find(string input, int max = 10)
    {
        var query = TitleNormalizer.Normalize(input);
        if (query.Length < MinimumQueryLength || max <= 0)
            return [];

        var index = await GetIndex();
        return index.Find(query, max);
    }

    public async Task<int> PossibleMatches(IAnimeRestriction restriction, params IAnimeRestriction[] restrictions)
    {
        var index = await GetIndex();
        return index.Matches([restriction, ..restrictions]).Length;
    }

    public async Task<AnimeInfo[]> Matches(IAnimeRestriction restriction, params IAnimeRestriction[] restrictions)
    {
        var index = await GetIndex();
        return index.Matches([restriction, ..restrictions]);
    }

    /// <summary>
    /// The obscurity estimate for the current data.
    /// </summary>
    public async Task<ObscurityProxy> Proxy() => (await GetIndex()).Proxy;

    private async Task<SearchIndex> GetIndex()
    {
        var anime = await repository.GetAll();
        var index = _index;
        if (index != null && ReferenceEquals(index.Source, anime))
            return index;

        lock (_buildLock)
        {
            index = _index;
            if (index != null && ReferenceEquals(index.Source, anime))
                return index;

            // Let go of the old index first, so the old and new one never have to fit in memory together.
            _index = null;
            index = new SearchIndex(anime);
            _index = index;
            return index;
        }
    }

    private sealed class SearchIndex
    {
        public AnimeInfo[] Source { get; }
        public ObscurityProxy Proxy { get; }

        private readonly string[] _vocabulary;
        private readonly Name[] _names;
        private readonly Dictionary<int, (int Popularity, double Proxy)> _rankKeys;
        private readonly ConcurrentDictionary<string, AnimeInfo[]> _matchCache = new();

        // Players type the same beginnings ("nar", "one p") over and over, and every search scans all names. Results
        // only change with the data, which builds a new index, so they're kept until the cache is full and then dropped.
        private const int FindCacheSize = 20_000;
        private readonly ConcurrentDictionary<(string Query, int Max), AnimeInfo[]> _findCache = new();

        public SearchIndex(AnimeInfo[] anime)
        {
            Source = anime;
            Proxy = new ObscurityProxy(anime);

            var vocabulary = new Dictionary<string, int>();
            var names = new List<Name>(anime.Length * 4);

            foreach (var a in anime)
            {
                var seen = new HashSet<string>();
                foreach (var raw in a.Synonyms.Prepend(a.Title))
                {
                    var normalized = TitleNormalizer.Normalize(raw);
                    if (normalized.Length == 0 || !seen.Add(normalized))
                        continue;

                    var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Select(w =>
                        {
                            if (!vocabulary.TryGetValue(w, out var id))
                            {
                                id = vocabulary.Count;
                                vocabulary[w] = id;
                            }

                            return id;
                        })
                        .Distinct()
                        .ToArray();

                    names.Add(new Name(a, normalized, words));
                }
            }

            _vocabulary = new string[vocabulary.Count];
            foreach (var (word, id) in vocabulary)
                _vocabulary[id] = word;

            _names = names.ToArray();
            _rankKeys = anime.ToDictionary(a => a.Id, a => (a.PopularityRank ?? int.MaxValue, Proxy.Get(a)));
        }

        public AnimeInfo[] Find(string query, int max)
        {
            if (_findCache.TryGetValue((query, max), out var cached))
                return cached;

            var found = Search(query, max);
            if (_findCache.Count >= FindCacheSize)
                _findCache.Clear();
            _findCache[(query, max)] = found;
            return found;
        }

        private AnimeInfo[] Search(string query, int max)
        {
            var queryWords = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var prefixWords = queryWords.Select(MatchingWords(fuzzy: false)).ToArray();
            var fuzzyWords = query.Length >= 4 ? queryWords.Select(MatchingWords(fuzzy: true)).ToArray() : null;

            var best = new Dictionary<int, (AnimeInfo Anime, int Tier, int Length)>();

            foreach (var name in _names)
            {
                var tier = Tier(name, query, prefixWords, fuzzyWords);
                if (tier == 0)
                    continue;

                if (!best.TryGetValue(name.Anime.Id, out var existing) || tier < existing.Tier ||
                    (tier == existing.Tier && name.Normalized.Length < existing.Length))
                    best[name.Anime.Id] = (name.Anime, tier, name.Normalized.Length);
            }

            return best.Values
                .OrderBy(b => b.Tier)
                .ThenBy(b => _rankKeys[b.Anime.Id].Popularity)
                .ThenBy(b => _rankKeys[b.Anime.Id].Proxy)
                .ThenBy(b => b.Length)
                .ThenBy(b => b.Anime.Id)
                .Take(max)
                .Select(b => b.Anime)
                .ToArray();
        }

        /// <summary>
        /// 1 exact, 2 prefix, 3 every query word is a prefix of a word, 4 substring, 5 fuzzy, 0 no match.
        /// </summary>
        private static int Tier(Name name, string query, HashSet<int>[] prefixWords, HashSet<int>[]? fuzzyWords)
        {
            if (name.Normalized == query)
                return 1;
            if (name.Normalized.StartsWith(query, StringComparison.Ordinal))
                return 2;
            if (AllWordsMatch(name, prefixWords))
                return 3;
            if (name.Normalized.Contains(query, StringComparison.Ordinal))
                return 4;
            if (fuzzyWords != null && AllWordsMatch(name, fuzzyWords))
                return 5;
            return 0;
        }

        private static bool AllWordsMatch(Name name, HashSet<int>[] queryWordMatches)
        {
            foreach (var matches in queryWordMatches)
            {
                if (matches.Count == 0)
                    return false;

                var found = false;
                foreach (var word in name.Words)
                {
                    if (matches.Contains(word))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// The vocabulary words a query word matches: words it is a prefix of, and with <paramref name="fuzzy"/> also
        /// words within a small edit distance (1 for 4 to 7 characters, 2 for 8 or more).
        /// </summary>
        private Func<string, HashSet<int>> MatchingWords(bool fuzzy) => queryWord =>
        {
            var maxDistance = !fuzzy || queryWord.Length < 4 ? 0 : queryWord.Length < 8 ? 1 : 2;
            var result = new HashSet<int>();

            for (var id = 0; id < _vocabulary.Length; id++)
            {
                var word = _vocabulary[id];
                if (word.StartsWith(queryWord, StringComparison.Ordinal))
                {
                    result.Add(id);
                    continue;
                }

                if (maxDistance == 0)
                    continue;

                if (Math.Abs(word.Length - queryWord.Length) <= maxDistance &&
                    EditDistance.Within(queryWord, word, maxDistance))
                {
                    result.Add(id);
                    continue;
                }

                // A typo in a word that isn't finished yet: compare with the start of the word.
                if (word.Length > queryWord.Length &&
                    EditDistance.Within(queryWord.AsSpan(), word.AsSpan(0, queryWord.Length), maxDistance))
                    result.Add(id);
            }

            return result;
        };

        public AnimeInfo[] Matches(IAnimeRestriction[] restrictions)
        {
            var key = string.Join('|', restrictions.Select(r => r.Identity).Order(StringComparer.Ordinal));
            return _matchCache.GetOrAdd(key, _ => Source
                .Where(a => restrictions.All(r => r.Matches(a)))
                .OrderBy(a => _rankKeys[a.Id].Popularity)
                .ThenBy(a => _rankKeys[a.Id].Proxy)
                .ToArray());
        }

        private sealed record Name(AnimeInfo Anime, string Normalized, int[] Words);
    }
}
