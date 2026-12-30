using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vinylight.Core;

public interface ILyricsProvider
{
    /// <summary>Returns null when the source has no timed lyrics for the track. Throws when the source can't be reached.</summary>
    Task<LyricsDoc?> FindAsync(Track track, CancellationToken ct);
}

public sealed class LrclibProvider(HttpClient http) : ILyricsProvider
{
    private const string Base = "https://lrclib.net/api";
    private const double DurationTolerance = 3;

    private sealed record Entry(string? SyncedLyrics, string? Lyricsfile, bool Instrumental, double Duration, bool HasWordSync);

    public async Task<LyricsDoc?> FindAsync(Track track, CancellationToken ct)
    {
        string title = Uri.EscapeDataString(track.Title), artist = Uri.EscapeDataString(track.Artist);
        string url = $"{Base}/get?track_name={title}&artist_name={artist}";
        if (track.Album.Length > 0) url += $"&album_name={Uri.EscapeDataString(track.Album)}";
        if (track.Duration > 0) url += FormattableString.Invariant($"&duration={Math.Round(track.Duration)}");

        var exact = await GetAsync<Entry>(url, ct);
        var doc = exact is null ? null : ToDoc(exact);
        if (doc is { WordSynced: true } or { Instrumental: true }) return doc;

        // Another release of the same recording may have word times, or any timed lyrics at all.
        string cleanTitle = Uri.EscapeDataString(TrackMatcher.CleanTitle(track.Title));
        var found = await GetAsync<List<Entry>>($"{Base}/search?track_name={cleanTitle}&artist_name={artist}", ct) ?? [];
        var best = found
            .Where(e => track.Duration <= 0 || Math.Abs(e.Duration - track.Duration) <= DurationTolerance)
            .OrderByDescending(e => e.HasWordSync)
            .ThenBy(e => Math.Abs(e.Duration - track.Duration))
            .Select(ToDoc).FirstOrDefault(d => d is { Lines.Count: > 0 });
        return best is { WordSynced: true } ? best : doc ?? best;
    }

    private async Task<T?> GetAsync<T>(string url, CancellationToken ct) where T : class
    {
        for (int attempt = 0; ; attempt++)
        {
            using var response = await http.GetAsync(url, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable && attempt < 2)
            {
                await Task.Delay(TimeSpan.FromSeconds(1 + attempt), ct);
                continue;
            }
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<T>(JsonSerializerOptions.Web, ct);
        }
    }

    private static LyricsDoc? ToDoc(Entry e)
    {
        const string source = "LRCLIB";
        if (e.Instrumental) return new LyricsDoc([], false, source, Instrumental: true);
        if (!string.IsNullOrWhiteSpace(e.Lyricsfile))
        {
            try
            {
                if (LyricsfileParser.Parse(e.Lyricsfile, source) is { Lines.Count: > 0 } doc) return doc;
            }
            catch (YamlDotNet.Core.YamlException) { /* The plain LRC text below still works. */ }
        }
        if (string.IsNullOrWhiteSpace(e.SyncedLyrics)) return null;
        return LrcParser.Parse(e.SyncedLyrics, source) is { Lines.Count: > 0 } lrc ? lrc : null;
    }
}

/// <summary>The public-domain AMLL TTML database: word times only, for a few thousand songs.</summary>
public sealed class AmllProvider(HttpClient http, string cacheFolder) : ILyricsProvider
{
    private const string Base = "https://raw.githubusercontent.com/amll-dev/amll-ttml-db/main";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, List<(HashSet<string> Artists, string File)>>? _index;
    private DateTime _loadedAt;

    public async Task<LyricsDoc?> FindAsync(Track track, CancellationToken ct)
    {
        var index = await IndexAsync(ct);
        if (!index.TryGetValue(TrackMatcher.TitleKey(track.Title), out var entries)) return null;
        var artists = TrackMatcher.ArtistKeys(track.Artist);

        // Newer files come last and replace older attempts at the same song.
        foreach (var (_, file) in entries.Where(e => e.Artists.Overlaps(artists)).Reverse().Take(3))
        {
            using var response = await http.GetAsync($"{Base}/raw-lyrics/{file}", ct);
            if (response.StatusCode == HttpStatusCode.NotFound) continue;
            response.EnsureSuccessStatusCode();
            LyricsDoc doc;
            try { doc = TtmlParser.Parse(await response.Content.ReadAsStringAsync(ct), "AMLL TTML DB"); }
            catch (System.Xml.XmlException) { continue; }
            bool fits = track.Duration <= 0 || doc.Lines.Count > 0 && doc.Lines[^1].Start < track.Duration;
            if (doc.WordSynced && fits) return doc;
        }
        return null;
    }

    private async Task<Dictionary<string, List<(HashSet<string> Artists, string File)>>> IndexAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_index is not null && DateTime.UtcNow - _loadedAt < TimeSpan.FromDays(1)) return _index;
            string path = Path.Combine(cacheFolder, "amll-index.jsonl");
            if (!File.Exists(path) || DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > TimeSpan.FromDays(1))
            {
                try
                {
                    string fresh = await http.GetStringAsync($"{Base}/metadata/raw-lyrics-index.jsonl", ct);
                    Directory.CreateDirectory(cacheFolder);
                    await File.WriteAllTextAsync(path + ".tmp", fresh, ct);
                    File.Move(path + ".tmp", path, overwrite: true);
                }
                catch (HttpRequestException) when (File.Exists(path)) { /* Yesterday's index is good enough. */ }
            }
            _index = ParseIndex(await File.ReadAllLinesAsync(path, ct));
            _loadedAt = DateTime.UtcNow;
            return _index;
        }
        finally { _gate.Release(); }
    }

    public static Dictionary<string, List<(HashSet<string> Artists, string File)>> ParseIndex(IEnumerable<string> jsonLines)
    {
        var index = new Dictionary<string, List<(HashSet<string> Artists, string File)>>();
        foreach (var line in jsonLines.Where(l => l.Length > 0))
        {
            using var json = JsonDocument.Parse(line);
            string file = json.RootElement.GetProperty("rawLyricFile").GetString()!;
            string[] titles = [], artists = [];
            foreach (var pair in json.RootElement.GetProperty("metadata").EnumerateArray())
            {
                string[] Values() => [.. pair[1].EnumerateArray().Select(v => v.GetString() ?? "").Where(v => v.Length > 0)];
                switch (pair[0].GetString())
                {
                    case "musicName": titles = Values(); break;
                    case "artists": artists = Values(); break;
                }
            }
            var artistKeys = artists.SelectMany(TrackMatcher.ArtistKeys).ToHashSet();
            foreach (var key in titles.Select(TrackMatcher.TitleKey).Distinct())
            {
                if (!index.TryGetValue(key, out var list)) index[key] = list = [];
                list.Add((artistKeys, file));
            }
        }
        return index;
    }
}

/// <summary>Asks every source, prefers real word times and then the first source, and remembers answers on disk.</summary>
public sealed class LyricsService(IReadOnlyList<ILyricsProvider> providers, string cacheFolder)
{
    private static readonly TimeSpan MissLifetime = TimeSpan.FromDays(1), LineSyncLifetime = TimeSpan.FromDays(14);
    private sealed record Cached(DateTime At, LyricsDoc? Doc);

    public async Task<LyricsDoc?> FindAsync(Track track, CancellationToken ct) =>
        await LoadAsync(track, ct) is { } doc ? WordTimes.Repair(doc) : null;

    /// <summary>The lyrics as the source has them. They are also saved like that, so a better repair helps old files too.</summary>
    private async Task<LyricsDoc?> LoadAsync(Track track, CancellationToken ct)
    {
        string path = Path.Combine(cacheFolder, CacheName(track));
        if (await ReadAsync(path, ct) is { } cached) return cached.Doc;

        var results = await Task.WhenAll(providers.Select(async p =>
        {
            try { return (Doc: await p.FindAsync(track, ct), Error: (Exception?)null); }
            catch (Exception e) when (e is HttpRequestException or JsonException or IOException || e is TaskCanceledException && !ct.IsCancellationRequested)
            { return (null, e); }
        }));

        var docs = results.Select(r => r.Doc).OfType<LyricsDoc>().ToList();
        var best = docs.FirstOrDefault(d => d.WordSynced) ?? docs.FirstOrDefault(d => d.Lines.Count > 0) ?? docs.FirstOrDefault();
        var error = results.Select(r => r.Error).FirstOrDefault(e => e is not null);
        if (best is null && error is not null) throw new LyricsUnavailableException(error);

        // An answer found while a source was down may be worse than usual, so it is not kept.
        if (error is null) await WriteAsync(path, new Cached(DateTime.UtcNow, best), ct);
        return best;
    }

    /// <summary>A new number makes the app ask again for songs it already knows, after a change in how lyrics are chosen or read.</summary>
    private const int CacheVersion = 2;

    private static string CacheName(Track t)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(FormattableString.Invariant($"{CacheVersion}\n{t.Artist}\n{t.Title}\n{t.Album}\n{Math.Round(t.Duration)}"));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..32] + ".json";
    }

    private static async Task<Cached?> ReadAsync(string path, CancellationToken ct)
    {
        try
        {
            var cached = JsonSerializer.Deserialize<Cached>(await File.ReadAllTextAsync(path, ct));
            if (cached is null) return null;
            var age = DateTime.UtcNow - cached.At;
            if (cached.Doc is null) return age < MissLifetime ? cached : null;
            return cached.Doc.WordSynced || age < LineSyncLifetime ? cached : null;
        }
        catch (Exception e) when (e is IOException or JsonException) { return null; }
    }

    private async Task WriteAsync(string path, Cached value, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(cacheFolder);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(value), ct);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* The cache is optional. */ }
    }
}

public sealed class LyricsUnavailableException(Exception inner) : Exception("No lyrics source could be reached.", inner);
