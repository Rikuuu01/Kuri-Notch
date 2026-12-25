using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using NotchWin.Models;
using Serilog;

namespace NotchWin.Services
{
    public class TtmlLyricsService : ITtmlLyricsService
    {
        private static readonly HttpClient _httpClient = new HttpClient(SharedHttpClient.Handler, disposeHandler: false)
        {
            Timeout = TimeSpan.FromSeconds(4)
        };

        static TtmlLyricsService()
        {
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("NotchWin/1.0 (Windows; Dynamic Notch Music Overlay)");
        }

        public async Task<LyricsCandidate?> GetSyllableLyricsAsync(string title, string artist, TimeSpan duration, CancellationToken ct = default)
        {
            var list = await GetSyllableCandidatesAsync(title, artist, duration, ct);
            return list
                .OrderByDescending(c => c.Result.Lines.Any(l => l.HasBackgroundText))
                .ThenByDescending(c => c.Score)
                .FirstOrDefault();
        }

        public async Task<List<LyricsCandidate>> GetSyllableCandidatesAsync(string title, string artist, TimeSpan duration, CancellationToken ct = default)
        {
            var results = new List<LyricsCandidate>();
            if (string.IsNullOrWhiteSpace(title))
            {
                return results;
            }

            try
            {
                string cleanArtist = artist?.Trim() ?? string.Empty;
                string cleanTitle = title.Trim();

                var apiKey = AppSettings.Current?.SpicyLyricsApiKey;
                if (string.IsNullOrWhiteSpace(apiKey))
                {
                    apiKey = SettingsService.Instance?.CurrentSettings?.SpicyLyricsApiKey;
                }

                Task<LyricsCandidate?> officialTask = !string.IsNullOrWhiteSpace(apiKey)
                    ? QueryOfficialSpicyLyricsAsync(cleanTitle, cleanArtist, duration, apiKey.Trim(), ct)
                    : Task.FromResult<LyricsCandidate?>(null);

                Task<LyricsCandidate?> betterLyricsTask = QueryBetterLyricsAsync(cleanTitle, cleanArtist, duration, ct);
                Task<LyricsCandidate?> lyricsPlusTask = QueryLyricsPlusAsync(cleanTitle, cleanArtist, duration, ct);

                await Task.WhenAll(officialTask, betterLyricsTask, lyricsPlusTask);

                if (officialTask.Result != null) results.Add(officialTask.Result);
                if (lyricsPlusTask.Result != null) results.Add(lyricsPlusTask.Result);
                if (betterLyricsTask.Result != null) results.Add(betterLyricsTask.Result);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to query TTML/Syllable lyric candidates for '{Title}' by '{Artist}'", title, artist);
            }

            return results;
        }

        private static async Task<LyricsCandidate?> QueryBetterLyricsAsync(string cleanTitle, string cleanArtist, TimeSpan duration, CancellationToken ct)
        {
            try
            {
                string url = $"https://api.betterlyrics.org/getLyrics?a={Uri.EscapeDataString(cleanArtist)}&s={Uri.EscapeDataString(cleanTitle)}";
                using var response = await _httpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode) return null;

                var jsonStr = await response.Content.ReadAsStringAsync(ct);
                if (string.IsNullOrWhiteSpace(jsonStr)) return null;

                using var jsonDoc = JsonDocument.Parse(jsonStr);
                if (!jsonDoc.RootElement.TryGetProperty("ttml", out var ttmlElem)) return null;

                string? ttmlContent = ttmlElem.GetString();
                if (string.IsNullOrWhiteSpace(ttmlContent) || !ttmlContent.Contains("<tt")) return null;

                var candidate = ParseTtmlToCandidate(ttmlContent, cleanTitle, cleanArtist, duration);
                if (candidate != null)
                {
                    Log.Information("Loaded BetterLyrics TTML lyrics for '{Title}' by '{Artist}' (Lines: {Count}, BgLines: {BgCount})",
                        cleanTitle, cleanArtist, candidate.Result.Lines.Count, candidate.Result.Lines.Count(l => l.HasBackgroundText));
                }
                return candidate;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log.Debug(ex, "BetterLyrics query failed for '{Title}'", cleanTitle);
                return null;
            }
        }

        private static void NormalizeSyllableOffsets(string raw, List<SyllableItem> syls, out string trimmed)
        {
            int leadingSpaces = 0;
            while (leadingSpaces < raw.Length && char.IsWhiteSpace(raw[leadingSpaces]))
            {
                leadingSpaces++;
            }
            if (leadingSpaces > 0)
            {
                foreach (var syl in syls)
                {
                    syl.CharStartIndex = Math.Max(0, syl.CharStartIndex - leadingSpaces);
                }
            }
            trimmed = raw.Trim();
        }

        private static void StripOuterParensAndRealign(ref string bgText, List<SyllableItem> bgSyls)
        {
            if (bgText.Length >= 2 && bgText.StartsWith('(') && bgText.EndsWith(')'))
            {
                bgText = bgText[1..^1].Trim();
                foreach (var syl in bgSyls)
                {
                    syl.CharStartIndex = Math.Max(0, syl.CharStartIndex - 1);
                    syl.Text = syl.Text.Trim('(', ')').Trim();
                    syl.CharLength = Math.Min(syl.CharLength, Math.Max(0, bgText.Length - syl.CharStartIndex));
                }
            }
        }

        public static LyricsCandidate? ParseTtmlToCandidate(string ttmlXml, string title, string artist, TimeSpan expectedDuration)
        {
            try
            {
                var doc = XDocument.Parse(ttmlXml, LoadOptions.PreserveWhitespace);
                var pElements = doc.Descendants().Where(e => e.Name.LocalName == "p").ToList();
                if (pElements.Count == 0)
                {
                    return null;
                }

                var lines = new List<LyricsLine>();

                foreach (var p in pElements)
                {
                    var sbText = new StringBuilder();
                    var sbBgText = new StringBuilder();
                    var syllables = new List<SyllableItem>();
                    var bgSyllables = new List<SyllableItem>();
                    TimeSpan? lineStart = ParseTimeSpan(p.Attribute("begin")?.Value);
                    TimeSpan? lineEnd = ParseTimeSpan(p.Attribute("end")?.Value);

                    void ProcessNodes(IEnumerable<XNode> nodes, bool inBg = false)
                    {
                        foreach (var node in nodes)
                        {
                            var targetSb = inBg ? sbBgText : sbText;
                            var targetSyllables = inBg ? bgSyllables : syllables;

                            if (node is XText textNode)
                            {
                                if (string.IsNullOrWhiteSpace(textNode.Value))
                                {
                                    // Spasi antar elemen: gabungkan whitespace menjadi satu spasi jika karakter sebelumnya bukan spasi
                                    if (targetSb.Length > 0 && !char.IsWhiteSpace(targetSb[^1]))
                                    {
                                        targetSb.Append(' ');
                                    }
                                }
                                else
                                {
                                    targetSb.Append(textNode.Value);
                                }
                            }
                            else if (node is XElement elem)
                            {
                                if (elem.Name.LocalName == "span")
                                {
                                    string? roleAttr = elem.Attributes()
                                        .FirstOrDefault(a => a.Name.LocalName == "role")?.Value;
                                    bool isBgSpan = inBg || string.Equals(roleAttr, "x-bg", StringComparison.OrdinalIgnoreCase);

                                    var childSpans = elem.Elements().Where(x => x.Name.LocalName == "span").ToList();
                                    if (childSpans.Count > 0)
                                    {
                                        ProcessNodes(elem.Nodes(), isBgSpan);
                                    }
                                    else
                                    {
                                        var spanSb = isBgSpan ? sbBgText : sbText;
                                        var spanSyllables = isBgSpan ? bgSyllables : syllables;

                                        var sBegin = ParseTimeSpan(elem.Attribute("begin")?.Value);
                                        var sEnd = ParseTimeSpan(elem.Attribute("end")?.Value);
                                        string spanText = elem.Value;

                                        // Hindari spasi ganda bila spanText diawali spasi dan spanSb sudah berakhiran spasi
                                        if (spanSb.Length > 0 && char.IsWhiteSpace(spanSb[^1]) && spanText.StartsWith(' '))
                                        {
                                            spanText = spanText.TrimStart(' ');
                                        }

                                        int startIdx = spanSb.Length;
                                        int len = spanText.Length;
                                        spanSb.Append(spanText);

                                        if (sBegin.HasValue && sEnd.HasValue)
                                        {
                                            spanSyllables.Add(new SyllableItem
                                            {
                                                StartTime = sBegin.Value,
                                                EndTime = sEnd.Value,
                                                Text = spanText.Trim(),
                                                CharStartIndex = startIdx,
                                                CharLength = len
                                            });
                                        }
                                    }
                                }
                                else
                                {
                                    ProcessNodes(elem.Nodes(), inBg);
                                }
                            }
                        }
                    }

                    ProcessNodes(p.Nodes());

                    string fullLine = sbText.ToString();
                    string fullBg = sbBgText.ToString();
                    if (string.IsNullOrWhiteSpace(fullLine) && string.IsNullOrWhiteSpace(fullBg)) continue;

                    NormalizeSyllableOffsets(fullLine, syllables, out string trimmedLine);
                    NormalizeSyllableOffsets(fullBg, bgSyllables, out string trimmedBg);
                    StripOuterParensAndRealign(ref trimmedBg, bgSyllables);

                    bool pIsBgRole = string.Equals(p.Attributes().FirstOrDefault(a => a.Name.LocalName == "role")?.Value, "x-bg", StringComparison.OrdinalIgnoreCase);

                    // If <p ttm:role="x-bg"> is a standalone paragraph overlapping the previous lead line, attach as its background vocal
                    if ((pIsBgRole || string.IsNullOrWhiteSpace(trimmedLine)) && lines.Count > 0)
                    {
                        string attachText = !string.IsNullOrWhiteSpace(trimmedBg) ? trimmedBg : trimmedLine;
                        var attachSyls = !string.IsNullOrWhiteSpace(trimmedBg) ? bgSyllables : syllables;
                        TimeSpan pStart = lineStart ?? (attachSyls.Count > 0 ? attachSyls[0].StartTime : TimeSpan.Zero);
                        var prev = lines[^1];
                        TimeSpan prevEnd = prev.EndTime ?? prev.Time + TimeSpan.FromSeconds(4);

                        if (pIsBgRole && !string.IsNullOrWhiteSpace(attachText) && string.IsNullOrWhiteSpace(prev.BackgroundText) && pStart <= prevEnd + TimeSpan.FromSeconds(1.5))
                        {
                            StripOuterParensAndRealign(ref attachText, attachSyls);
                            prev.BackgroundText = attachText;
                            prev.BackgroundSyllables = attachSyls;
                            continue;
                        }
                    }

                    // If a line only has background vocals and no lead text, promote it to lead text
                    if (string.IsNullOrWhiteSpace(trimmedLine) && !string.IsNullOrWhiteSpace(trimmedBg))
                    {
                        trimmedLine = trimmedBg;
                        syllables = bgSyllables;
                        trimmedBg = string.Empty;
                        bgSyllables = new List<SyllableItem>();
                    }

                    if (!lineStart.HasValue)
                    {
                        if (syllables.Count > 0) lineStart = syllables[0].StartTime;
                        else if (bgSyllables.Count > 0) lineStart = bgSyllables[0].StartTime;
                    }
                    if (!lineEnd.HasValue)
                    {
                        if (syllables.Count > 0) lineEnd = syllables[^1].EndTime;
                        else if (bgSyllables.Count > 0) lineEnd = bgSyllables[^1].EndTime;
                    }

                    var line = new LyricsLine(lineStart ?? TimeSpan.Zero, trimmedLine)
                    {
                        EndTime = lineEnd,
                        Syllables = syllables,
                        BackgroundText = trimmedBg,
                        BackgroundSyllables = bgSyllables
                    };

                    lines.Add(line);
                }

                if (lines.Count == 0)
                {
                    return null;
                }

                lines.Sort((a, b) => a.Time.CompareTo(b.Time));
                bool hasSyllables = lines.Any(l => l.HasSyllables);

                var lyricsResult = new LyricsResult
                {
                    Found = true,
                    IsSynced = true,
                    IsSyllableSynced = hasSyllables,
                    Provider = "SpicyLyrics",
                    Lines = lines,
                    PlainLyrics = string.Join("\n", lines.Select(l => l.Text))
                };

                return new LyricsCandidate
                {
                    Id = 99990001,
                    TrackName = title,
                    ArtistName = artist,
                    AlbumName = "Spicy Lyrics · Syllable Sync",
                    Duration = expectedDuration.TotalSeconds > 0 ? expectedDuration.TotalSeconds : null,
                    Provider = "SpicyLyrics",
                    IsInstrumental = false,
                    IsSynced = true,
                    IsSyllableSynced = hasSyllables,
                    Score = 2000.0, // Top priority above line-synced LRCLIB (+1000)
                    Result = lyricsResult
                };
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to parse TTML XML to LyricsCandidate");
                return null;
            }
        }

        public static TimeSpan? ParseTimeSpan(string? str)
        {
            if (string.IsNullOrWhiteSpace(str)) return null;
            str = str.Trim();

            if (str.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(str[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out double ms))
                    return TimeSpan.FromMilliseconds(ms);
                return null;
            }
            if (str.EndsWith("s", StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(str[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double sec))
                    return TimeSpan.FromSeconds(sec);
                return null;
            }

            if (str.Contains(':'))
            {
                var parts = str.Split(':');
                if (parts.Length == 2)
                {
                    if (double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double m) &&
                        double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double s))
                    {
                        return TimeSpan.FromSeconds(m * 60 + s);
                    }
                }
                else if (parts.Length == 3)
                {
                    if (double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double h) &&
                        double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double m) &&
                        double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double s))
                    {
                        return TimeSpan.FromSeconds(h * 3600 + m * 60 + s);
                    }
                }
            }

            if (double.TryParse(str, NumberStyles.Float, CultureInfo.InvariantCulture, out double rawSec))
            {
                return TimeSpan.FromSeconds(rawSec);
            }

            return null;
        }

        private static async Task<LyricsCandidate?> QueryOfficialSpicyLyricsAsync(string title, string artist, TimeSpan duration, string apiKey, CancellationToken ct)
        {
            try
            {
                string searchUrl = $"https://api.spicylyrics.org/v1/tracks/search?title={Uri.EscapeDataString(title)}&artist={Uri.EscapeDataString(artist)}";
                if (duration.TotalSeconds > 10)
                {
                    searchUrl += $"&duration={Math.Round(duration.TotalSeconds)}";
                }

                using var searchReq = new HttpRequestMessage(HttpMethod.Get, searchUrl);
                searchReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
                using var searchRes = await _httpClient.SendAsync(searchReq, ct);
                if (!searchRes.IsSuccessStatusCode)
                {
                    Log.Debug("Official Spicy Lyrics search returned HTTP {StatusCode} for '{Title}'", searchRes.StatusCode, title);
                    return null;
                }

                var searchJson = await searchRes.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(searchJson);
                if (!doc.RootElement.TryGetProperty("Body", out var body))
                {
                    return null;
                }

                JsonElement trackArray = default;
                if (body.ValueKind == JsonValueKind.Array)
                {
                    trackArray = body;
                }
                else if (body.ValueKind == JsonValueKind.Object && body.TryGetProperty("results", out var resElem) && resElem.ValueKind == JsonValueKind.Array)
                {
                    trackArray = resElem;
                }
                else
                {
                    return null;
                }

                if (trackArray.GetArrayLength() == 0) return null;

                // Urutkan tracks berdasarkan kecocokan durasi & judul agar lirik yang diambil sinkron dengan lagu yang sedang diputar
                var rankedTracks = new List<(JsonElement Track, double Score)>();
                foreach (var track in trackArray.EnumerateArray())
                {
                    double trackScore = 1000.0;
                    double trackDuration = track.TryGetProperty("duration", out var durProp) && durProp.TryGetDouble(out double d) ? d : 0;
                    if (duration.TotalSeconds > 10 && trackDuration > 0)
                    {
                        double diff = Math.Abs(trackDuration - duration.TotalSeconds);
                        if (diff <= 1.5) trackScore += 400;
                        else if (diff <= 3.0) trackScore += 250;
                        else if (diff <= 5.0) trackScore += 50;
                        else if (diff <= 10.0) trackScore -= (diff * 30);
                        else trackScore -= (diff * 60 + 500);
                    }
                    string tTitle = track.TryGetProperty("title", out var tt) ? tt.GetString() ?? "" : "";
                    if (string.Equals(tTitle.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        trackScore += 150;
                    }
                    rankedTracks.Add((track, trackScore));
                }
                rankedTracks.Sort((a, b) => b.Score.CompareTo(a.Score));

                int maxChecks = Math.Min(3, rankedTracks.Count);
                for (int i = 0; i < maxChecks; i++)
                {
                    var track = rankedTracks[i].Track;
                    if (!track.TryGetProperty("id", out var idProp)) continue;
                    string? trackId = idProp.GetString();
                    if (string.IsNullOrWhiteSpace(trackId)) continue;

                    string trackTitle = track.TryGetProperty("title", out var tProp) ? tProp.GetString() ?? title : title;
                    string trackArtist = artist;
                    if (track.TryGetProperty("artists", out var artElem) && artElem.ValueKind == JsonValueKind.Array && artElem.GetArrayLength() > 0)
                    {
                        var artistList = new List<string>();
                        foreach (var a in artElem.EnumerateArray())
                        {
                            if (a.GetString() is { } str && !string.IsNullOrWhiteSpace(str))
                                artistList.Add(str);
                        }
                        if (artistList.Count > 0)
                        {
                            trackArtist = string.Join(", ", artistList);
                        }
                    }
                    string? trackAlbum = track.TryGetProperty("album", out var alProp) ? alProp.GetString() : null;
                    double trackDuration = track.TryGetProperty("duration", out var durProp) ? durProp.GetDouble() : (duration.TotalSeconds > 0 ? duration.TotalSeconds : 0);

                    string lyricsUrl = $"https://api.spicylyrics.org/v1/lyrics/{Uri.EscapeDataString(trackId)}";
                    using var lyricsReq = new HttpRequestMessage(HttpMethod.Get, lyricsUrl);
                    lyricsReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
                    using var lyricsRes = await _httpClient.SendAsync(lyricsReq, ct);
                    if (!lyricsRes.IsSuccessStatusCode) continue;

                    var lyricsJson = await lyricsRes.Content.ReadAsStringAsync(ct);
                    using var lDoc = JsonDocument.Parse(lyricsJson);
                    if (!lDoc.RootElement.TryGetProperty("Body", out var lBody) || lBody.ValueKind != JsonValueKind.Object) continue;

                    string? lyricsType = lBody.TryGetProperty("Type", out var typeProp) ? typeProp.GetString() : null;
                    if (!lBody.TryGetProperty("Content", out var contentArray) || contentArray.ValueKind != JsonValueKind.Array) continue;

                    var lines = new List<LyricsLine>();
                    bool isSyllable = string.Equals(lyricsType, "Syllable", StringComparison.OrdinalIgnoreCase);

                    static (string Text, List<SyllableItem> Syllables, TimeSpan Start, TimeSpan End) ParseSpicySyllables(JsonElement vocalNode)
                    {
                        var syls = new List<SyllableItem>();
                        var sb = new StringBuilder();
                        if (vocalNode.TryGetProperty("Syllables", out var sylArray) && sylArray.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var sylElem in sylArray.EnumerateArray())
                            {
                                string text = sylElem.TryGetProperty("Text", out var t) ? t.GetString() ?? "" : "";
                                double startSec = sylElem.TryGetProperty("StartTime", out var s) ? s.GetDouble() : 0;
                                double endSec = sylElem.TryGetProperty("EndTime", out var e) ? e.GetDouble() : startSec;
                                bool isPartOfWord = (sylElem.TryGetProperty("IsPartOfWord", out var ip) && ip.GetBoolean())
                                    || (sylElem.TryGetProperty("PartOfWord", out var p) && p.GetBoolean());

                                int startIdx = sb.Length;
                                int len = text.Length;
                                sb.Append(text);

                                syls.Add(new SyllableItem
                                {
                                    Text = text,
                                    StartTime = TimeSpan.FromSeconds(startSec),
                                    EndTime = TimeSpan.FromSeconds(endSec),
                                    CharStartIndex = startIdx,
                                    CharLength = len
                                });

                                if (!isPartOfWord)
                                {
                                    sb.Append(' ');
                                }
                            }
                        }

                        string raw = sb.ToString();
                        int leadingSpaces = 0;
                        while (leadingSpaces < raw.Length && char.IsWhiteSpace(raw[leadingSpaces]))
                        {
                            leadingSpaces++;
                        }
                        if (leadingSpaces > 0)
                        {
                            foreach (var syl in syls)
                            {
                                syl.CharStartIndex = Math.Max(0, syl.CharStartIndex - leadingSpaces);
                            }
                        }

                        string trimmed = raw.Trim();
                        TimeSpan vStart = vocalNode.TryGetProperty("StartTime", out var vs)
                            ? TimeSpan.FromSeconds(vs.GetDouble())
                            : (syls.Count > 0 ? syls[0].StartTime : TimeSpan.Zero);
                        TimeSpan vEnd = vocalNode.TryGetProperty("EndTime", out var ve)
                            ? TimeSpan.FromSeconds(ve.GetDouble())
                            : (syls.Count > 0 ? syls[^1].EndTime : vStart);

                        return (trimmed, syls, vStart, vEnd);
                    }

                    foreach (var lineElem in contentArray.EnumerateArray())
                    {
                        bool hasLead = lineElem.TryGetProperty("Lead", out var lead);
                        bool hasBg = lineElem.TryGetProperty("Background", out var bgProp);

                        if (isSyllable && (hasLead || lineElem.TryGetProperty("Syllables", out _)))
                        {
                            JsonElement vocalTarget = hasLead ? lead : lineElem;
                            var (leadText, leadSyls, lineStart, lineEnd) = ParseSpicySyllables(vocalTarget);

                            string bgText = string.Empty;
                            var bgSyls = new List<SyllableItem>();
                            if (hasBg)
                            {
                                var bgNodes = new List<JsonElement>();
                                if (bgProp.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (var item in bgProp.EnumerateArray())
                                    {
                                        if (item.ValueKind == JsonValueKind.Object) bgNodes.Add(item);
                                    }
                                }
                                else if (bgProp.ValueKind == JsonValueKind.Object)
                                {
                                    bgNodes.Add(bgProp);
                                }

                                var sbCombinedBg = new StringBuilder();
                                foreach (var bgTarget in bgNodes)
                                {
                                    var parsedBg = ParseSpicySyllables(bgTarget);
                                    string segText = parsedBg.Text;
                                    var segSyls = parsedBg.Syllables;
                                    StripOuterParensAndRealign(ref segText, segSyls);
                                    if (string.IsNullOrWhiteSpace(segText)) continue;

                                    if (sbCombinedBg.Length > 0)
                                    {
                                        sbCombinedBg.Append(' ');
                                    }
                                    int offset = sbCombinedBg.Length;
                                    sbCombinedBg.Append(segText);
                                    foreach (var s in segSyls)
                                    {
                                        s.CharStartIndex += offset;
                                        bgSyls.Add(s);
                                    }
                                    if (parsedBg.End > lineEnd) lineEnd = parsedBg.End;
                                }
                                bgText = sbCombinedBg.ToString().Trim();
                            }

                            if (string.IsNullOrWhiteSpace(leadText) && !string.IsNullOrWhiteSpace(bgText))
                            {
                                leadText = bgText;
                                leadSyls = bgSyls;
                                bgText = string.Empty;
                                bgSyls = new List<SyllableItem>();
                            }

                            if (string.IsNullOrWhiteSpace(leadText) || leadSyls.Count == 0) continue;

                            lines.Add(new LyricsLine(lineStart, leadText)
                            {
                                EndTime = lineEnd,
                                Syllables = leadSyls,
                                BackgroundText = bgText,
                                BackgroundSyllables = bgSyls
                            });
                        }
                        else if (isSyllable && hasBg)
                        {
                            JsonElement bgTarget = bgProp.ValueKind == JsonValueKind.Array && bgProp.GetArrayLength() > 0
                                ? bgProp[0]
                                : bgProp;
                            if (bgTarget.ValueKind == JsonValueKind.Object)
                            {
                                var parsedBg = ParseSpicySyllables(bgTarget);
                                if (!string.IsNullOrWhiteSpace(parsedBg.Text) && parsedBg.Syllables.Count > 0)
                                {
                                    lines.Add(new LyricsLine(parsedBg.Start, parsedBg.Text)
                                    {
                                        EndTime = parsedBg.End,
                                        Syllables = parsedBg.Syllables
                                    });
                                }
                            }
                        }
                        else
                        {
                            string text = lineElem.TryGetProperty("Text", out var lt) ? lt.GetString() ?? "" : "";
                            double startSec = lineElem.TryGetProperty("StartTime", out var lst) ? lst.GetDouble() : 0;
                            double endSec = lineElem.TryGetProperty("EndTime", out var let) ? let.GetDouble() : startSec;
                            if (!string.IsNullOrWhiteSpace(text))
                            {
                                lines.Add(new LyricsLine(TimeSpan.FromSeconds(startSec), text.Trim())
                                {
                                    EndTime = TimeSpan.FromSeconds(endSec)
                                });
                            }
                        }
                    }

                    if (lines.Count == 0) continue;

                    lines.Sort((a, b) => a.Time.CompareTo(b.Time));
                    bool hasSyllables = lines.Any(l => l.HasSyllables);

                    var lyricsResult = new LyricsResult
                    {
                        Found = true,
                        IsSynced = true,
                        IsSyllableSynced = hasSyllables,
                        Provider = "SpicyLyrics",
                        Lines = lines,
                        PlainLyrics = string.Join("\n", lines.Select(l => l.Text))
                    };

                    int numericId = Math.Abs(trackId.GetHashCode());
                    if (numericId == 0) numericId = 99990001;

                    return new LyricsCandidate
                    {
                        Id = numericId,
                        TrackName = trackTitle,
                        ArtistName = trackArtist,
                        AlbumName = !string.IsNullOrWhiteSpace(trackAlbum) ? trackAlbum : "Spicy Lyrics",
                        Duration = trackDuration > 0 ? trackDuration : (duration.TotalSeconds > 0 ? duration.TotalSeconds : null),
                        Provider = "SpicyLyrics",
                        IsInstrumental = false,
                        IsSynced = true,
                        IsSyllableSynced = hasSyllables,
                        Score = (hasSyllables ? 2100.0 : 1100.0) + (duration.TotalSeconds > 10 && trackDuration > 0 ? (Math.Abs(trackDuration - duration.TotalSeconds) <= 1.5 ? 400 : (Math.Abs(trackDuration - duration.TotalSeconds) <= 3.0 ? 250 : (Math.Abs(trackDuration - duration.TotalSeconds) <= 5.0 ? 50 : -(Math.Abs(trackDuration - duration.TotalSeconds) * 40)))) : 0),
                        Result = lyricsResult
                    };
                }

                return null;
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to query official Spicy Lyrics API for '{Title}'", title);
                return null;
            }
        }

        private static async Task<LyricsCandidate?> QueryLyricsPlusAsync(string title, string artist, TimeSpan duration, CancellationToken ct)
        {
            string[] baseUrls =
            {
                "https://lyricsplus.binimum.org",
                "https://lyricsplus.prjktla.workers.dev"
            };

            string query = $"title={Uri.EscapeDataString(title)}&artist={Uri.EscapeDataString(artist)}&source=apple,lyricsplus,musixmatch";
            if (duration.TotalSeconds > 10)
            {
                query += $"&duration={Math.Round(duration.TotalSeconds)}";
            }

            foreach (var baseUrl in baseUrls)
            {
                try
                {
                    ct.ThrowIfCancellationRequested();
                    string url = $"{baseUrl}/v2/lyrics/get?{query}";
                    using var res = await _httpClient.GetAsync(url, ct);
                    if (!res.IsSuccessStatusCode) continue;

                    string jsonStr = await res.Content.ReadAsStringAsync(ct);
                    if (string.IsNullOrWhiteSpace(jsonStr)) continue;

                    using var doc = JsonDocument.Parse(jsonStr);
                    if (!doc.RootElement.TryGetProperty("lyrics", out var lyricsArr) || lyricsArr.ValueKind != JsonValueKind.Array || lyricsArr.GetArrayLength() == 0)
                        continue;

                    string lyricType = doc.RootElement.TryGetProperty("type", out var tp) ? tp.GetString() ?? "" : "";
                    string sourceName = "LyricsPlus";
                    if (doc.RootElement.TryGetProperty("metadata", out var meta) && meta.TryGetProperty("source", out var srcProp))
                    {
                        string? srcVal = srcProp.GetString();
                        if (!string.IsNullOrWhiteSpace(srcVal))
                            sourceName = string.Equals(srcVal, "Apple", StringComparison.OrdinalIgnoreCase) ? "AppleMusic" : srcVal;
                    }

                    var lines = new List<LyricsLine>();
                    foreach (var lineElem in lyricsArr.EnumerateArray())
                    {
                        double timeMs = lineElem.TryGetProperty("time", out var tProp) && tProp.TryGetDouble(out double tm) ? tm : 0;
                        double durMs = lineElem.TryGetProperty("duration", out var dProp) && dProp.TryGetDouble(out double dm) ? dm : 0;
                        string rawLineText = lineElem.TryGetProperty("text", out var txProp) ? txProp.GetString() ?? "" : "";

                        var sbLead = new StringBuilder();
                        var sbBg = new StringBuilder();
                        var leadSyls = new List<SyllableItem>();
                        var bgSyls = new List<SyllableItem>();

                        if (lineElem.TryGetProperty("syllabus", out var sylArr) && sylArr.ValueKind == JsonValueKind.Array && sylArr.GetArrayLength() > 0)
                        {
                            foreach (var syl in sylArr.EnumerateArray())
                            {
                                string sText = syl.TryGetProperty("text", out var stProp) ? stProp.GetString() ?? "" : "";
                                double sTimeMs = syl.TryGetProperty("time", out var stTm) && stTm.TryGetDouble(out double stm) ? stm : timeMs;
                                double sDurMs = syl.TryGetProperty("duration", out var stDu) && stDu.TryGetDouble(out double sdm) ? sdm : 0;
                                bool isBg = syl.TryGetProperty("isBackground", out var bgFlag) && bgFlag.ValueKind == JsonValueKind.True;

                                var targetSb = isBg ? sbBg : sbLead;
                                var targetList = isBg ? bgSyls : leadSyls;

                                string appendText = sText;
                                if (targetSb.Length > 0 && char.IsWhiteSpace(targetSb[^1]) && appendText.StartsWith(' '))
                                    appendText = appendText.TrimStart(' ');

                                int leadingInSyl = appendText.Length - appendText.TrimStart().Length;
                                int startIdx = targetSb.Length + leadingInSyl;
                                targetSb.Append(appendText);

                                string trimmedSyl = appendText.Trim();
                                if (!string.IsNullOrEmpty(trimmedSyl))
                                {
                                    targetList.Add(new SyllableItem
                                    {
                                        Text = trimmedSyl,
                                        StartTime = TimeSpan.FromMilliseconds(sTimeMs),
                                        EndTime = TimeSpan.FromMilliseconds(sTimeMs + Math.Max(50, sDurMs)),
                                        CharStartIndex = startIdx,
                                        CharLength = trimmedSyl.Length
                                    });
                                }
                            }
                        }

                        string leadText = rawLineText.Trim();
                        if (sbLead.Length > 0)
                        {
                            NormalizeSyllableOffsets(sbLead.ToString(), leadSyls, out leadText);
                        }
                        NormalizeSyllableOffsets(sbBg.ToString(), bgSyls, out string bgText);
                        StripOuterParensAndRealign(ref bgText, bgSyls);

                        if (string.IsNullOrWhiteSpace(leadText) && !string.IsNullOrWhiteSpace(bgText))
                        {
                            leadText = bgText;
                            leadSyls = bgSyls;
                            bgText = string.Empty;
                            bgSyls = new List<SyllableItem>();
                        }

                        if (string.IsNullOrWhiteSpace(leadText)) continue;

                        TimeSpan lStart = leadSyls.Count > 0 ? leadSyls[0].StartTime : TimeSpan.FromMilliseconds(timeMs);
                        TimeSpan lEnd = durMs > 0 ? TimeSpan.FromMilliseconds(timeMs + durMs) : (leadSyls.Count > 0 ? leadSyls[^1].EndTime : lStart);

                        lines.Add(new LyricsLine(lStart, leadText)
                        {
                            EndTime = lEnd,
                            Syllables = leadSyls,
                            BackgroundText = bgText,
                            BackgroundSyllables = bgSyls
                        });
                    }

                    if (lines.Count == 0) continue;

                    lines.Sort((a, b) => a.Time.CompareTo(b.Time));
                    bool hasSyllables = lines.Any(l => l.HasSyllables);
                    bool hasBgVocals = lines.Any(l => l.HasBackgroundText);

                    Log.Information("Loaded {Source} lyrics via LyricsPlus for '{Title}' (Lines: {Count}, Syllables: {Syl}, BgLines: {BgCount})",
                        sourceName, title, lines.Count, hasSyllables, lines.Count(l => l.HasBackgroundText));

                    return new LyricsCandidate
                    {
                        Id = 77770001,
                        TrackName = title,
                        ArtistName = artist,
                        AlbumName = hasBgVocals ? $"{sourceName} · Bg Vocals" : sourceName,
                        Duration = duration.TotalSeconds > 0 ? duration.TotalSeconds : null,
                        Provider = sourceName,
                        IsInstrumental = false,
                        IsSynced = true,
                        IsSyllableSynced = hasSyllables,
                        Score = hasSyllables ? 2040.0 : 1040.0,
                        Result = new LyricsResult
                        {
                            Found = true,
                            IsSynced = true,
                            IsSyllableSynced = hasSyllables,
                            Provider = sourceName,
                            Lines = lines,
                            PlainLyrics = string.Join("\n", lines.Select(l => l.Text))
                        }
                    };
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Log.Debug(ex, "LyricsPlus query failed on {BaseUrl} for '{Title}'", baseUrl, title);
                }
            }

            return null;
        }
    }
}