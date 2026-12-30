using System.Net;
using Vinylight.Core;
using Xunit;

public class ParserTests
{
    [Fact]
    public void Lrc_line_times_are_spread_over_words_in_order()
    {
        var doc = LrcParser.Parse("[ar:x]\n[00:10.00]hello little world\n[00:12.50]\n[00:20.00][00:30.00]again", "t");
        Assert.False(doc.WordSynced);
        Assert.Equal([10, 20, 30], doc.Lines.Select(l => l.Start));
        Assert.Equal("hello little world", doc.Lines[0].Text);
        Assert.Equal(3, doc.Lines[0].Words.Count);
        Assert.True(doc.Lines[0].End <= 12.5);
        Assert.All(doc.Lines[0].Words.Zip(doc.Lines[0].Words.Skip(1)), p => Assert.Equal(p.First.End, p.Second.Start, 6));
    }

    [Fact]
    public void Lrc_word_tags_and_offset_are_used()
    {
        var doc = LrcParser.Parse("[offset:500]\n[00:10.00]<00:10.00>one <00:10.40>two<00:11.00>", "t");
        Assert.True(doc.WordSynced);
        Assert.Equal("one two", doc.Lines[0].Text);
        Assert.Equal(9.9, doc.Lines[0].Words[1].Start, 3);
        Assert.Equal(10.5, doc.Lines[0].Words[1].End, 3);
    }

    [Fact]
    public void A_long_gap_does_not_stretch_the_line()
    {
        var doc = LrcParser.Parse("[00:10.00]just four short words\n[00:40.00]next", "t");
        Assert.True(doc.Lines[0].End < 15);
    }

    [Fact]
    public void Ttml_keeps_syllables_and_skips_translations()
    {
        const string ttml = """
            <tt xmlns="http://www.w3.org/ns/ttml" xmlns:ttm="http://www.w3.org/ns/ttml#metadata"><body><div>
            <p begin="1:01.0" end="1:03.0"><span begin="1:01.0" end="1:01.5">Riv</span><span begin="1:01.5" end="1:02.0">er</span> <span begin="1:02.0" end="1:03.0">light</span><span ttm:role="x-translation">nope</span></p>
            </div></body></tt>
            """;
        var doc = TtmlParser.Parse(ttml, "t");
        Assert.True(doc.WordSynced);
        Assert.Equal("River light", doc.Lines[0].Text);
        Assert.Equal(61.5, doc.Lines[0].Words[1].Start, 3);
    }

    [Fact]
    public void Lyricsfile_words_and_plain_lines_both_work()
    {
        const string yaml = "version: '1.0'\nlines:\n  - text: 'a b'\n    start_ms: 1000\n    end_ms: 2000\n    words:\n      - text: 'a '\n        start_ms: 1000\n      - text: 'b'\n        start_ms: 1600\n  - text: 'line only'\n    start_ms: 3000\n";
        var doc = LyricsfileParser.Parse(yaml, "t")!;
        Assert.True(doc.WordSynced);
        Assert.Equal(1.6, doc.Lines[0].Words[0].End, 3);
        Assert.Equal(2.0, doc.Lines[0].Words[1].End, 3);
        Assert.Equal(2, doc.Lines[1].Words.Count);
    }

    [Fact]
    public void Index_finds_the_current_line()
    {
        var doc = LrcParser.Parse("[00:01.00]a\n[00:02.00]b\n[00:03.00]c", "t");
        Assert.Equal([-1, 0, 1, 2], new[] { 0.5, 1, 2.9, 99 }.Select(doc.IndexAt));
    }

    [Fact]
    public void Japanese_is_split_by_character() => Assert.Equal(["夜", "に", "go ", "now"], WordEstimator.Tokenize("夜にgo now"));
}

public class MatcherTests
{
    [Theory]
    [InlineData("Song (feat. Someone)", "Song", true)]
    [InlineData("Song - 2011 Remaster", "Song", true)]
    [InlineData("Song - Remastered 2009", "Song", true)]
    [InlineData("Déjà Vu", "deja vu", true)]
    [InlineData("Song - Live at Home", "Song", false)]
    [InlineData("Song (Remix)", "Song", false)]
    public void Titles(string a, string b, bool same) => Assert.Equal(same, TrackMatcher.TitleKey(a) == TrackMatcher.TitleKey(b));

    [Fact]
    public void Amll_index_matches_any_title_and_artist()
    {
        var index = AmllProvider.ParseIndex(["""{"metadata":[["artists",["A & B"]],["musicName",["One","Uno"]]],"rawLyricFile":"f.ttml"}"""]);
        var hit = Assert.Single(index[TrackMatcher.TitleKey("uno")]);
        Assert.True(hit.Artists.Overlaps(TrackMatcher.ArtistKeys("B")));
        Assert.False(hit.Artists.Overlaps(TrackMatcher.ArtistKeys("C")));
    }
}

public class ClockTests
{
    [Fact]
    public void Runs_between_samples_and_stops_on_pause()
    {
        var c = new PlaybackClock { Duration = 200 };
        c.TrackChanged(100);
        c.Update(30, 98, true, 100);
        Assert.Equal(32, c.PositionAt(100), 3);
        Assert.Equal(42, c.PositionAt(110), 3);
        c.Update(30, 98, false, 110);
        Assert.Equal(42, c.PositionAt(130), 3);
        c.Update(30, 98, true, 130);
        Assert.Equal(43, c.PositionAt(131), 3);
    }

    [Fact]
    public void Seeks_jump_and_small_errors_are_smoothed()
    {
        var c = new PlaybackClock { Duration = 200 };
        c.TrackChanged(0);
        c.Update(0, 0, true, 0);
        c.Update(10.2, 10, true, 10);
        Assert.Equal(10, c.PositionAt(10), 3);
        Assert.Equal(15.2, c.PositionAt(15), 3);
        c.Update(90, 16, true, 16);
        Assert.Equal(90, c.PositionAt(16), 3);
    }

    [Fact]
    public void New_track_restarts_unless_its_position_already_arrived()
    {
        var c = new PlaybackClock { Duration = 200 };
        c.TrackChanged(0);
        c.Update(100, 0, true, 0);
        c.TrackChanged(50);
        Assert.Equal(0, c.PositionAt(50), 3);
        c.Update(0, 80, true, 80);
        c.TrackChanged(80.5);
        Assert.Equal(0.5, c.PositionAt(80.5), 3);
    }
}

public class HexColourTests
{
    [Theory]
    [InlineData("#FF5CAA", true)]
    [InlineData(" ff5caa ", true)]
    [InlineData("#abc", true)]
    [InlineData("#12345", false)]
    [InlineData("#GGGGGG", false)]
    [InlineData("Auto", false)]
    [InlineData("", false)]
    public void Accepts_only_hex(string text, bool ok) => Assert.Equal(ok, HexColour.TryParse(text, out _));

    [Fact]
    public void Reads_one_or_two_colours()
    {
        Assert.Equal((new Rgb(255, 0, 0), new Rgb(0, 0, 255)), HexColour.ParsePair("#FF0000,#0000FF"));
        Assert.Equal((new Rgb(0xAA, 0xBB, 0xCC), new Rgb(0xAA, 0xBB, 0xCC)), HexColour.ParsePair("#abc"));
        Assert.Null(HexColour.ParsePair(""));
    }
}

public class SignalTests
{
    [Fact]
    public void Palette_finds_both_colours_and_handles_grey()
    {
        var px = new byte[400];
        for (int i = 0; i < 100; i++) { bool red = i < 60; px[i * 4] = (byte)(red ? 0 : 220); px[i * 4 + 2] = (byte)(red ? 220 : 0); }
        var (a, b) = Palette.FromBgra(px);
        Assert.True(a.R > 200 && a.B < 120);
        Assert.True(b.B > 200 && b.R < 120);
        Array.Fill(px, (byte)128);
        Assert.Equal(Palette.Neutral, Palette.FromBgra(px));
    }

    [Fact]
    public void Beat_level_peaks_on_kicks_and_ignores_silence()
    {
        const int rate = 48000;
        var d = new BeatDetector(rate);
        double onKick = 0, between = 1;
        for (int i = 0; i < rate * 6; i++)
        {
            double t = (double)i / rate, inBeat = t % 0.5;
            double kick = Math.Sin(2 * Math.PI * 60 * inBeat) * Math.Exp(-inBeat * 25);
            d.Add((float)(0.6 * kick + 0.1 * Math.Sin(2 * Math.PI * 3000 * t)));
            if (t > 4 && inBeat is > 0.03 and < 0.06) onKick = Math.Max(onKick, d.Level);
            if (t > 4 && inBeat > 0.45) between = Math.Min(between, d.Level);
        }
        Assert.True(onKick > 0.8, $"kick {onKick}");
        Assert.True(between < 0.3, $"between {between}");
        for (int i = 0; i < rate * 2; i++) d.Add(0);
        Assert.True(d.Level < 0.01);
    }
}

public class LookTests
{
    [Fact]
    public void A_low_note_and_a_high_note_move_different_bars()
    {
        const int rate = 48000;
        int Loudest(double hz)
        {
            var s = new Spectrum(rate);
            for (int i = 0; i < rate; i++) s.Add((float)(0.4 * Math.Sin(2 * Math.PI * hz * i / rate)));
            Assert.All(s.Levels, l => Assert.InRange(l, 0, 1));
            Assert.True(s.Levels.Max() > 0.8);
            return s.Levels.ToList().IndexOf(s.Levels.Max());
        }
        int low = Loudest(80), middle = Loudest(900), high = Loudest(8000);
        Assert.True(low < 4 && middle is > 8 and < 17 && high > 19, $"{low} {middle} {high}");
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(96000)]
    [InlineData(192000)]
    public void Bars_sink_in_silence(int rate)
    {
        var s = new Spectrum(rate);
        for (int i = 0; i < rate; i++) s.Add((float)Math.Sin(i * 0.05));
        for (int i = 0; i < rate * 2; i++) s.Add(0);
        Assert.All(s.Levels, l => Assert.True(l < 0.01));
    }

    [Fact]
    public void Words_stay_in_the_sky_and_apart()
    {
        for (int seed = 0; seed < 60; seed++)
        {
            double[] widths = [50, 20, 90, 60, 15, 110, 40, 30, 70, 55, 25, 80];
            const double w = 800, h = 380, label = 45;
            var places = StarMap.Place(seed, widths, w, h, label);
            Assert.Equal(places, StarMap.Place(seed, widths, w, h, label));
            for (int i = 0; i < places.Length; i++)
            {
                Assert.InRange(places[i].X, widths[i] / 2, w - widths[i] / 2);
                Assert.InRange(places[i].Y, 0, h - label * 0.7);
                for (int j = 0; j < i; j++)
                    Assert.False(Math.Abs(places[i].X - places[j].X) < (widths[i] + widths[j]) / 2 && Math.Abs(places[i].Y - places[j].Y) < label * 0.9, $"seed {seed}: {i} covers {j}");
            }
        }
    }

    [Fact]
    public void Skies_cover_all_lines_in_order()
    {
        var lines = LrcParser.Parse(string.Join("\n", Enumerable.Range(0, 30).Select(i => $"[00:{i * 2:00}.00]" + string.Join(' ', Enumerable.Repeat("word", 1 + i % 17)))), "t").Lines;
        var skies = StarMap.Skies(lines);
        Assert.Equal(0, skies[0]);
        Assert.Equal(skies.Order().Distinct(), skies);
        Assert.Empty(StarMap.Skies([]));
    }

    [Fact]
    public void The_way_around_is_clockwise_and_even()
    {
        const double aspect = 16 / 9.0;
        (double X, double Y)[] way = [(0.001, 0), (0.5, 0), (0.999, 0), (1, 0.5), (0.999, 1), (0.5, 1), (0.001, 1), (0, 0.5)];
        var along = way.Select(p => HaloShape.Along(p.X, p.Y, aspect)).ToList();
        Assert.Equal(along.Order(), along);
        Assert.All(along, a => Assert.InRange(a, 0, 1));
        // Half of the top edge is 16 of the 50 parts around a 16:9 screen, divided by two.
        Assert.Equal(8 / 50.0, along[1], 3);
        Assert.Equal((16 + 4.5) / 50, along[3], 3);
    }

    [Fact]
    public void The_halo_has_its_tail_behind_it()
    {
        Assert.Equal(1, HaloShape.At(0.3, 0.3, 0.5, true), 3);
        Assert.True(HaloShape.At(0.2, 0.3, 0.5, true) > 0.6 && HaloShape.At(0.4, 0.3, 0.5, true) < 0.1);
        Assert.True(HaloShape.At(0.4, 0.3, 0.5, false) > 0.6 && HaloShape.At(0.2, 0.3, 0.5, false) < 0.1);
        Assert.True(HaloShape.At(0.95, 0.05, 0.5, true) > 0.6);
    }
}

public class GlitchTests
{
    [Theory]
    [InlineData(GlitchMode.Soft)]
    [InlineData(GlitchMode.Strong)]
    public void Bursts_are_short_with_a_pause_between_them(GlitchMode mode)
    {
        var clock = new GlitchClock(3);
        int bursts = 0;
        double began = -10, ended = -10;
        int before = 0;
        for (double t = 0; t < 120; t += 0.03)
        {
            int now = clock.Update(t, 0, true, mode);
            if (now != 0 && before == 0) { bursts++; Assert.True(t - ended > 1); began = t; }
            if (now == 0 && before != 0) { ended = t; Assert.True(t - began < 0.55); }
            before = now;
        }
        Assert.InRange(bursts, 15, 90);
    }

    [Fact]
    public void Nothing_happens_when_off_or_paused()
    {
        var clock = new GlitchClock(3);
        for (double t = 0; t < 30; t += 0.03)
        {
            Assert.Equal(0, clock.Update(t, 1, true, GlitchMode.Off));
            Assert.Equal(0, clock.Update(t, 1, false, GlitchMode.Strong));
        }
    }

    [Fact]
    public void Paint_keeps_an_opaque_picture_opaque_and_an_empty_one_empty()
    {
        const int w = 60, h = 40;
        var from = new byte[w * h * 4];
        var to = new byte[from.Length];
        GlitchPaint.Paint(from, to, w, h, 5, 1);
        Assert.All(to, b => Assert.Equal(0, b));
        for (int i = 0; i < from.Length; i++) from[i] = i % 4 == 3 ? (byte)255 : (byte)(i * 7);
        GlitchPaint.Paint(from, to, w, h, 5, 1);
        for (int i = 3; i < to.Length; i += 4) Assert.Equal(255, to[i]);
        Assert.NotEqual(from, to);
    }
}

public class SymbolTests
{
    private static LyricLine Line(params string[] words) => new(0, 1, [.. words.Select(w => new LyricWord(w, 0, 1))]);
    private static string[] Marks(LyricsDoc doc, int line) => [.. doc.Lines[line].Words.Select(w => w.Symbol ?? "")];

    [Theory]
    [InlineData("Love, ", "heart")]
    [InlineData("(night", "moonlight")]
    [InlineData("city\u2019s ", "town")]
    [InlineData("प्यार", "love")]
    public void Finds_a_word_in_any_form(string word, string same) => Assert.Equal(Symbols.For(same), Symbols.For(word) ?? "none");

    [Theory]
    [InlineData("the ")]
    [InlineData("glove")]
    [InlineData("...")]
    [InlineData("")]
    public void Other_words_have_none(string word) => Assert.Null(Symbols.For(word));

    [Fact]
    public void There_are_fifty() => Assert.Equal(50, Symbols.All.Select(s => s.Shape).Distinct().Count());

    [Fact]
    public void Marks_two_words_in_a_line_and_not_the_same_twice()
    {
        var doc = Symbols.Mark(new([Line("love ", "love ", "city ", "rain "), Line("love ", "door"), Line("love")], true, ""));
        Assert.Equal([Symbols.For("love")!, "", Symbols.For("city")!, ""], Marks(doc, 0));
        Assert.Equal(["", Symbols.For("door")!], Marks(doc, 1));
        Assert.Equal([Symbols.For("love")!], Marks(doc, 2));
    }

    [Fact]
    public void Syllables_count_as_one_word()
    {
        var doc = Symbols.Mark(new([Line("mu", "sic ", "sun", "day")], true, ""));
        Assert.Equal([Symbols.For("music")!, "", "", ""], Marks(doc, 0));
    }
}

public sealed class ServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) { Calls++; return Task.FromResult(answer(r)); }
    }

    private static readonly Track T = new("Song", "Me", "Album", 100);

    [Fact]
    public async Task Search_prefers_word_sync_and_result_is_cached()
    {
        var fake = new Fake(r => r.RequestUri!.AbsolutePath.EndsWith("/get")
            ? new(HttpStatusCode.OK) { Content = new StringContent("""{"syncedLyrics":"[00:01.00]line","duration":100}""") }
            : new(HttpStatusCode.OK) { Content = new StringContent("""[{"syncedLyrics":"[00:01.00]wrong","duration":150,"hasWordSync":true},{"duration":101,"hasWordSync":true,"lyricsfile":"lines:\n  - text: hi\n    start_ms: 5\n    words:\n      - text: hi\n        start_ms: 5\n"}]""") });
        var service = new LyricsService([new LrclibProvider(new HttpClient(fake))], _dir);
        var doc = await service.FindAsync(T, default);
        Assert.True(doc!.WordSynced);
        Assert.Equal("hi", doc.Lines[0].Text);
        int calls = fake.Calls;
        Assert.Equal("hi", (await service.FindAsync(T, default))!.Lines[0].Text);
        Assert.Equal(calls, fake.Calls);
    }

    [Fact]
    public async Task Offline_is_reported_and_not_cached()
    {
        bool online = false;
        var fake = new Fake(_ => online ? new(HttpStatusCode.NotFound) : throw new HttpRequestException("offline"));
        var service = new LyricsService([new LrclibProvider(new HttpClient(fake))], _dir);
        await Assert.ThrowsAsync<LyricsUnavailableException>(() => service.FindAsync(T, default));
        online = true;
        Assert.Null(await service.FindAsync(T, default));
    }
}

public class CoverTests
{
    private sealed class Fake(Func<Uri, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<string> Asked = [];
        public string From = "";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) { From = r.Headers.UserAgent.ToString(); Asked.Add(Uri.UnescapeDataString(r.RequestUri!.PathAndQuery)); return Task.FromResult(answer(r.RequestUri!)); }
    }

    private static HttpResponseMessage Json(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, System.Text.Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Same_album_comes_first_and_a_busy_server_is_asked_again()
    {
        int calls = 0;
        var fake = new Fake(u => ++calls == 1 ? new(HttpStatusCode.ServiceUnavailable) : Json(u.AbsolutePath.EndsWith("/recording")
            ? """{"recordings":[{"title":"Song","releases":[{"id":"x","release-group":{"id":"single","title":"Song"}},{"id":"y","release-group":{"id":"best","title":"Best of","secondary-types":["Compilation"]}},{"id":"z"}]}]}"""
            : """{"release-groups":[{"id":"best","title":"Album Hits","secondary-types":["Compilation"]},{"id":"right","title":"Album (Deluxe)","primary-type":"Album"}]}"""));
        var offers = new List<CoverOffer>();
        var http = new HttpClient(fake);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Vinylight/1.2.3");
        await foreach (var o in new CoverArtArchive(http).FindAsync(new Track("Song (feat. You)", "Me, You", "Album (Original Motion Picture Soundtrack)", 100), default)) offers.Add(o);
        Assert.Equal(["right", "best", "single"], offers.Select(o => o.Preview.Split('/')[4]));
        Assert.EndsWith("/front-1200", offers[0].Large[0]);
        Assert.Equal(4, calls);
        Assert.Contains("releasegroup:\"Album\" AND artist:\"Me\"", fake.Asked[0]);
        Assert.Contains("recording:\"Song\" AND artist:\"Me\"", fake.Asked[^1]);
        Assert.Equal("Vinylight/1.2.3 (https://github.com/Lunakart-dot/Vinylight)", fake.From);
    }

    [Theory]
    [InlineData("Levels - Single", "Levels")]
    [InlineData("Album (Deluxe) [2020 Remaster]", "Album")]
    [InlineData("(What's the Story) Morning Glory?", "(What's the Story) Morning Glory?")]
    [InlineData("(Deluxe)", "(Deluxe)")]
    public void Album_names_lose_their_additions(string album, string clean) => Assert.Equal(clean, CoverArtArchive.CleanAlbum(album));

    private static byte[] Sheet(int side, Func<int, int, byte> grey)
    {
        var p = new byte[side * side * 4];
        for (int i = 0; i < p.Length; i++) p[i] = i % 4 == 3 ? (byte)255 : grey(i / 4 % side, i / 4 / side);
        return p;
    }

    [Fact]
    public void Finds_the_cover_on_a_sheet_with_a_logo()
    {
        Assert.Equal((33, 0, 234), CoverPicture.Find(Sheet(300, (x, y) => x is >= 33 and < 267 && y < 234 ? (byte)(x + y) : (byte)0), 300, 300));
        Assert.Equal((0, 0, 300), CoverPicture.Find(Sheet(300, (x, y) => (byte)(x + y)), 300, 300));
        Assert.Equal((20, 0, 60), CoverPicture.Find(new byte[100 * 60 * 4], 100, 60));
    }

    [Fact]
    public void Same_picture_in_another_brightness_counts_as_the_same()
    {
        byte[] a = [.. Enumerable.Range(0, 768).Select(i => (byte)(i % 200))], near = [.. a.Select(b => (byte)(b + 6))], other = [.. a.Reverse()];
        Assert.True(CoverPicture.Difference(a, near) < 0.04);
        Assert.True(CoverPicture.Difference(a, other) > 0.15);
    }

    [Fact]
    public void Enlarging_keeps_plain_areas_and_edges()
    {
        var large = CoverPicture.Enlarge(Sheet(20, (x, _) => x < 10 ? (byte)50 : (byte)200), 20, 20, 3);
        Assert.Equal(60 * 60 * 4, large.Length);
        Assert.Equal(50, large[(30 * 60 + 5) * 4]);
        Assert.Equal(200, large[(30 * 60 + 55) * 4]);
        Assert.True(large[(30 * 60 + 28) * 4] < 80 && large[(30 * 60 + 31) * 4] > 170);
    }
}

public class WordTimesTests
{
    private static LyricLine Line(double start, params double[] lengths)
    {
        var words = new List<LyricWord>();
        double at = start;
        foreach (double s in lengths) { words.Add(new("word ", at, at + s)); at += s; }
        return new(start, at, words);
    }

    private static LyricsDoc Repair(params LyricLine[] lines) => WordTimes.Repair(new(lines, true, "test"));

    [Fact]
    public void RushedLineIsSpreadOutAndGoodLinesStay()
    {
        LyricLine[] good = [.. Enumerable.Range(1, 6).Select(i => Line(i * 4, 0.4, 0.4, 0.4, 0.4, 0.4))];
        var doc = Repair([Line(0, 0.04, 0.04, 0.04, 0.04, 0.04), .. good]);
        Assert.Equal(good, doc.Lines.Skip(1));
        Assert.Equal(0, doc.Lines[0].Start);
        // At the pace of the good lines.
        Assert.Equal(2, doc.Lines[0].Words[^1].End, 2);
        Assert.Equal("word word word word word", doc.Lines[0].Text);
        Assert.All(doc.Lines[0].Words, w => Assert.Equal(0.4, w.End - w.Start, 2));
    }

    [Fact]
    public void FastSingingWithoutAPauseStays()
    {
        var doc = new LyricsDoc([Line(0, 0.1, 0.1, 0.1, 0.1), Line(0.42, 0.1, 0.1, 0.1, 0.1), Line(0.84, 0.1, 0.1, 0.1, 0.1)], true, "test");
        Assert.Same(doc, WordTimes.Repair(doc));
    }

    [Fact]
    public void OneLongWordDoesNotHideTheOthers() =>
        Assert.True(Repair(Line(0, 2.5, 0.02, 0.02, 0.02, 0.02), Line(3, 0.4, 0.4, 0.4)).Lines[0].Words[2].Start > 0.5);

    [Fact]
    public void ManyWrongLinesMakeTheOthersSuspicious()
    {
        var hasty = Line(4, 0.2, 0.2, 0.2, 0.2);
        Assert.Same(hasty, Repair(Line(0, 0.4, 0.4, 0.4), hasty, Line(8, 0.4, 0.4, 0.4)).Lines[1]);
        Assert.NotEqual(hasty, Repair(Line(0, 0.02, 0.02, 0.02, 0.02), hasty, Line(8, 0.4, 0.4, 0.4)).Lines[1]);
    }
}

public class TtmlNamespaceTests
{
    [Fact]
    public void TextOutsideTheNamespaceIsRead()
    {
        var doc = TtmlParser.Parse("""<tt xmlns="http://www.w3.org/ns/ttml"><body><div xmlns=""><p begin="00:01.000" end="00:02.000"><span begin="00:01.000" end="00:01.400">Hello</span> <span begin="00:01.500" end="00:02.000">you</span></p></div></body></tt>""", "test");
        Assert.True(doc.WordSynced);
        Assert.Equal("Hello you", Assert.Single(doc.Lines).Text);
    }
}
