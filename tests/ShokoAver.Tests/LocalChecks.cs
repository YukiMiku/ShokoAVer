using System.Xml;
using Microsoft.Data.Sqlite;
using ShokoAver.Core;
using ShokoAver.Jav;

internal static class LocalChecks
{
    public static (string Name,Func<Task> Run)[] Cases=>[
        ("Detail backgrounds stay isolated per work and persist hide and reset",()=>{
            using var dir=new Fixture();var store=new DetailAppearanceStore(dir.Path);store.Import("anime:A:1",[1,2,3]);var custom=store.Read("anime:A:1");store.Save("anime:A:1",custom with{Strength=.7,Hidden=true});var reopened=new DetailAppearanceStore(dir.Path);Assert(reopened.Read("anime:A:1").Hidden&&reopened.Read("anime:A:1").Strength==.7&&reopened.Read("anime:B:1").Image is null&&reopened.Read("jav:A:1").Image is null);reopened.Reset("anime:A:1");Assert(reopened.Read("anime:A:1").Image is null&&!reopened.Read("anime:A:1").Hidden&&File.Exists(custom.Image));return Task.CompletedTask;
        }),
        ("Poster crop selects the right region and clamps dragging and zoom",()=>{
            using var bitmap=new SkiaSharp.SKBitmap(900,600);using(var canvas=new SkiaSharp.SKCanvas(bitmap)){canvas.Clear(SkiaSharp.SKColors.Orange);using var paint=new SkiaSharp.SKPaint{Color=SkiaSharp.SKColors.Blue};canvas.DrawRect(450,0,450,600,paint);}using var image=SkiaSharp.SKImage.FromBitmap(bitmap);using var encoded=image.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);var bytes=encoded.ToArray();var selection=new PosterCrop(900,600);selection.Align(1);using var cropped=SkiaSharp.SKBitmap.Decode(selection.Encode(bytes));Assert(cropped.GetPixel(cropped.Width/2,cropped.Height/2).Blue>240&&Math.Abs((double)cropped.Width/cropped.Height-PosterCrop.PosterAspect)<.003);selection.SetZoom(4);selection.MoveTo(9999,-9999);var p=selection.Pixels();Assert(p.X+p.Width<=900&&p.Y==0&&p.Height==150);return Task.CompletedTask;
        }),
        ("Poster synchronization preserves NFO fields, backs up originals and restores default",()=>{
            using var dir=new Fixture();var path=Path.Combine(dir.Path,"TEST-01.mp4");File.WriteAllText(path,"media");var nfo=Path.ChangeExtension(path,".nfo");File.WriteAllText(nfo,"<movie><title>My title</title><plot>My plot</plot><custom>keep</custom><thumb aspect='screenshot'>scene.jpg</thumb><thumb aspect='poster'>old.jpg</thumb></movie>");
            using var bitmap=new SkiaSharp.SKBitmap(16,24);bitmap.Erase(SkiaSharp.SKColors.Blue);using var image=SkiaSharp.SKImage.FromBitmap(bitmap);using var encoded=image.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);var bytes=encoded.ToArray();var poster=Path.Combine(dir.Path,"TEST-01-poster.jpg");File.WriteAllBytes(poster,bytes);var lib=new JavLibrary(Path.Combine(dir.Path,"library.db"));lib.Save(JavLibrary.Read(path));var saved=lib.SetPosterAndSync(path,bytes);var doc=Files.ReadXml(nfo);Assert(saved.HasCustomPoster&&doc.Root!.Element("title")!.Value=="My title"&&doc.Root.Element("plot")!.Value=="My plot"&&doc.Root.Element("custom")!.Value=="keep"&&doc.Root.Elements("thumb").Count()==2&&doc.Root.Element("poster")!.Value==Path.GetFileName(poster));Assert(Directory.GetFiles(dir.Path,"*.bak").Length==2&&File.ReadAllText(path)=="media");Assert(!lib.SetPosterAndSync(path,null).HasCustomPoster);
            File.WriteAllText(nfo,"broken XML");var before=File.ReadAllBytes(poster);try{lib.SetPosterAndSync(path,bytes);throw new Exception("invalid nfo accepted");}catch(System.Xml.XmlException){}Assert(File.ReadAllBytes(poster).SequenceEqual(before));return Task.CompletedTask;
        }),
        ("JAV custom poster survives rescan and artwork refresh, reset keeps original files",async()=>{
            using var dir=new Fixture();var path=Path.Combine(dir.Path,"TEST-01.mp4");File.WriteAllText(path,"unchanged media");var poster=Path.Combine(dir.Path,"TEST-01-poster.jpg");
            using var bitmap=new SkiaSharp.SKBitmap(8,8);bitmap.Erase(SkiaSharp.SKColors.SteelBlue);using var image=SkiaSharp.SKImage.FromBitmap(bitmap);using var encoded=image.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);var bytes=encoded.ToArray();File.WriteAllBytes(poster,bytes);
            var lib=new JavLibrary(Path.Combine(dir.Path,"library.db"));await lib.ScanAsync([dir.Path],null,default);var original=lib.All().Single();var custom=lib.SetCustomPoster(path,bytes);Assert(custom.HasCustomPoster&&custom.Poster!=poster&&File.Exists(custom.Poster));
            var art=new JavMovie("TEST-01","test","Test",[],"","",new Uri("https://example.com/cover.jpg"),"",[],null,"javbus"){Samples=["https://example.com/one.jpg","https://example.com/two.jpg"]};lib.RememberArtwork(path,art);await lib.ScanAsync([dir.Path],null,default);
            lib=new JavLibrary(Path.Combine(dir.Path,"library.db"));Assert(lib.All().Single().Poster==custom.Poster&&lib.ArtworkFor(lib.All().Single())!.Samples.Length==2);var reset=lib.SetCustomPoster(path,null);Assert(!reset.HasCustomPoster&&reset.Poster==original.Poster&&File.ReadAllBytes(poster).SequenceEqual(bytes)&&File.ReadAllText(path)=="unchanged media");
            lib.RemoveRecords([path]);await lib.ScanAsync([dir.Path],null,default);Assert(!lib.All().Single().HasCustomPoster&&lib.ArtworkFor(lib.All().Single()) is null);
        }),
        ("JAV NFO retains screenshot references and discovers local extra artwork",()=>{
            using var dir=new Fixture();var path=Path.Combine(dir.Path,"TEST-01.mp4");File.WriteAllText(path,"media");var movie=new JavMovie("TEST-01","test","Test",[],"","",null,"",[],null,"javbus"){Samples=["https://example.com/scene.jpg","https://example.com/scene.jpg"]};
            JavWriter.BuildNfo(movie,"{title}",null,null).Save(Path.ChangeExtension(path,".nfo"));var read=JavLibrary.Read(path);Assert(read.Metadata!.Samples.SequenceEqual(new[]{"https://example.com/scene.jpg"}));var extra=Path.Combine(dir.Path,"extrafanart");Directory.CreateDirectory(extra);File.WriteAllText(Path.Combine(extra,"scene.jpg"),"fixture");Assert(JavLibrary.LocalSamples(read).Length==1);return Task.CompletedTask;
        }),
        ("JAV manual title and plot survive rescans and metadata replacement without changing media",async()=>{
            using var dir=new Fixture();var path=Path.Combine(dir.Path,"TEST-01.mp4");File.WriteAllText(path,"media unchanged");var nfo=Path.ChangeExtension(path,".nfo");File.WriteAllText(nfo,"<movie><title>[TEST-01]Original</title><num>TEST-01</num><plot>Original plot</plot></movie>");
            var lib=new JavLibrary(Path.Combine(dir.Path,"library.db"));await lib.ScanAsync([dir.Path],null,default);var original=lib.All().Single();Assert(original.Title=="Original"&&!original.NeedsMatch);
            lib.SaveMetadata(path,original.Metadata! with{Title="Manual title",Description="My plot",Actors=["Actor"],Tags=["Custom"]});File.WriteAllText(nfo,"<movie><title>External change</title><num>TEST-01</num></movie>");await lib.ScanAsync([dir.Path],null,default);
            var edited=new JavLibrary(Path.Combine(dir.Path,"library.db")).All().Single();Assert(edited.Title=="Manual title"&&edited.Metadata!.Description=="My plot"&&edited.Actors=="Actor"&&File.ReadAllText(path)=="media unchanged");
            lib.Save(JavLibrary.Read(path));Assert(lib.All().Single().Title=="Manual title");lib.Backup(Path.Combine(dir.Path,"backup.db"));Assert(new JavLibrary(Path.Combine(dir.Path,"backup.db")).All().Single().Title=="Manual title");
            lib.RemoveRecords([path]);await lib.ScanAsync([dir.Path],null,default);Assert(lib.All().Single().Title=="External change");
        }),
        ("JAV scan queues missing or malformed metadata and keeps numbered titles separate",async()=>{
            using var dir=new Fixture();foreach(var n in new[]{"TEST-01","TEST-02","TEST-03"})File.WriteAllText(Path.Combine(dir.Path,n+".mp4"),"media");File.WriteAllText(Path.Combine(dir.Path,"TEST-02.nfo"),"broken xml");File.WriteAllText(Path.Combine(dir.Path,"TEST-03.nfo"),"<movie><title>[TEST-03] Title</title><num>TEST-03</num></movie>");
            var lib=new JavLibrary(Path.Combine(dir.Path,"library.db"));await lib.ScanAsync([dir.Path],null,default);Assert(lib.All().Count(m=>m.NeedsMatch)==2&&lib.All().Single(m=>!m.NeedsMatch).Title=="Title");Assert(JavLibrary.DisplayTitle("Story about TEST-03","TEST-03")=="Story about TEST-03");
        }),
        ("JAV cover request uses the source referer",()=>{
            var movie=new JavMovie("TEST-01","test","Title",[],"","",null,"",[],null,"javbus");Assert(JavWriter.CoverReferer(movie).Host=="www.javbus.com");Assert(JavWriter.CoverReferer(movie with{Source="jav321"}).Host=="www.jav321.com");return Task.CompletedTask;
        }),
        ("Matching file list omits orphan rows and preserves located offline files in numeric order",()=>{
            var files=System.Text.Json.JsonDocument.Parse("""[{"ID":1,"Locations":[]},{"ID":2,"Locations":[{}]},{"ID":3,"Locations":[{}, {"RelativePath":"Episode10.mkv"}]},{"ID":4,"Locations":[{"AbsolutePath":"Z:\\offline\\Episode2.mkv"}]}]""").RootElement.Rows();
            var rows=MatchFileList.Create(files);Assert(rows.Length==2&&rows[0].Id==4&&rows[1].Id==3&&rows.All(r=>r.Name.Length>0));return Task.CompletedTask;
        }),
        ("Deleting JAV records keeps media companions and unrelated entries",()=>{
            using var dir=new Fixture();var video=Path.Combine(dir.Path,"TEST-01.mp4");var other=Path.Combine(dir.Path,"TEST-02.mp4");File.WriteAllText(video,"video");File.WriteAllText(other,"other");File.WriteAllText(Path.ChangeExtension(video,".nfo"),"<movie><title>Test</title></movie>");var cover=Path.ChangeExtension(video,".jpg");File.WriteAllText(cover,"cover");var library=new JavLibrary(Path.Combine(dir.Path,"library.db"));library.Save(JavLibrary.Read(video));library.Save(JavLibrary.Read(other));Assert(library.RemoveRecords([video,video])==1);Assert(library.All().Single().Path==other&&File.ReadAllText(video)=="video"&&File.Exists(Path.ChangeExtension(video,".nfo"))&&File.ReadAllText(cover)=="cover");return Task.CompletedTask;
        }),
        ("Batch folders skip duplicate and overlapping paths before any API write",()=>{
            using var dir=new Fixture();var a=Path.Combine(dir.Path,"A");var b=Path.Combine(dir.Path,"B");var child=Path.Combine(a,"Child");Directory.CreateDirectory(child);Directory.CreateDirectory(b);
            var rows=FolderBatch.Plan([a,a+Path.DirectorySeparatorChar,child,b],[]);Assert(rows.Select(r=>r.Status).SequenceEqual(new[]{"ADD","SKIP","SKIP","ADD"}));
            Assert(FolderBatch.Plan([a,b,Path.Combine(dir.Path,"missing")],[a]).Select(r=>r.Status).SequenceEqual(new[]{"SKIP","ADD","ERROR"}));
            Assert(FolderBatch.Plan(["relative-path"],[]).Single().Status=="ERROR");return Task.CompletedTask;
        }),
        ("Edited SKIP can create manual NFO and CREATE can be skipped",async()=>{
            using var dir=new Fixture();var video=Path.Combine(dir.Path,"unknown.mp4");File.WriteAllText(video,"unchanged");var draft=KodiDraft.From(new KodiRow("SKIP",video,"","",0,0,0,"unmatched"),1);draft.Status="CREATE";draft.Title="Manual show";draft.Episode="3";draft.EpisodeTitle="Manual episode";draft.Description="User plot";
            using var client=new ShokoClient("http://127.0.0.1:1/","",Path.Combine(dir.Path,"cache"));await new KodiService(client).ApplyExportAsync([draft.Build(false)],false,false,null,default);
            var xml=Files.ReadXml(Path.ChangeExtension(video,".nfo"));Assert(xml.Root?.Element("episode")?.Value=="3"&&xml.Root.Element("plot")?.Value=="User plot"&&File.ReadAllText(video)=="unchanged");
            draft.Status="SKIP";draft.Target=Path.Combine(dir.Path,"skipped.nfo");await new KodiService(client).ApplyExportAsync([draft.Build(false)],true,false,null,default);Assert(!File.Exists(draft.Target));
        }),
        ("Kodi execution reports actual NFO writes, preserves edits and backs up overwrites",async()=>{
            using var dir=new Fixture();var video=Path.Combine(dir.Path,"test.mp4");File.WriteAllText(video,"original video");
            var draft=KodiDraft.From(new KodiRow("SKIP",video,"","",0,0,0,""),1);draft.Status="CREATE";draft.Title="Corrected title";draft.Episode="4";draft.Description="Corrected plot";
            using var client=new ShokoClient("http://127.0.0.1:1/","",Path.Combine(dir.Path,"cache"));var service=new KodiService(client);
            var first=await service.ApplyExportAsync([draft.Build(false)],false,false,null,default);
            Assert(first.CreatedNfo==2&&first.UpdatedNfo==0&&File.Exists(Path.Combine(dir.Path,"tvshow.nfo")));
            draft.Description="Second correction";
            var kept=await service.ApplyExportAsync([draft.Build(false)],false,false,null,default);
            Assert(kept.KeptNfo==2&&kept.CreatedNfo==0&&Files.ReadXml(Path.ChangeExtension(video,".nfo")).Root!.Element("plot")!.Value=="Corrected plot");
            var written=await service.ApplyExportAsync([draft.Build(false)],true,false,null,default);
            Assert(written.UpdatedNfo==2&&Files.ReadXml(Path.ChangeExtension(video,".nfo")).Root!.Element("plot")!.Value=="Second correction");
            Assert(Directory.GetFiles(dir.Path,"*.bak").Length==2&&File.ReadAllText(video)=="original video");
        }),
        ("UNCHANGED plus artwork and overwrite never rewrites NFO",async()=>{
            using var dir=new Fixture();var video=Path.Combine(dir.Path,"test.mp4");File.WriteAllText(video,"original");
            var nfo=Path.ChangeExtension(video,".nfo");File.WriteAllText(nfo,"keep original NFO");
            var draft=KodiDraft.From(new KodiRow("UNCHANGED",video,nfo,"Show",1,0,0,""),1);
            using var client=new ShokoClient("http://127.0.0.1:1/","",Path.Combine(dir.Path,"cache"));
            var result=await new KodiService(client).ApplyExportAsync([draft.Build(false)],true,true,null,default);
            Assert(result.CreatedNfo==0&&result.UpdatedNfo==0&&File.ReadAllText(nfo)=="keep original NFO"&&Directory.GetFiles(dir.Path,"*.bak").Length==0);
        }),
        ("AniDB identity preview shows all episodes and never invents sequential links",()=>{
            System.Text.Json.JsonElement J(object value)=>System.Text.Json.JsonSerializer.SerializeToElement(value);
            var ani=new[]{J(new{ID=1,EpisodeNumber=1,Type="Episode",Title="A"}),J(new{ID=2,EpisodeNumber=2,Type="Episode",Title="B"}),J(new{ID=3,EpisodeNumber=1,Type="Special",Title="Special"})};
            var tmdb=new[]{J(new{ID=11,SeasonNumber=1,EpisodeNumber=1,Title="X"}),J(new{ID=12,SeasonNumber=1,EpisodeNumber=2,Title="Y"})};
            var links=new[]{J(new{AnidbAnimeID=5,AnidbEpisodeID=2,TmdbShowID=7,TmdbEpisodeID=11}),J(new{AnidbAnimeID=999,AnidbEpisodeID=1,TmdbShowID=7,TmdbEpisodeID=12})};
            var rows=IdentityEpisodePreview.AniDb(5,7,ani,tmdb,links);Assert(rows.Length==4&&rows.Single(r=>r.AniDbId=="2").TmdbId=="11"&&rows.Single(r=>r.AniDbId=="1").TmdbId=="—"&&rows.Single(r=>r.TmdbId=="12").AniDbId=="—");Assert(rows.Any(r=>r.AniDbNumber=="Special 1"));
            var solo=IdentityEpisodePreview.AniDb(5,null,ani,[],[]);Assert(solo.Length==3&&solo.All(r=>r.State=="仅 AniDB"));return Task.CompletedTask;
        }),
        ("Identity search includes restricted shows, retries AniDB aliases and deduplicates",async()=>{
            var anime=System.Text.Json.JsonSerializer.SerializeToElement(new{ID=1,Title="15 Bishoujo Hyouryuuki",AirDate="2009-08-03",Titles=new[]{new{Name="15美少女漂流記",Language="ja"}}});var calls=new List<string>();
            var row=new{ID=75031,Title="15 Beautiful Girls Adrift",OriginalTitle="15美少女漂流記",FirstAiredAt="2009-08-03"};
            var finder=new IdentitySearch((path,ct)=>{calls.Add(path);return Task.FromResult(System.Text.Json.JsonSerializer.SerializeToElement(new{List=new[]{row}}));});
            var match=await finder.MatchAsync(anime,default);Assert(match.AutomaticId==75031&&match.Candidates.Length==1&&calls.Count==2&&calls.All(x=>x.Contains("includeRestricted=true")));
            Assert(calls.Any(x=>Uri.UnescapeDataString(x).Contains("15美少女漂流記")));
        }),
        ("Identity matching leaves ambiguous or undated candidates for manual selection",async()=>{
            var anime=System.Text.Json.JsonSerializer.SerializeToElement(new{ID=1,Title="Example",AirDate="2009-01-01"});
            var finder=new IdentitySearch((path,ct)=>Task.FromResult(System.Text.Json.JsonSerializer.SerializeToElement(new{List=new[]{new{ID=1,Title="Example",FirstAiredAt="2009-01-01"},new{ID=2,Title="Example",FirstAiredAt="2009-03-01"}}})));
            Assert((await finder.MatchAsync(anime,default)).AutomaticId is null);
            var noDate=System.Text.Json.JsonSerializer.SerializeToElement(new{ID=1,Title="Example"});Assert((await finder.MatchAsync(noDate,default)).AutomaticId is null);
        }),
        ("Identity matching reuses only a verified AniDB series cross-reference",async()=>{
            var anime=System.Text.Json.JsonSerializer.SerializeToElement(new{ID=42,ShokoID=8,Title="Example"});var calls=new List<string>();
            var finder=new IdentitySearch((path,ct)=>{calls.Add(path);return Task.FromResult(path=="Series/8"?System.Text.Json.JsonSerializer.SerializeToElement(new{IDs=new{AniDB=42,TMDB=new{Show=new[]{75031}}}}):System.Text.Json.JsonSerializer.SerializeToElement(new{ID=75031,Title="Example"}));});
            var result=await finder.MatchAsync(anime,default);Assert(result.AutomaticId==75031&&calls.SequenceEqual(new[]{"Series/8","Tmdb/Show/Online/75031"}));
        }),
        ("TV show export preserves full AniDB ID 13730 through editing and disk write",async()=>{
            using var dir=new Fixture();var show=System.Text.Json.JsonSerializer.SerializeToElement(new {Name="Test",IDs=new {ID=10,AniDB=13730,TMDB=new {Show=new[]{121792}}}});
            var video=Path.Combine(dir.Path,"test.mp4");File.WriteAllText(video,"media");var draft=KodiDraft.From(new KodiRow("CREATE",video,Path.ChangeExtension(video,".nfo"),"Test",1,10,234,""){SeriesNfo=KodiService.CreateSeriesNfo(show,10)},1);draft.Title="Edited";
            using var client=new ShokoClient("http://127.0.0.1:1/","",Path.Combine(dir.Path,"cache"));await new KodiService(client).ApplyExportAsync([draft.Build(false)],false,false,null,default);
            var xml=Files.ReadXml(Path.Combine(dir.Path,"tvshow.nfo"));string Id(string type)=>xml.Root!.Elements("uniqueid").Single(x=>(string?)x.Attribute("type")==type).Value;
            Assert(Id("anidb")=="13730"&&Id("shoko")=="10"&&Id("tmdb")=="121792"&&xml.Root!.Element("title")!.Value=="Edited");
            Assert(xml.Root!.Elements("uniqueid").Single(x=>(string?)x.Attribute("default")=="true").Attribute("type")!.Value=="anidb");
        }),
        ("TMDB primary never substitutes its number for AniDB",()=>{
            var show=System.Text.Json.JsonSerializer.SerializeToElement(new {IdentitySource=1,IdentityProviderID=121792,IDs=new {AniDB=-1,TMDB=new {Show=new[]{7,121792}}}});
            var xml=KodiService.CreateSeriesNfo(show,10);Assert(!xml.Root!.Elements("uniqueid").Any(x=>(string?)x.Attribute("type")=="anidb"));Assert(xml.Root.Elements("uniqueid").Single(x=>(string?)x.Attribute("default")=="true").Value=="121792");
            var missing=KodiService.CreateSeriesNfo(System.Text.Json.JsonSerializer.SerializeToElement(new{}),10);Assert(missing.Root!.Elements("uniqueid").Single().Attribute("type")!.Value=="shoko");return Task.CompletedTask;
        }),
        ("Manual Kodi edits reject media overwrite and duplicate rename targets",()=>{
            using var dir=new Fixture();var paths=new[]{Path.Combine(dir.Path,"a.mp4"),Path.Combine(dir.Path,"b.mp4")};foreach(var p in paths)File.WriteAllText(p,"original");
            var rows=paths.Select(p=>KodiDraft.From(new KodiRow("SKIP",p,"","",0,0,0,""),1)).ToArray();foreach(var d in rows){d.Status="RENAME";d.Title="Same";d.Episode="1";}
            try{KodiService.ApplyRename(rows.Select(r=>r.Build(true)),false,default);throw new Exception("duplicate accepted");}catch(IOException){}Assert(paths.All(File.Exists));
            rows[0].Status="CREATE";rows[0].Target=paths[0];try{rows[0].Build(false);throw new Exception("media overwrite accepted");}catch(ArgumentException){}return Task.CompletedTask;
        }),
        ("Episode matching validates Shoko IDs and merges one-file multi-episode plans",()=>{
            var plan=ShokoFileMatcher.Validate([new(7,[101]),new(7,[102,101])]);Assert(plan.Length==1&&plan[0].EpisodeIds.SequenceEqual(new[]{101,102}));try{ShokoFileMatcher.Validate([new(7,[0])]);throw new Exception("invalid episode accepted");}catch(ArgumentException){}return Task.CompletedTask;
        }),
        ("Provider age flags keep restricted content out of general; unknown is not guessed",()=>{
            System.Text.Json.JsonElement Parse(string s)=>System.Text.Json.JsonDocument.Parse(s).RootElement.Clone();
            Assert(MediaClassification.FromProvider(Parse("{\"Restricted\":true}"))==Audience.Adult);
            Assert(MediaClassification.FromProvider(Parse("{\"Restricted\":false}"))==Audience.General);
            Assert(MediaClassification.FromProvider(Parse("{\"Adult\":true,\"Restricted\":false}"))==Audience.Adult);
            Assert(MediaClassification.FromProvider(Parse("{}"))==Audience.Unclassified);return Task.CompletedTask;
        }),
        ("Legacy import preserves database metadata without reading media or changing source",()=>{
            using var dir=new Fixture();var old=Path.Combine(dir.Path,"old.db");var video=Path.Combine(dir.Path,"SONE-205.mp4");File.WriteAllText(video,"fixture");File.WriteAllText(Path.ChangeExtension(video,".nfo"),"<movie><title>must not replace database metadata</title></movie>");
            using(var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=old,Pooling=false}.ToString())){db.Open();using var c=db.CreateCommand();c.CommandText="CREATE TABLE videos(path TEXT,number TEXT,title TEXT,actresses TEXT,has_nfo INTEGER);INSERT INTO videos VALUES($p,'SONE-205','数据库标题','[\"演员甲\"]',1)";c.Parameters.AddWithValue("$p",video);c.ExecuteNonQuery();}
            var before=File.ReadAllBytes(old);var library=new JavLibrary(Path.Combine(dir.Path,"new.db"));Assert(library.ImportLegacy(old)==1);var item=library.All().Single();Assert(item.Title=="数据库标题"&&item.Actors=="演员甲"&&item.HasNfo&&before.SequenceEqual(File.ReadAllBytes(old)));return Task.CompletedTask;
        }),
        ("NFO round trip preserves metadata; default writes never overwrite",async()=>{
            using var dir=new Fixture();var video=Path.Combine(dir.Path,"SONE-205.mp4");File.WriteAllBytes(video,[0,1,2]);using var writer=new JavWriter();
            var movie=new JavMovie("SONE-205","sone00205","标题 & <示例>",["演员甲"],"片商","2024-01-02",null,"简介 & 文字",["标签"],120,"test");
            await writer.WriteAsync(movie,video,dir.Path,false,"[{num}]{title}",false,default);var first=File.ReadAllBytes(Path.ChangeExtension(video,".nfo"));
            await writer.WriteAsync(movie with{Title="新标题"},video,dir.Path,false,"{title}",false,default);Assert(first.SequenceEqual(File.ReadAllBytes(Path.ChangeExtension(video,".nfo"))));
            var read=JavLibrary.Read(video);Assert(read.HasNfo&&read.Number==movie.Number&&read.Metadata?.Description==movie.Description&&read.Actors=="演员甲");
            await writer.WriteAsync(movie with{Title="新标题"},video,dir.Path,true,"{title}",false,default);Assert(Directory.GetFiles(dir.Path,"*.bak").Length==1);Assert(JavLibrary.Read(video).Title=="新标题");
        }),
        ("Unsafe XML cannot resolve external entities",()=>{
            using var dir=new Fixture();var file=Path.Combine(dir.Path,"bad.nfo");File.WriteAllText(file,"<!DOCTYPE movie [<!ENTITY x SYSTEM 'file:///C:/Windows/win.ini'>]><movie><title>&x;</title></movie>");try{Files.ReadXml(file);throw new Exception("accepted external entity");}catch(XmlException){}return Task.CompletedTask;
        }),
        ("JAV scan is incremental, database is independent, cancellation is honored",async()=>{
            using var dir=new Fixture();File.WriteAllBytes(Path.Combine(dir.Path,"ABP-123.mp4"),[1,2]);var library=new JavLibrary(Path.Combine(dir.Path,"openaver.db"));var first=await library.ScanAsync([dir.Path],null,default);var second=await library.ScanAsync([dir.Path],null,default);Assert(first.Count==1&&second.Count==1&&library.All().Count==1&&first[0].Fingerprint==second[0].Fingerprint);using var ct=new CancellationTokenSource();ct.Cancel();try{await library.ScanAsync([dir.Path],null,ct.Token);throw new Exception("ignored cancel");}catch(OperationCanceledException){}
        }),
        ("Rename plan refuses duplicate and existing targets",()=>{
            using var dir=new Fixture();foreach(var name in new[]{"a","b"}){File.WriteAllText(Path.Combine(dir.Path,name+".mkv"),name);File.WriteAllText(Path.Combine(dir.Path,name+".nfo"),"<episodedetails><showtitle>Show</showtitle><episode>1</episode></episodedetails>");}var plan=KodiService.PlanRename([dir.Path],1,default);Assert(plan.All(x=>x.Status=="CONFLICT"));KodiService.ApplyRename(plan,false,default);Assert(File.Exists(Path.Combine(dir.Path,"a.mkv"))&&File.Exists(Path.Combine(dir.Path,"b.mkv")));return Task.CompletedTask;
        }),
        ("Rename moves subtitles and NFO consistently without changing media contents",()=>{
            using var dir=new Fixture();var video=Path.Combine(dir.Path,"old.mkv");File.WriteAllText(video,"original-media");File.WriteAllText(Path.Combine(dir.Path,"old.zh.srt"),"subtitle");File.WriteAllText(Path.Combine(dir.Path,"old.nfo"),"<episodedetails><showtitle>Show</showtitle><season>2</season><episode>3</episode></episodedetails>");var rows=KodiService.PlanRename([dir.Path],1,default);KodiService.ApplyRename(rows,true,default);Assert(File.ReadAllText(Path.Combine(dir.Path,"Show S01E03.mkv"))=="original-media");Assert(File.Exists(Path.Combine(dir.Path,"Show S01E03.zh.srt")));Assert(Files.ReadXml(Path.Combine(dir.Path,"Show S01E03.nfo")).Root?.Element("season")?.Value=="1");return Task.CompletedTask;
        }),
        ("HTML sources reject a different product's result",()=>{var m=HtmlJavSource.Parse("<h3>ABP-999 Wrong result</h3>","SONE-205","javbus",new Uri("https://www.javbus.com"));Assert(m is null);return Task.CompletedTask;}),
        ("Safe filename cannot escape the selected output directory",()=>{Assert(!Files.SafeName("../CON:<bad>|file?").Contains('/'));Assert(Files.SafeName("CON").StartsWith('_'));return Task.CompletedTask;})
    ];
    private static void Assert(bool pass){if(!pass)throw new Exception("local_check_failed");}
    private sealed class Fixture:IDisposable{public string Path{get;}=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"ShokoAver-Tests-"+Guid.NewGuid().ToString("N"));public Fixture(){Directory.CreateDirectory(Path);}public void Dispose(){var full=System.IO.Path.GetFullPath(Path);if(!full.StartsWith(System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()),StringComparison.OrdinalIgnoreCase))throw new IOException();Directory.Delete(full,true);}}
}
