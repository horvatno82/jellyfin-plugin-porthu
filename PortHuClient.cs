using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using HtmlAgilityPack;

namespace Jellyfin.Plugin.PortHu;

public sealed class PortHuMovie
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public int? Year { get; set; }
    public string Overview { get; set; } = "";
    public string PosterUrl { get; set; } = "";
    public string PageUrl { get; set; } = "";
    public string Genre { get; set; } = "";
    public int? RuntimeMinutes { get; set; }
    public double? Rating { get; set; }
    public List<string> Actors { get; set; } = new();
    public List<string> Directors { get; set; } = new();
}

public sealed class PortHuClient
{
    private static readonly Uri BaseUri = new("https://port.hu/");
    private readonly HttpClient _http;

    public PortHuClient(IHttpClientFactory factory)
    {
        _http = factory.CreateClient();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 Jellyfin-PortHu/0.1");
    }

    private static Uri CheckUrl(Uri uri)
    {
        if (uri.Scheme != Uri.UriSchemeHttps ||
            !uri.Host.Equals("port.hu", StringComparison.OrdinalIgnoreCase) ||
            !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo))
            throw new HttpRequestException("Unexpected Port.hu destination.");
        return uri;
    }

    private async Task<string> DownloadAsync(Uri uri, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(20));
        uri = CheckUrl(uri);

        for (int attempt = 0; attempt < 6; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await _http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, cts.Token);

            if (response.StatusCode is HttpStatusCode.MovedPermanently or
                HttpStatusCode.Redirect or HttpStatusCode.RedirectMethod or
                HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                var location = response.Headers.Location ??
                    throw new HttpRequestException("Redirect has no Location header.");
                var next = location.IsAbsoluteUri ? location : new Uri(uri, location);
                if (next.Scheme == Uri.UriSchemeHttp &&
                    next.Host.Equals("port.hu", StringComparison.OrdinalIgnoreCase) &&
                    next.IsDefaultPort && string.IsNullOrEmpty(next.UserInfo))
                    next = new UriBuilder(next) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
                uri = CheckUrl(next);
                continue;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(cts.Token);
        }
        throw new HttpRequestException("Port.hu redirect limit exceeded.");
    }

    public async Task<List<PortHuMovie>> SearchAsync(string title, CancellationToken token)
    {
        var results = new List<PortHuMovie>();
        if (string.IsNullOrWhiteSpace(title)) return results;
        var html = await DownloadAsync(new Uri(BaseUri,
            "kereso?type=all&q=" + Uri.EscapeDataString(title)), token);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var articles = doc.DocumentNode.SelectNodes(
            "//section[contains(concat(' ',normalize-space(@class),' '),' search-landing ')]//article[@data-category='movie']");
        if (articles is null) return results;
        var seen = new HashSet<string>();
        foreach (var article in articles)
        {
            var link = article.SelectSingleNode(
                ".//a[contains(concat(' ',normalize-space(@class),' '),' title ')]");
            if (link is null) continue;
            var href = link.GetAttributeValue("href", "");
            var match = Regex.Match(href, @"/movie-([1-9]\d*)(?:[?#]|$)");
            if (!match.Success || !seen.Add(match.Groups[1].Value)) continue;
            if (!Uri.TryCreate(BaseUri, href, out var page)) continue;
            try { CheckUrl(page); }
            catch (HttpRequestException) { continue; }
            var summary = Clean(article.SelectSingleNode(".//label[contains(@class,'summary')]")?.InnerText ?? "");
            var year = Regex.Match(summary, @"\b(18|19|20)\d{2}\b");
            var image = article.SelectSingleNode(".//a[contains(@class,'thumbnail-image')]//img");
            results.Add(new PortHuMovie
            {
                Id = match.Groups[1].Value,
                Title = Clean(link.InnerText),
                Year = year.Success ? int.Parse(year.Value) : null,
                Overview = Clean(article.SelectSingleNode(".//p[contains(@class,'description')]")?.InnerText ?? ""),
                PosterUrl = image?.GetAttributeValue("src", "") ?? "",
                PageUrl = page.AbsoluteUri
            });
        }
        return results;
    }

    public async Task<PortHuMovie?> GetMovieAsync(string id, CancellationToken token,
        string? pageUrl = null)
    {
        if (!Regex.IsMatch(id, @"^[1-9]\d*$")) return null;
        Uri uri;
        if (!string.IsNullOrWhiteSpace(pageUrl))
        {
            uri = CheckUrl(new Uri(pageUrl, UriKind.Absolute));
            if (!Regex.IsMatch(uri.AbsolutePath, @"/movie-" + Regex.Escape(id) + @"$"))
                throw new ArgumentException("Movie page does not match the requested ID.");
        }
        else
        {
            // The jump endpoint returns an HTTPS-to-HTTP redirect. DownloadAsync
            // validates the Port.hu host and upgrades that redirect to HTTPS.
            uri = new Uri(BaseUri, "jump/movie-" + id);
        }

        var html = await DownloadAsync(uri, token);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var scripts = doc.DocumentNode.SelectNodes("//script[@type='application/ld+json']");
        if (scripts is null) return null;
        foreach (var script in scripts)
        {
            try
            {
                using var json = JsonDocument.Parse(HtmlEntity.DeEntitize(script.InnerText));
                foreach (var obj in MovieObjects(json.RootElement))
                {
                    var movie = new PortHuMovie
                    {
                        Id = id,
                        PageUrl = uri.AbsoluteUri,
                        Title = StringValue(obj, "name"),
                        Overview = StringValue(obj, "description"),
                        Genre = StringValue(obj, "genre"),
                        Actors = People(obj, "actor"),
                        Directors = People(obj, "director"),
                        RuntimeMinutes = Runtime(StringValue(obj, "duration")),
                        Rating = Rating(obj)
                    };
                    if (obj.TryGetProperty("image", out var image))
                        movie.PosterUrl = image.ValueKind == JsonValueKind.String
                            ? image.GetString() ?? ""
                            : StringValue(image, "url");
                    var date = Regex.Match(StringValue(obj, "datePublished"), @"^(18|19|20)\d{2}");
                    if (date.Success) movie.Year = int.Parse(date.Value);
                    return movie;
                }
            }
            catch (JsonException) { /* Ignore malformed structured data. */ }
        }
        return null;
    }

    private static IEnumerable<JsonElement> MovieObjects(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var obj in root.EnumerateArray())
                foreach (var movie in MovieObjects(obj)) yield return movie;
            yield break;
        }
        if (root.ValueKind != JsonValueKind.Object) yield break;
        if (root.TryGetProperty("@type", out var type) &&
            (type.ValueKind == JsonValueKind.String && type.GetString() == "Movie" ||
             type.ValueKind == JsonValueKind.Array && type.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == "Movie")))
            yield return root;
        if (root.TryGetProperty("@graph", out var graph))
            foreach (var movie in MovieObjects(graph)) yield return movie;
    }

    private static string StringValue(JsonElement obj, string key)
    {
        if (obj.ValueKind != JsonValueKind.Object ||
            !obj.TryGetProperty(key, out var value) ||
            value.ValueKind != JsonValueKind.String) return "";
        return value.GetString() ?? "";
    }

    private static List<string> People(JsonElement obj, string key)
    {
        var names = new List<string>();
        if (!obj.TryGetProperty(key, out var value)) return names;
        if (value.ValueKind == JsonValueKind.Object)
        {
            var name = StringValue(value, "name");
            if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var person in value.EnumerateArray())
            {
                var name = StringValue(person, "name");
                if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
            }
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static int? Runtime(string value)
    {
        var match = Regex.Match(value, @"^PT(?:(\d+)H)?(?:(\d+)M)?$");
        if (!match.Success || (!match.Groups[1].Success && !match.Groups[2].Success)) return null;
        var hours = match.Groups[1].Success ? int.Parse(match.Groups[1].Value) : 0;
        var minutes = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 0;
        return hours * 60 + minutes;
    }

    private static double? Rating(JsonElement obj)
    {
        if (!obj.TryGetProperty("aggregateRating", out var rating) ||
            rating.ValueKind != JsonValueKind.Object ||
            !rating.TryGetProperty("ratingValue", out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)) return number;
        if (value.ValueKind == JsonValueKind.String &&
            double.TryParse(value.GetString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var parsed)) return parsed;
        return null;
    }

    private static string Clean(string value) =>
        Regex.Replace(HtmlEntity.DeEntitize(value), @"\s+", " ").Trim();
}
