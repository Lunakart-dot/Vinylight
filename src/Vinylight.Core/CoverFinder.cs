using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Vinylight.Core;

/// <summary>A cover that may fit a song.</summary>
/// <param name="Preview">The address of a small copy, to compare it with the cover from Windows.</param>
/// <param name="Large">Addresses of large copies, the best first. Not all of them have to exist.</param>
public sealed record CoverOffer(string Preview, IReadOnlyList<string> Large);

public interface ICoverSource
{
    /// <summary>Covers that may fit, the likeliest first. The caller stops asking once one fits, which saves requests.</summary>
    IAsyncEnumerable<CoverOffer> FindAsync(Track track, CancellationToken ct);
}

/// <summary>Finds large covers in the Cover Art Archive, through the album search of MusicBrainz. Windows only passes on a small one.</summary>
public sealed partial class CoverArtArchive(HttpClient http) : ICoverSource
{
    private const int MostPerSearch = 5, Tries = 4;
    /// <summary>MusicBrainz allows one request a second.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(1.1);
    private static readonly SemaphoreSlim Turn = new(1);
    private static DateTime _next = DateTime.MinValue;
    /// <summary>MusicBrainz asks every app for a place where its maker can be reached.</summary>
    private static readonly ProductInfoHeaderValue Contact = new("(https://github.com/Lunakart-dot/Vinylight)");

    private sealed record Group(string? Id, string? Title, [property: JsonPropertyName("secondary-types")] List<string>? Kinds);
    private sealed record Release([property: JsonPropertyName("release-group")] Group? Group);
    private sealed record Recording(List<Release>? Releases);
    private sealed record Answer([property: JsonPropertyName("release-groups")] List<Group>? Groups, List<Recording>? Recordings);

    public async IAsyncEnumerable<CoverOffer> FindAsync(Track track, [EnumeratorCancellation] CancellationToken ct)
    {
        string title = TrackMatcher.CleanTitle(track.Title), album = CleanAlbum(track.Album), artist = track.Artist.Split(',', ';')[0].Trim();
        var searches = new List<string>();
        if (album.Length > 0)
        {
            if (artist.Length > 0) searches.Add($"release-group?query=releasegroup:{Quoted(album)} AND artist:{Quoted(artist)}");
            // Albums of film music are often listed under their composer or under "Various Artists".
            searches.Add($"release-group?query=releasegroup:{Quoted(album)}");
        }
        if (artist.Length > 0) searches.Add($"recording?query=recording:{Quoted(title)} AND artist:{Quoted(artist)}");

        var seen = new HashSet<string>();
        foreach (string search in searches)
        {
            var answer = await AskAsync(search, ct);
            var groups = (answer?.Groups ?? []).Concat((answer?.Recordings ?? []).SelectMany(r => r.Releases ?? []).Select(r => r.Group).OfType<Group>());
            foreach (var g in groups.Where(g => g.Id is not null).DistinctBy(g => g.Id).OrderByDescending(g => Fit(g, album)).Take(MostPerSearch))
            {
                if (!seen.Add(g.Id!)) continue;
                string front = $"https://coverartarchive.org/release-group/{g.Id}/front";
                yield return new($"{front}-250", [$"{front}-1200", $"{front}-500"]);
            }
        }
    }

    /// <summary>The same album first, and collections with many artists last.</summary>
    private static int Fit(Group group, string album)
    {
        string a = TrackMatcher.Key(CleanAlbum(group.Title ?? "")), b = TrackMatcher.Key(album);
        int same = b.Length == 0 ? 0 : a == b ? 4 : a.StartsWith(b) || b.StartsWith(a) ? 2 : 0;
        return same + (group.Kinds?.Any(k => k is "Compilation" or "DJ-mix" or "Live" or "Mixtape/Street") == true ? 0 : 1);
    }

    private async Task<Answer?> AskAsync(string search, CancellationToken ct)
    {
        int at = search.IndexOf('=') + 1;
        string address = $"https://musicbrainz.org/ws/2/{search[..at]}{Uri.EscapeDataString(search[at..])}&fmt=json&limit=15";
        for (int i = 1; ; i++)
        {
            await Turn.WaitAsync(ct);
            try
            {
                var wait = _next - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
                _next = DateTime.UtcNow + Pause;
            }
            finally { Turn.Release(); }
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            foreach (var part in http.DefaultRequestHeaders.UserAgent) request.Headers.UserAgent.Add(part);
            request.Headers.UserAgent.Add(Contact);
            using var response = await http.SendAsync(request, ct);
            // It says so when it is busy, and usually has time a moment later.
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable && i < Tries) continue;
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<Answer>(JsonSerializerOptions.Web, ct);
        }
    }

    private static string Quoted(string s)
    {
        var text = new StringBuilder("\"");
        foreach (char c in s) text.Append(c is '"' or '\\' ? " " : c);
        return text.Append('"').ToString();
    }

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]\s*$|\s+-\s+(single|ep)\s*$", RegexOptions.IgnoreCase)] private static partial Regex Extra();

    /// <summary>The album's name without additions such as "(Deluxe Edition)" or "- Single".</summary>
    public static string CleanAlbum(string album)
    {
        string s = album.Trim();
        while (Extra().Replace(s, "").Trim() is { Length: > 0 } shorter && shorter != s) s = shorter;
        return s;
    }
}
