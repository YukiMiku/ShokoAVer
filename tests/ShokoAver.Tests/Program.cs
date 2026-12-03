using System.Net;
using System.Text;
using ShokoAver.Core;
using ShokoAver.Jav;

if(args.Contains("--people-live"))return await PeopleChecks.LiveAsync();
var tests = new (string Name, Func<Task> Run)[]
{
    ("TMDB artwork queues distinct provider IDs for both identity directions without forcing downloads", async()=>{
        var series=System.Text.Json.JsonSerializer.SerializeToElement(new{IdentitySource=1,IdentityProviderID=37851,IDs=new{TMDB=new{Show=new[]{37851,123,123}}}});
        Check(TmdbArtwork.ShowIds(series).SequenceEqual(new[]{37851,123}));
        var auxiliary=System.Text.Json.JsonSerializer.SerializeToElement(new{IdentitySource=0,IdentityProviderID=7518,IDs=new{TMDB=new{Show=new[]{37851}}}});
        Check(TmdbArtwork.ShowIds(auxiliary).SequenceEqual(new[]{37851}));
        var h=new ScriptedHandler(HttpStatusCode.NoContent,HttpStatusCode.NoContent);
        var cache=Path.Combine(Path.GetTempPath(),"ShokoAver-Artwork-"+Guid.NewGuid().ToString("N"));
        try{using var c=new ShokoClient("http://localhost/api/v3.0/","test",cache,h);await TmdbArtwork.QueueAsync(c,[37851,123,123,0],default);
            Check(h.Requests.SequenceEqual(new[]{"POST /api/v3.0/Tmdb/Show/37851/Action/DownloadImages","POST /api/v3.0/Tmdb/Show/123/Action/DownloadImages"}));
            Check(h.Bodies.All(b=>b.Contains("\"Immediate\":false",StringComparison.OrdinalIgnoreCase)&&b.Contains("\"Force\":false",StringComparison.OrdinalIgnoreCase)));
        }finally{if(Directory.Exists(cache))Directory.Delete(cache,true);}
    }),
    ("Kodi TMDB merge exports all AniDB parts using episode parent and flattened numbers", KodiMergeChecks.Run),
    ("Actress database parser keeps Japanese names, deduplicates and rejects external profiles",()=>{
        var rows=PersonSourcesClient.ParseHtml("AV女優DB","<a href='/actress/123'><img alt='日本語の名前' src='http://pics.dmm.co.jp/mono/actjpgs/test.jpg'></a><a href='/actress/123'><img alt='duplicate'></a><a href='https://example.com/actress/456'><img alt='wrong'></a><a href='/actress'><img alt='index'></a>");
        Check(rows.Length==1&&rows[0].Name=="日本語の名前"&&rows[0].Url=="https://actress-db.net/actress/123"&&rows[0].Image.StartsWith("https://pics.dmm.co.jp/"));return Task.CompletedTask;
    }),
    ("Person portrait rejects untrusted hosts before network access",async()=>{
        using var client=new PersonSourcesClient();try{await client.PortraitAsync(new("test","http://127.0.0.1/private","test","https://actress-db.net"),CancellationToken.None);throw new Exception("accepted unsafe portrait");}catch(InvalidOperationException){}
    }),
    ("Identity failures classify missing metadata without leaking server response",()=>{
        Check(ShokoIdentityClient.IdentityFailure("The AniDB anime 123 is not in the local database yet.").Contains("尚未下载"));
        Check(ShokoIdentityClient.IdentityFailure("unknown failure secret-example-value").Contains("不等同于"));
        Check(!ShokoIdentityClient.IdentityFailure("unknown failure secret-example-value").Contains("secret-example-value"));return Task.CompletedTask;
    }),
    ("AniDB metadata download disables automatic series creation and verifies persistence",async()=>{
        var h=new ScriptedHandler(HttpStatusCode.NotFound,HttpStatusCode.OK,HttpStatusCode.OK);using var c=new ShokoIdentityClient(new Uri("http://localhost/api/v3.0/"),"test",h);await c.EnsureAniDbAnimeAsync(16166,CancellationToken.None);Check(h.Requests.Count==3);Check(h.Queries[1].Contains("createSeriesEntry=false"));
    }),
    ("Queued AniDB refresh without metadata stops before identity confirmation",async()=>{
        var h=new ScriptedHandler(HttpStatusCode.NotFound,HttpStatusCode.OK,HttpStatusCode.NotFound);using var c=new ShokoIdentityClient(new Uri("http://localhost/api/v3.0/"),"test",h);try{await c.EnsureAniDbAnimeAsync(16166,CancellationToken.None);throw new Exception("accepted missing metadata");}catch(ShokoApiException){Check(h.Requests.Count==3);}Check(h.Requests.All(r=>!r.Contains("Identity")));
    }),
    ("Missing TMDB is downloaded and verified before AniDB identity is locked",async()=>{
        var handler=new ScriptedHandler(HttpStatusCode.NotFound,HttpStatusCode.OK,HttpStatusCode.OK,HttpStatusCode.OK);
        using var client=new ShokoIdentityClient(new Uri("http://127.0.0.1:18115/api/v3.0/"),"test-token",handler);
        await client.ConfirmAniDbAsync(1,2430,19836,CancellationToken.None);
        Check(string.Join('|',handler.Requests)=="GET /api/v3.0/Tmdb/Show/19836|POST /api/v3.0/Tmdb/Show/19836/Action/Refresh|GET /api/v3.0/Tmdb/Show/19836|POST /api/v3.0/ImportFolder/1/Identity/AniDB");
        Check(handler.Bodies[1].Contains("\"Immediate\":true",StringComparison.OrdinalIgnoreCase));
        Check(handler.Bodies[3].Contains("19836"));
    }),
    ("Failed TMDB download never confirms identity",async()=>{
        var handler=new ScriptedHandler(HttpStatusCode.NotFound,HttpStatusCode.BadGateway);
        using var client=new ShokoIdentityClient(new Uri("http://localhost:18115/api/v3.0/"),"test-token",handler);
        try{await client.ConfirmAniDbAsync(1,2430,19836,CancellationToken.None);throw new Exception("expected failure");}
        catch(ShokoApiException e){Check(e.Code=="tmdb_metadata_download_failed");}
        Check(handler.Requests.Count==2);
    }),
    ("Refresh HTTP 200 without persisted TMDB metadata never confirms identity",async()=>{
        var handler=new ScriptedHandler(HttpStatusCode.NotFound,HttpStatusCode.OK,HttpStatusCode.NotFound);
        using var client=new ShokoIdentityClient(new Uri("http://localhost:18115/api/v3.0/"),"test-token",handler);
        try{await client.ConfirmAniDbAsync(1,2430,19836,CancellationToken.None);throw new Exception("expected failure");}
        catch(ShokoApiException e){Check(e.Code=="tmdb_metadata_not_available");}
        Check(handler.Requests.Count==3);
    }),
    ("Unauthorized lookup does not attempt refresh or confirmation",async()=>{
        var handler=new ScriptedHandler(HttpStatusCode.Unauthorized);
        using var client=new ShokoIdentityClient(new Uri("http://localhost:18115/api/v3.0/"),"test-token",handler);
        try{await client.ConfirmAniDbAsync(1,2430,19836,CancellationToken.None);throw new Exception("expected failure");}
        catch(ShokoApiException e){Check(e.Status==401);}
        Check(handler.Requests.Count==1);
    }),
    ("Plain HTTP remote endpoint is rejected",()=>{
        try{using var c=new ShokoIdentityClient(new Uri("http://example.com/api/v3.0/"),"test-token");throw new Exception("accepted remote HTTP");}
        catch(ArgumentException){}return Task.CompletedTask;
    }),
    ("Credentials in endpoint URL are rejected",()=>{
        try{using var c=new ShokoIdentityClient(new Uri("https://name:password@example.com/"),"test-token");throw new Exception("accepted URL credentials");}
        catch(ArgumentException){}return Task.CompletedTask;
    }),
    ("Invalid IDs fail before any network request",async()=>{
        var handler=new ScriptedHandler();using var c=new ShokoIdentityClient(new Uri("http://localhost/"),"test-token",handler);
        try{await c.ConfirmAniDbAsync(0,2430,19836,CancellationToken.None);throw new Exception("accepted invalid ID");}catch(ArgumentOutOfRangeException){}
        Check(handler.Requests.Count==0);
    }),
    ("Number normalization preserves identity across zero padding",()=>{
        Check(DmmSource.NormalizeNumber(" sone00205 ")=="SONE-205");
        Check(DmmSource.NormalizeNumber("ABP-1234")=="ABP-1234");return Task.CompletedTask;
    })
};
var failed = 0; foreach (var test in tests.Concat(LocalChecks.Cases)) { try { await test.Run(); Console.WriteLine("PASS " + test.Name); } catch (Exception e) { failed++; Console.WriteLine("FAIL " + test.Name + " (" + e.GetType().Name + ")"); } }
Console.WriteLine($"{tests.Length + LocalChecks.Cases.Length - failed}/{tests.Length + LocalChecks.Cases.Length} checks passed"); return failed == 0 ? 0 : 1;
static void Check(bool condition) { if (!condition) throw new Exception("assertion_failed"); }

sealed class ScriptedHandler(params HttpStatusCode[] statuses) : HttpMessageHandler
{
    public List<string> Queries {get;}=[];
    public List<string> Requests { get; } = [];
    public List<string> Bodies { get; } = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Queries.Add(request.RequestUri!.Query);Requests.Add(request.Method + " " + request.RequestUri!.AbsolutePath);
        Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct));
        if (!request.Headers.Contains("apikey")) throw new Exception("missing auth header");
        return new HttpResponseMessage(statuses[Requests.Count - 1]) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
    }
}
