using System.Net;
using System.Text.Json;
using ShokoAver.Core;

internal static class KodiMergeChecks
{
    public static async Task Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "ShokoAver-KodiMerge-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            foreach (var number in new[] { 1, 31, 55, 80, 81 }) File.WriteAllText(Path.Combine(root, number + ".mkv"), "unchanged media");
            var handler = new MergeHandler();
            using var client = new ShokoClient("http://localhost/api/v3.0/", "", Path.Combine(root, "cache"), handler);
            var service = new KodiService(client);
            var rows = await service.PlanExportAsync([root], 1, false, null, default);
            var valid = rows.Where(r => r.Status == "CREATE").OrderBy(r => r.Episode).ToArray();
            Require(valid.Select(r => r.Episode).SequenceEqual(new[] { 1, 31, 55 }));
            Require(valid.All(r => r.SeriesId == 90 && r.Title == "Merged show"));
            Require(handler.SeriesReads == 1 && rows.Single(r => r.FileName == "80.mkv").Status == "SKIP");
            Require(rows.Single(r => r.FileName == "81.mkv").Note.Contains("所属系列"));
            var result = await service.ApplyExportAsync(valid, false, false, null, default);
            Require(result.CreatedNfo == 4);
            foreach (var number in new[] { 1, 31, 55 })
            {
                var xml = Files.ReadXml(Path.Combine(root, number + ".nfo"));
                Require(xml.Root!.Element("episode")!.Value == number.ToString());
                Require(xml.Root.Element("title")!.Value == "Episode " + number);
                Require(File.ReadAllText(Path.Combine(root, number + ".mkv")) == "unchanged media");
            }
            Require(Files.ReadXml(Path.Combine(root, "tvshow.nfo")).Root!.Elements("uniqueid").Single(e => (string?)e.Attribute("default") == "true").Value == "37851");
        }
        finally { Directory.Delete(root, true); }
    }
    private static void Require(bool value) { if (!value) throw new Exception("Kodi merged identity regression"); }
    private sealed class MergeHandler : HttpMessageHandler
    {
        public int SeriesReads { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
            object response;
            if (path.Contains("/File/PathEndsWith/"))
            {
                var n = int.Parse(Path.GetFileNameWithoutExtension(path));
                var series = new { ID = n == 1 ? (int?)90 : n == 55 ? 777 : null };
                var episodes = new[] { new { ID = n == 80 ? (int?)null : n } };
                response = new[] { new { SeriesIDs = new[] { new { SeriesID = series, EpisodeIDs = episodes } } } };
            }
            else if (path.Contains("/Episode/"))
            {
                var n = int.Parse(path.Split('/').Last());
                Require(n > 0);
                response = new { IDs = new { ID = n, ParentSeries = n == 81 ? 0 : 90 }, Number = n, Name = "Episode " + n, Description = "Plot " + n };
            }
            else
            {
                Require(path.EndsWith("/Series/90"));
                SeriesReads++;
                response = new { IDs = new { ID = 90, AniDB = 7518 }, IdentitySource = 1, IdentityProviderID = 37851, Name = "Merged show" };
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(response)) });
        }
    }
}
