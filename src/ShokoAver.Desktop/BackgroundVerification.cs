using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    // Executes the real WPF views without Show(), HWND activation, or input.
    // All API mutations are confined to the initialized managed database copy.
    internal async Task<int> VerifyInBackgroundAsync(string output)
    {
        Directory.CreateDirectory(output); var evidence = new Dictionary<string, object?>(); using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        try
        {
            await Bootstrap.PrepareAsync(data,timeout.Token);var matchingFixture=CreateMatchingFixture();var deletionFixture=CreateMatchingFixture();
            await InitializeAsync(timeout.Token); evidence["ServiceReady"] = true;
            await LoadLibraryAsync(false, timeout.Token); evidence["Series"] = catalog!.Items.Length;
            await LoadLibraryAsync(true, timeout.Token);
            evidence["GeneralSeries"] = animation.All.Count;
            evidence["AdultAnime"] = jav.All.Count(x=>x.Movie is null);
            evidence["UnclassifiedSeries"] = catalog.Items.Count(x=>x.Audience==Audience.Unclassified);
            evidence["AudiencePartitionsDisjoint"] = animation.All.All(x=>x.Audience==Audience.General)&&jav.All.All(x=>x.Audience==Audience.Adult)&&!animation.All.Select(x=>x.Id).Intersect(jav.All.Where(x=>x.Movie is null).Select(x=>x.Id)).Any();
            evidence["RestrictedAnimeInAdult"] = jav.All.Count(x=>x.Movie is null)==catalog.Items.Count(x=>x.Audience==Audience.Adult);
            var javFixture = new LibraryItem { Title="UI fixture", Movie=new ShokoAver.Jav.LocalMovie("fixture.mp4","TEST-001","UI fixture","","","",null,false,0,"",null), Audience=Audience.Adult };
            jav.All.Add(javFixture);jav.SourceFilter="Anime";FilterLibrary(jav);var animeOnly=jav.Items.ItemsSource.Cast<LibraryItem>().All(x=>x.Movie is null);
            jav.SourceFilter="JAV";FilterLibrary(jav);var javOnly=jav.Items.ItemsSource.Cast<LibraryItem>().All(x=>x.Movie is not null)&&jav.Items.Items.Count>0;
            jav.SourceFilter="全部";FilterLibrary(jav);evidence["AdultSecondaryFilters"]=animeOnly&&javOnly&&jav.Items.ItemsSource.Cast<LibraryItem>().Any(x=>x.Movie is null)&&jav.Items.ItemsSource.Cast<LibraryItem>().Any(x=>x.Movie is not null);jav.All.Remove(javFixture);FilterLibrary(jav);
            var folders = await shoko.AllAsync("ImportFolder", timeout.Token); evidence["ImportFolders"] = folders.Length; evidence["IdentityFields"] = folders.All(f => f.At("IdentitySource").ValueKind == JsonValueKind.Number);
            evidence["IsolatedPaths"] = folders.All(f => Path.GetFullPath(f.Text("Path")).StartsWith(Path.GetFullPath(data.Settings.DataRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            await VerifySafeImportAsync(timeout.Token); evidence["MoveRenameDisabled"] = true;
            var testFolder=Path.Combine(data.Root,"verification-empty-folder");Directory.CreateDirectory(testFolder);
            var added=await shoko.SendAsync("ImportFolder",HttpMethod.Post,new{Name="ShokoAver verification",Path=testFolder,Size=0,WatchForNewFiles=false,DropFolderType="None"},timeout.Token);var addedId=added.Int("ID");
            if(addedId<=0)throw new InvalidOperationException("folder_create_failed");
            try{await shoko.SendAsync($"ImportFolder/{addedId}/Identity/Pending",HttpMethod.Post,ct:timeout.Token);await shoko.SendAsync($"ImportFolder/{addedId}",HttpMethod.Patch,new[]{new{op="replace",path="/Name",value="ShokoAver verification edited"}},timeout.Token);var changed=await shoko.SendAsync($"ImportFolder/{addedId}",ct:timeout.Token);evidence["FolderCreatePatchPending"]=changed.Int("IdentityState")==1&&changed.Text("Name").EndsWith("edited");}
            finally{await shoko.SendAsync($"ImportFolder/{addedId}?removeRecords=false&updateMyList=false",HttpMethod.Delete,ct:timeout.Token);}
            evidence["FolderDelete"]=(await shoko.AllAsync("ImportFolder",timeout.Token)).Length==folders.Length;
            var batchPaths=new[]{Path.Combine(data.Root,"batch-fixture","A"),Path.Combine(data.Root,"batch-fixture","B")};foreach(var path in batchPaths){Directory.CreateDirectory(path);File.WriteAllBytes(Path.Combine(path,"keep.mp4"),[4,3,2,1]);}
            var batch=new FolderBatch(shoko);var batchAdded=await batch.AddAsync(batchPaths.Append(batchPaths[0]),null,timeout.Token);
            evidence["BatchFoldersAdded"]=batchAdded.Length==2&&batchAdded.All(r=>r.Success);
            var afterBatch=await shoko.AllAsync("ImportFolder",timeout.Token);evidence["BatchFoldersPendingNoWatch"]=batchAdded.All(r=>afterBatch.Any(f=>f.Int("ID")==r.Id&&f.Int("IdentityState")==1&&f.At("WatchForNewFiles").ValueKind==JsonValueKind.False));
            var batchRemoved=await batch.RemoveAsync(batchAdded.Select(r=>r.Id),null,timeout.Token);evidence["BatchFoldersRemoved"]=batchRemoved.All(r=>r.Success)&&(await shoko.AllAsync("ImportFolder",timeout.Token)).Length==folders.Length;
            evidence["BatchMediaPreserved"]=batchPaths.All(p=>File.ReadAllBytes(Path.Combine(p,"keep.mp4")).SequenceEqual(new byte[]{4,3,2,1}));
            evidence["NativeTitlebar"] = WindowStyle == WindowStyle.SingleBorderWindow && ResizeMode == ResizeMode.CanResize;
            var area = SystemParameters.WorkArea; evidence["WindowWithinWorkArea"] = Left >= area.Left && Top >= area.Top && Left + Width <= area.Right && Top + Height <= area.Bottom;
            evidence["WindowSize"] = new { Width, Height, Left, Top, WorkWidth = area.Width, WorkHeight = area.Height };
            ready = false;
            foreach (var key in new[] { "library", "import", "scrape", "kodi", "settings" })
            {
                Navigate(key); if (key == "import") await LoadFoldersAsync(timeout.Token);
                var root = (FrameworkElement)Content; root.Measure(new Size(Width, Height - 40)); root.Arrange(new Rect(0, 0, Width, Height - 40)); root.UpdateLayout();
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(Width), (int)Math.Ceiling(Height - 40), 96, 96, PixelFormats.Pbgra32); bitmap.Render(root); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(Path.Combine(output, key + ".png")); encoder.Save(file);
            }
            ReturnToLibraryCollection(); animation.Search.Text = "测试动画筛选"; jav.Search.Text = "独立 JAV 筛选"; partitionView.Content = jav.View; await LoadLibraryAsync(true, timeout.Token); partitionView.Content = animation.View; evidence["IndependentPartitionFilters"] = animation.Search.Text == "测试动画筛选" && jav.Search.Text == "独立 JAV 筛选"; animation.Search.Clear(); jav.Search.Clear();
            var first = animation.All.FirstOrDefault(x=>x.Id==16)??animation.All.First(); await ShowLibraryDetailAsync(animation, first, timeout.Token); evidence["DetailFullPage"] = content.Content==activeDetailPage&&content.Content!=pages["library"];
            void RenderDetail(string name){var root=(FrameworkElement)Content;root.Measure(new Size(Width,Height-40));root.Arrange(new Rect(0,0,Width,Height-40));root.UpdateLayout();var bitmap=new RenderTargetBitmap((int)Width,(int)Height-40,96,96,PixelFormats.Pbgra32);bitmap.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(Path.Combine(output,name+".png"));encoder.Save(file);}
            RenderDetail("detail-overview");activeDetailTabs["剧集"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));for(var attempt=0;attempt<200&&activeDetailBody?.Content is not Grid;attempt++)await Task.Delay(50,timeout.Token);RenderDetail("detail-episodes");var episodeGrid=activeDetailBody?.Content as Grid;evidence["ActualEpisodeTabStretches"]=episodeGrid is not null&&episodeGrid.ActualWidth>800&&episodeGrid.Children.OfType<FrameworkElement>().Last().ActualWidth>400;
            var candidates=await shoko.SendAsync($"Series/{first.Id}/MetadataSources/Candidates",ct:timeout.Token);var titleField=candidates.Rows().First(c=>c.Text("Field")=="title");var choice=titleField.At("Candidates").Rows().First();await shoko.SendAsync($"Series/{first.Id}/MetadataSources/Field",HttpMethod.Put,new{Field="title",Source=choice.Int("Source"),CustomValue=choice.Text("Value")},timeout.Token);var savedFields=await shoko.SendAsync($"Series/{first.Id}/MetadataSources/Candidates",ct:timeout.Token);evidence["CandidateChoiceSaved"]=savedFields.Rows().First(c=>c.Text("Field")=="title").Text("CustomValue")==choice.Text("Value");
            var pictureRefs=await shoko.SendAsync($"Series/{first.Id}/Images",ct:timeout.Token);var chosenCategories=0;foreach(var category in new[]{("Posters","Poster"),("Backdrops","Fanart"),("Banners","Banner")}){var picture=pictureRefs.At(category.Item1).Rows().FirstOrDefault();if(picture.ValueKind!=JsonValueKind.Object)continue;await shoko.SendAsync($"Series/{first.Id}/Images/{category.Item2}",HttpMethod.Put,new{ID=picture.Int("ID"),Source=picture.Text("Source")},timeout.Token);var preferred=await shoko.SendAsync($"Series/{first.Id}/Images/{category.Item2}",ct:timeout.Token);if(preferred.Int("ID")!=picture.Int("ID")||preferred.Text("Source")!=picture.Text("Source"))throw new InvalidOperationException("preferred_image_not_saved");chosenCategories++;}evidence["ImageCategoriesSelectedAndReadBack"]=chosenCategories;evidence["ImageChoiceVerified"]=chosenCategories>0;
            var fixtureDetail=new LibraryItem{Title="JAV 界面测试条目",Subtitle="TEST-001",Movie=javFixture.Movie,Audience=Audience.Adult};await ShowLibraryDetailAsync(jav,fixtureDetail,timeout.Token);evidence["JavDetailFullPage"]=content.Content==activeDetailPage;RenderDetail("detail-jav");
            var fresh=await shoko.SendAsync($"Series/{first.Id}",ct:timeout.Token);evidence["SeriesIdentityDto"]=fresh.At("IdentitySource").ValueKind==JsonValueKind.Number&&fresh.Int("IdentityProviderID")>0;
            var episodes=await shoko.AllAsync($"Series/{first.Id}/Episode",timeout.Token);var episodeId=episodes[0].Int("IDs","ID");
            var episodeFiles = await shoko.AllAsync($"Episode/{episodeId}/File", timeout.Token);
            var fileId=matchingFixture.Id;var targetEpisode=episodes.First(e=>e.Int("IDs","ID")!=episodeId).Int("IDs","ID");
            await new ShokoFileMatcher(shoko).ApplyAsync([new FileEpisodeMatch(fileId,[targetEpisode])],null,timeout.Token);var linked=ShokoFileMatcher.LinkedEpisodes(await shoko.SendAsync($"File/{fileId}?include=XRefs",ct:timeout.Token));evidence["ManualEpisodeMatchVerified"]=linked.SequenceEqual(new[]{targetEpisode});
            await new ShokoFileMatcher(shoko).ApplyAsync([new FileEpisodeMatch(fileId,[episodeId,targetEpisode])],null,timeout.Token);evidence["OneFileMultipleEpisodes"]=ShokoFileMatcher.LinkedEpisodes(await shoko.SendAsync($"File/{fileId}?include=XRefs",ct:timeout.Token)).SequenceEqual(new[]{episodeId,targetEpisode}.Order());
            await shoko.SendAsync($"File/{fileId}/Link",HttpMethod.Delete,ct:timeout.Token);evidence["ManualEpisodeMatchRestored"]=ShokoFileMatcher.LinkedEpisodes(await shoko.SendAsync($"File/{fileId}?include=XRefs",ct:timeout.Token)).Length==0;
            await shoko.SendAsync($"File/{fileId}/Record",HttpMethod.Delete,ct:timeout.Token);evidence["MatchedMediaPreserved"]=File.ReadAllBytes(matchingFixture.Path).SequenceEqual(new byte[]{1,2,3,4});File.Delete(matchingFixture.Path);
            var relative = episodeFiles.SelectMany(f => f.At("Locations").Rows()).Select(l => l.Text("RelativePath")).FirstOrDefault(p => p.Length > 0);
            if (relative is null) throw new InvalidOperationException("kodi_fixture_requires_catalogued_file");
            var kodiRoot = Path.Combine(output, "kodi-fixture", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(kodiRoot);
            var dummy = Path.Combine(kodiRoot, Path.GetFileName(relative)); await File.WriteAllBytesAsync(dummy, [1,2,3], timeout.Token);
            var kodi = new KodiService(shoko, ShokoAver.Jav.JavWriter.ToJpeg);
            var plan = await kodi.PlanExportAsync([kodiRoot], 1, true, null, timeout.Token);
            evidence["KodiPlanMatchesIdentity"] = plan.Count == 1 && plan[0].Status == "CREATE" && plan[0].SeriesId == first.Id && plan[0].Episode == episodes[0].Int("Number");
            await kodi.ApplyExportAsync(plan, true, true, null, timeout.Token);
            evidence["KodiNfoExport"] = File.Exists(Path.ChangeExtension(dummy, ".nfo")) && Files.ReadXml(Path.ChangeExtension(dummy, ".nfo")).Root?.Element("season")?.Value == "1";
            evidence["KodiMediaPreserved"] = (await File.ReadAllBytesAsync(dummy, timeout.Token)).SequenceEqual(new byte[]{1,2,3});
            var jpegFiles = Directory.GetFiles(kodiRoot, "*.jpg");
            evidence["KodiArtworkIsJpeg"] = jpegFiles.Length > 0 && jpegFiles.All(path => { using var codec = SkiaSharp.SKCodec.Create(path); return codec?.EncodedFormat == SkiaSharp.SKEncodedImageFormat.Jpeg; });
            using var bitmapTest=new SkiaSharp.SKBitmap(8,8);bitmapTest.Erase(SkiaSharp.SKColors.SteelBlue);using var imageTest=SkiaSharp.SKImage.FromBitmap(bitmapTest);using var png=imageTest.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);
            var sample=Path.Combine(output,"upload-fixture.png");await File.WriteAllBytesAsync(sample,png.ToArray(),timeout.Token);await shoko.UploadEpisodeAsync(episodeId,sample,timeout.Token);
            using var api=new HttpClient(new SocketsHttpHandler{UseProxy=false,AllowAutoRedirect=false}){BaseAddress=shoko.Address};api.DefaultRequestHeaders.Add("apikey",shoko.Key);
            using var get=await api.GetAsync($"/api/v3/Image/Shoko/Thumbnail/{episodeId}",timeout.Token);evidence["CustomImageGet"]=(int)get.StatusCode;
            using var conditional=new HttpRequestMessage(HttpMethod.Get,$"/api/v3/Image/Shoko/Thumbnail/{episodeId}");conditional.Headers.IfNoneMatch.Add(get.Headers.ETag!);using var cached=await api.SendAsync(conditional,timeout.Token);evidence["CustomImageEtag"]=(int)cached.StatusCode==304;
            var episode=await shoko.SendAsync($"Episode/{episodeId}",ct:timeout.Token);evidence["CustomImagePreferred"]=episode.At("Images","Thumbnails").Rows().FirstOrDefault().Text("Source")=="Shoko";
            using var anonymous=new HttpClient(new SocketsHttpHandler{UseProxy=false});using var denied=await anonymous.GetAsync(new Uri(shoko.Address,$"/api/v3/Image/Shoko/Thumbnail/{episodeId}"),timeout.Token);evidence["AnonymousImageDenied"]=(int)denied.StatusCode==401;
            await File.WriteAllTextAsync(Path.Combine(output,"invalid.png"),"not an image",timeout.Token);try{await shoko.UploadEpisodeAsync(episodeId,Path.Combine(output,"invalid.png"),timeout.Token);evidence["InvalidImageRejected"]=false;}catch(ShokoApiException e){evidence["InvalidImageRejected"]=e.Status==400;}
            await shoko.SendAsync($"/api/v3/Episode/{episodeId}/Images/Upload",HttpMethod.Delete,ct:timeout.Token);using var removed=await api.GetAsync($"/api/v3/Image/Shoko/Thumbnail/{episodeId}",timeout.Token);evidence["CustomImageRemoved"]=(int)removed.StatusCode==404;
            // Exercise the actual WPF rename-preview click, including the worker-thread boundary.
            Navigate("kodi");var renameRoot=Path.Combine(output,"rename-ui-fixture",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(renameRoot);var renameVideo=Path.Combine(renameRoot,"old.mp4");File.WriteAllBytes(renameVideo,[8,7,6]);File.WriteAllText(Path.ChangeExtension(renameVideo,".nfo"),"<episodedetails><showtitle>Rename test</showtitle><episode>2</episode><season>9</season></episodedetails>");File.WriteAllText(Path.ChangeExtension(renameVideo,".srt"),"subtitle");File.WriteAllBytes(Path.Combine(renameRoot,"unknown.mp4"),[5]);
            kodiRoots.Text=renameRoot;kodiMode.SelectedIndex=1;kodiPreview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));while(operation is not null)await Task.Delay(50,timeout.Token);
            var renameDrafts=kodiTable.ItemsSource?.Cast<KodiDraft>().ToArray()??[];evidence["RenamePreviewFromUi"]=renameDrafts.Length==2&&renameDrafts.Count(x=>x.Status=="RENAME")==1&&renameDrafts.Count(x=>x.Status=="SKIP")==1;
            RenderDetail("kodi-rename-plan");var renamePlan=renameDrafts.Select(d=>d.Build(true)).ToArray();await Task.Run(()=>KodiService.ApplyRename(renamePlan,true,timeout.Token),timeout.Token);var renamed=Path.Combine(renameRoot,"Rename test S01E02.mp4");evidence["RenameExecutionPreservesContents"]=File.ReadAllBytes(renamed).SequenceEqual(new byte[]{8,7,6})&&File.ReadAllText(Path.ChangeExtension(renamed,".srt"))=="subtitle"&&Files.ReadXml(Path.ChangeExtension(renamed,".nfo")).Root?.Element("season")?.Value=="1";
            ReturnToLibraryCollection();partitionView.Content=animation.View;animation.Items.UnselectAll();evidence["DeleteDisabledWithoutSelection"]=animation.Remove?.IsEnabled==false;animation.Items.SelectedItems.Add(first);evidence["DeleteEnabledWithSelection"]=animation.Remove?.IsEnabled==true;
            await new ShokoFileMatcher(shoko).ApplyAsync([new(deletionFixture.Id,[episodeId])],null,timeout.Token);File.WriteAllText(Path.ChangeExtension(deletionFixture.Path,".nfo"),"preserve nfo");
            var javDeletePath=Path.Combine(output,"delete-jav.mp4");File.WriteAllBytes(javDeletePath,[9,8]);var deleteMovie=ShokoAver.Jav.JavLibrary.Read(javDeletePath);javLibrary.Save(deleteMovie);var deleteItem=new LibraryItem{Title="Deletion fixture",Movie=deleteMovie,Audience=Audience.Adult};jav.All.Add(deleteItem);
            await Task.Delay(1500,timeout.Token);var deletion=await RemoveLibraryItemsAsync([first,deleteItem],timeout.Token);evidence["MixedLibraryDeletion"]=deletion.Removed==2&&deletion.Failed==0&&!(await shoko.AllAsync("Series",timeout.Token)).Any(s=>s.Int("IDs","ID")==first.Id)&&!javLibrary.All().Any(m=>m.Path==javDeletePath);
            evidence["DeletionPreservesMediaAndNfo"]=File.ReadAllBytes(deletionFixture.Path).SequenceEqual(new byte[]{1,2,3,4})&&File.ReadAllText(Path.ChangeExtension(deletionFixture.Path,".nfo"))=="preserve nfo"&&File.ReadAllBytes(javDeletePath).SequenceEqual(new byte[]{9,8});
            evidence["LibraryDeletionBackupCreated"]=Directory.GetFiles(Path.Combine(data.Root,"backups"),"JMMServer.db3",SearchOption.AllDirectories).Length>0;
            var savedTheme=data.Settings.DarkTheme;data.Settings.DarkTheme=false;ApplyTheme();
            var lightRoot=(FrameworkElement)Content;lightRoot.Measure(new Size(Width,Height-40));lightRoot.Arrange(new Rect(0,0,Width,Height-40));lightRoot.UpdateLayout();
            var lightBitmap=new RenderTargetBitmap((int)Width,(int)Height-40,96,96,PixelFormats.Pbgra32);lightBitmap.Render(lightRoot);var lightEncoder=new PngBitmapEncoder();lightEncoder.Frames.Add(BitmapFrame.Create(lightBitmap));using(var lightFile=File.Create(Path.Combine(output,"library-light.png")))lightEncoder.Save(lightFile);
            evidence["LightThemeRendered"]=((SolidColorBrush)Application.Current.Resources["Background"]).Color.ToString()=="#FFF1F4F9";
            data.Settings.DarkTheme=savedTheme;ApplyTheme();
            evidence["NoWindowShown"] = !IsVisible;
            await sidecar.DisposeAsync();var offline=await shoko.SeriesAsync(timeout.Token);evidence["OfflineCacheWorks"]=offline.Cached&&offline.Rows.Length==catalog.Items.Length;
            evidence["DeletedSeriesAbsentOffline"]=!offline.Rows.Any(s=>s.Int("IDs","ID")==first.Id);
            await LoadLibraryAsync(true,timeout.Token,true);evidence["JavWorksWhileShokoOffline"]=jav.Loaded;
            evidence["OfflineAdultClassificationPreserved"]=jav.All.Count(x=>x.Movie is null)==(int)evidence["AdultAnime"]!;
            if(evidence.Values.Any(v=>v is false))throw new InvalidOperationException("background_assertion_failed");
            return 0;
        }
        catch (Exception e) { evidence["Error"] = e.GetType().Name; if (e is ShokoApiException api) evidence["ApiStatus"] = api.Status; return 1; }
        finally { await sidecar.DisposeAsync(); evidence["SidecarStopped"] = !sidecar.Running; shoko.Dispose(); engine.Dispose(); writer.Dispose(); Files.AtomicText(Path.Combine(output, "background-checks.json"), JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }), true); }
    }
}
