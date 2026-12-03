using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private StackPanel animeRoots = null!, javRoots = null!;
    private sealed record FolderRow(int Id, string Name, string Path, string Identity, JsonElement Data);
    private sealed record Candidate(int Id, string Name, string Details);
    private UIElement BuildImport()
    {
        var panel=new DockPanel();var heading=Ui.PageHeader("资源库","管理媒体目录、作品身份与文件扫描","SOURCES / LIBRARIES");DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);
        animeRoots=new StackPanel();animeRoots.Children.Add(Ui.EmptyState("你的动画档案","连接本地服务后显示已添加的媒体目录。"));javRoots=new StackPanel();
        scanSelectedFolders=Ui.Button("扫描所选目录",ScanSelectedFolders);scanSelectedFolders.IsEnabled=false; folderSelection=Ui.Text("已选 0 / 0",12,true); var anime=new DockPanel();var ah=Ui.Col(Ui.Text("Anime  /  Shoko",23),Ui.Wrap(Ui.Button("＋ 添加目录",()=>EditFolder(null)),Ui.Button("批量添加",BatchAddFolders),Ui.Button("刷新",()=>Run("读取 Anime 资源库",LoadFoldersAsync))),Ui.Wrap(Ui.Button("全选",()=>SelectFolders(true)),Ui.Button("取消选择",()=>SelectFolders(false)),scanSelectedFolders,Ui.Button("批量移除",RemoveSelectedFolders)),folderSelection);DockPanel.SetDock(ah,Dock.Top);anime.Children.Add(ah);anime.Children.Add(Ui.Scroll(animeRoots));
        javFolderSelection=Ui.Text("已选 0 / 0",12,true);removeSelectedJavFolders=Ui.Button("批量移除",RemoveSelectedJavFolders);removeSelectedJavFolders.IsEnabled=false;var javPanel=new DockPanel();var jh=Ui.Col(Ui.Text("JAV  /  OpenAver",23),Ui.Wrap(Ui.Button("＋ 添加目录",()=>{var path=Ui.PickFolder(this);if(path is not null){data.Settings.LibraryRoots=data.Settings.LibraryRoots.Append(path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();data.Save();RefreshJavRoots();}}),Ui.Button("批量添加",BatchAddJavFolders),Ui.Button("扫描全部",()=>Run("扫描 JAV 资源库",async ct=>{await javLibrary.ScanAsync(data.Settings.LibraryRoots,Reporter(),ct);jav.Loaded=false;RefreshJavRoots();}))));jh.Children.Add(Ui.Wrap(Ui.Button("全选",()=>SelectJavFolders(true)),Ui.Button("取消选择",()=>SelectJavFolders(false)),removeSelectedJavFolders));jh.Children.Add(javFolderSelection);DockPanel.SetDock(jh,Dock.Top);javPanel.Children.Add(jh);javPanel.Children.Add(Ui.Scroll(javRoots));
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());var left=Ui.Card(anime);left.Margin=new Thickness(0,0,10,0);grid.Children.Add(left);var right=Ui.Card(javPanel);right.Margin=new Thickness(10,0,0,0);Grid.SetColumn(right,1);grid.Children.Add(right);panel.Children.Add(grid);RefreshJavRoots();RenderFolders(ReadFolderSnapshot(),true);return panel;
    }
    private void RefreshJavRoots()
    {
        if(javRoots is null)return;var selected=javFolderChecks.Where(p=>p.Value.IsChecked==true).Select(p=>p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);javRoots.Children.Clear();javFolderChecks.Clear();var items=javLibrary.All();
        foreach(var root in data.Settings.LibraryRoots)
        {
            var prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;var movies=items.Where(m=>m.Path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)).ToArray();
            var check=new CheckBox{Content=Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar)),FontSize=19,IsChecked=selected.Contains(root),Margin=new Thickness(0,0,0,10)};check.Checked+=(_,_)=>UpdateJavFolderSelection();check.Unchecked+=(_,_)=>UpdateJavFolderSelection();javFolderChecks[root]=check;var card=Ui.Card(Ui.Col(check,Ui.Text(root,12,true),Ui.Text($"大小：{movies.Sum(m=>m.Bytes)/1024d/1024/1024:F1} GiB   ·   {movies.Length} 部影片",13),
                Ui.Wrap(Ui.Button("扫描",()=>Run("扫描 JAV 目录",async ct=>{await javLibrary.ScanAsync([root],Reporter(),ct);jav.Loaded=false;RefreshJavRoots();})),
                Ui.Button("编辑位置",()=>{var path=Ui.PickFolder(this);if(path is not null){data.Settings.LibraryRoots=data.Settings.LibraryRoots.Select(x=>x==root?path:x).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();data.Save();RefreshJavRoots();}}),
                Ui.Button("移除目录",()=>{if(!Ui.Confirm(this,"从资源库目录列表移除此路径？影片和已有资料保留。"))return;data.Settings.LibraryRoots=data.Settings.LibraryRoots.Where(x=>x!=root).ToArray();data.Save();RefreshJavRoots();}))));
            javRoots.Children.Add(card);
        }
        UpdateJavFolderSelection();if(javRoots.Children.Count==0)javRoots.Children.Add(Ui.EmptyState("建立私人收藏","添加媒体目录，扫描影片与现有 NFO。"));
    }
    private async Task LoadFoldersAsync(CancellationToken ct)
    {
        var rows=await shoko.AllAsync("ImportFolder",ct); Files.AtomicText(FolderSnapshotPath,JsonSerializer.Serialize(rows),false);RenderFolders(rows,false);
    }
    private void RenderFolders(JsonElement[] rows,bool snapshot)
    {
        var selected=folderChecks.Where(p=>p.Value.IsChecked==true).Select(p=>p.Key).ToHashSet(); animeRoots.Children.Clear();folderChecks.Clear();folderRows.Clear();
        if(snapshot)animeRoots.Children.Add(Ui.Text(rows.Length>0?"已保存的目录 · 服务启动后自动更新；扫描和编辑届时可用。":"正在启动本地服务；首次读取目录后将自动显示。",12,true));
        foreach(var f in rows)
        {
            var folder=new FolderRow(f.Int("ID"),f.Text("Name"),f.Text("Path"),f.Int("IdentityState")==2?$"{(f.Int("IdentitySource")==1?"TMDB":"AniDB")} #{f.Int("IdentityProviderID")}":f.Int("IdentityState")==1?"等待选择身份":"沿用旧行为",f);
            var size=f.At("FileSize").ValueKind==JsonValueKind.Number?f.At("FileSize").GetDouble():0;
            var check=new CheckBox{Content=folder.Name,FontSize=19,IsChecked=selected.Contains(folder.Id),Margin=new Thickness(0,0,0,10)};check.Checked+=(_,_)=>UpdateFolderSelection();check.Unchecked+=(_,_)=>UpdateFolderSelection();folderChecks[folder.Id]=check;folderRows[folder.Id]=folder;
            animeRoots.Children.Add(Ui.Card(Ui.Col(check,Ui.Text(folder.Path,12,true),Ui.Text($"类型：{folder.Identity}   ·   "+(snapshot?"大小待服务更新":$"{size/1024/1024/1024:F1} GiB"),13),Ui.Text(folderScanNotes.GetValueOrDefault(folder.Id,""),12,true),
                Ui.Wrap(Ui.Button("身份",()=>IdentityWizard(folder)),Ui.Button("编辑",()=>EditFolder(folder)),Ui.Button("扫描",()=>{if(Ui.Confirm(this,$"扫描目录：{folder.Path}\\n只入库和刮削，自动移动与改名必须关闭。"))Run("扫描 Anime 目录",async token=>{await VerifySafeImportAsync(token);await ScanAnimeFolderAsync(folder.Id,token);await LoadFoldersAsync(token);status.Text="扫描已提交，后台识别仍可能继续；返回媒体库会重新读取结果。";});}),
                Ui.Button("移除",()=>{if(Ui.Confirm(this,$"移除「{folder.Name}」的导入目录记录？影片保留。"))Run("移除 Anime 目录",async token=>{await shoko.SendAsync($"ImportFolder/{folder.Id}?removeRecords=false&updateMyList=false",HttpMethod.Delete,ct:token);data.Settings.PlaybackRoots.Remove(folder.Id);data.Save();await LoadFoldersAsync(token);});})))));
        }
        if(snapshot)foreach(var card in animeRoots.Children.OfType<Border>())card.IsEnabled=false;
        if(rows.Length==0&&!snapshot)animeRoots.Children.Add(Ui.EmptyState("建立动画档案","添加一个目录，或批量导入已有收藏。"));
        UpdateFolderSelection(); RefreshJavRoots();
    }
    private async Task VerifySafeImportAsync(CancellationToken ct)
    {
        var settings = await shoko.SendAsync("Settings", ct: ct); var renamer = settings.At("Plugins", "Renamer"); foreach (var option in new[] { "MoveOnImport", "RelocateOnImport", "RenameOnImport" }) if (renamer.At(option).ValueKind == JsonValueKind.True) throw new InvalidOperationException("服务仍启用了自动移动或改名，请先在设置中关闭后再导入。");
        if (renamer.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("无法核实服务的移动与改名设置，已停止导入。");
    }
    private void EditFolder(FolderRow? folder)
    {
        var name = Ui.Input(folder?.Name ?? "", 620); var path = Ui.Input(folder?.Path ?? "", 620); var watch = new CheckBox { Content = "监视新文件（默认关闭）", IsChecked = folder?.Data.At("WatchForNewFiles").ValueKind == JsonValueKind.True };
        var window = Ui.Dialog(this, folder is null ? "添加导入目录" : "编辑导入目录", new Grid(), 720, 450);
        var body = Ui.Col(Ui.Text("目录名称"), name, Ui.Text("本机目录"), path, Ui.Button("选择目录", () => { var p = Ui.PickFolder(window); if (p is not null) { path.Text = p; if (name.Text.Length == 0) name.Text = Path.GetFileName(p); } }), watch, Ui.Text("新目录会标记为等待身份，确认身份后才开始扫描。", 12, true), Ui.Button("保存", () => Run("保存导入目录", async ct =>
        {
            if (name.Text.Trim().Length == 0 || !Directory.Exists(path.Text)) throw new ArgumentException("请输入名称并选择存在的目录。"); await VerifySafeImportAsync(ct);
            if (folder is null) { var created = await shoko.SendAsync("ImportFolder", HttpMethod.Post, new { Name = name.Text.Trim(), Path = Path.GetFullPath(path.Text), Size = 0, WatchForNewFiles = false, DropFolderType = "None" }, ct); var id = created.Int("ID"); if (id > 0) await shoko.SendAsync($"ImportFolder/{id}/Identity/Pending", HttpMethod.Post, ct: ct); }
            else { var patch = new[] { new { op = "replace", path = "/Name", value = (object)name.Text.Trim() }, new { op = "replace", path = "/Path", value = (object)Path.GetFullPath(path.Text) }, new { op = "replace", path = "/WatchForNewFiles", value = (object)(watch.IsChecked == true) } }; await shoko.SendAsync($"ImportFolder/{folder.Id}", HttpMethod.Patch, patch, ct); data.Settings.PlaybackRoots.Remove(folder.Id);data.Save(); }
            window.Close(); await LoadFoldersAsync(ct);
        }))); window.Content = new Border { Padding = new Thickness(24), Child = body }; window.Show();
    }
    private void IdentityWizard(FolderRow folder) => BuildIdentityWizard(folder).Show();
    private Window BuildIdentityWizard(FolderRow folder)
    {
        var window = Ui.Dialog(this, "身份向导 · " + folder.Name, new Grid(), 1000, 800); var primary = Ui.Choice("AniDB 主身份", "TMDB 主身份（整剧拍平）"); var query = Ui.Input("", 360); var ani = Ui.Table(("AniDB ID", "Id", 100), ("标题", "Name", 0), ("类型 / 集数", "Details", 150)); ani.Height = 180; ani.SelectionMode = DataGridSelectionMode.Single; var tmdb = Ui.Table(("TMDB ID", "Id", 100), ("标题", "Name", 0), ("首播 / 集数", "Details", 150)); tmdb.Height = 180; tmdb.SelectionMode = DataGridSelectionMode.Single;
        var selectedAni = new ListBox { Height = 85, DisplayMemberPath = "Name" }; var ordered = new List<Candidate>(); var chosenTmdb = Ui.Text("辅助 TMDB：未选择", 12, true); int? tmdbId = null; var preview = Ui.Table(("AniDB 集数", "AniDbNumber", 105), ("AniDB 分集标题", "AniDbTitle", 230), ("AniDB 分集 ID", "AniDbId", 110), ("TMDB 季 / 集", "TmdbNumber", 110), ("TMDB 分集标题", "TmdbTitle", 230), ("TMDB 分集 ID", "TmdbId", 110), ("对应状态", "State", 260));preview.IsReadOnly=true;preview.Height=250; var note = Ui.Text("AniDB 为主时可不选 TMDB；TMDB 为主时，AniDB 顺序决定分集拍平顺序。", 13, true);
        var takeover=new CheckBox{Content="接管已存在的 AniDB 系列资料（TMDB 主身份时；保留媒体文件）"}; var locked = folder.Data.Int("IdentityState") == 2; var previewVersion = "";
        var manualLinks=new Dictionary<int,int>(); int confirmedSeries=0; var wizardClosed=false;window.Closed+=(_,_)=>wizardClosed=true;
        var finder=new IdentitySearch((path,ct)=>shoko.SendAsync(path,ct:ct));var animeRows=new Dictionary<int,JsonElement>();var manualTmdb=false;
        var autoTmdb=new CheckBox{Content="AniDB 主身份时自动匹配 TMDB 辅助身份",IsChecked=true,IsEnabled=!locked};
        var searchNote=Ui.Text("TMDB 搜索包含成人条目，并支持 AniDB 标准名和别名。",12,true);
        void ShowTmdb(IEnumerable<JsonElement> rows){tmdb.ItemsSource=rows.Select(x=>new Candidate(x.Int("ID"),x.Text("Title"),x.Text("FirstAiredAt")+" · "+(x.Int("EpisodeCount")>0?x.Int("EpisodeCount")+" 集":"集数待下载"))).ToArray();}
        Button? confirmIdentity=null;
        void ClearPreview(){manualLinks.Clear();previewVersion="";preview.ItemsSource=null;if(confirmIdentity is not null)confirmIdentity.IsEnabled=false;}
        void RefreshSelection() { selectedAni.ItemsSource = null; selectedAni.ItemsSource = ordered.ToArray(); ClearPreview();if(primary.SelectedIndex==0){tmdbId=null;manualTmdb=false;chosenTmdb.Text="辅助 TMDB：等待自动匹配或手动选择";} }
        string Version() => takeover.IsChecked + ":" + primary.SelectedIndex + ":" + tmdbId + ":" + string.Join(',', ordered.Select(x => x.Id));
        async Task AutoMatch(CancellationToken ct,bool fresh=false)
        {
            if(primary.SelectedIndex!=0||autoTmdb.IsChecked!=true||manualTmdb||ordered.Count!=1)return;
            var id=ordered[0].Id;
            try{
                var anime=fresh?await shoko.SendAsync($"Series/AniDB/{id}",ct:ct):animeRows.GetValueOrDefault(id);
                if(anime.ValueKind!=JsonValueKind.Object)return;
                var match=await finder.MatchAsync(anime,ct);
                if(wizardClosed||primary.SelectedIndex!=0||autoTmdb.IsChecked!=true||manualTmdb||ordered.Count!=1||ordered[0].Id!=id)return;
                ShowTmdb(match.Candidates);tmdbId=match.AutomaticId;ClearPreview();
                chosenTmdb.Text=(tmdbId.HasValue?$"自动匹配 TMDB #{tmdbId}：":"辅助 TMDB：")+match.Reason;
                if(tmdbId.HasValue)tmdb.SelectedItem=((Candidate[])tmdb.ItemsSource).FirstOrDefault(x=>x.Id==tmdbId.Value);
            }catch(Exception ex)when(ex is ShokoApiException or HttpRequestException or TimeoutException){chosenTmdb.Text="TMDB 自动匹配失败，可重试或手动选择；"+(ex is ShokoApiException api?$"HTTP {api.Status}":"网络连接失败");}
        }
        autoTmdb.Unchecked+=(_,_)=>{if(!manualTmdb){tmdbId=null;chosenTmdb.Text="已关闭自动匹配；可手动选择 TMDB。";}ClearPreview();};
        var selectTools = Ui.Wrap(Ui.Button("加入 AniDB", () => { if (ani.SelectedItem is Candidate c && !ordered.Any(x => x.Id == c.Id)) { ordered.Add(c); RefreshSelection();Run("自动匹配 TMDB",ct=>AutoMatch(ct)); } }), Ui.Button("移除 AniDB", () => { if (selectedAni.SelectedItem is Candidate c) { ordered.Remove(c); RefreshSelection(); } }), Ui.Button("上移", () => { if (selectedAni.SelectedItem is Candidate c) { var i = ordered.IndexOf(c); if (i > 0) { ordered.RemoveAt(i); ordered.Insert(i - 1, c); RefreshSelection(); } } }), Ui.Button("选择 TMDB", () => { if (tmdb.SelectedItem is Candidate c) { manualTmdb=true;tmdbId = c.Id; chosenTmdb.Text = "已选 TMDB：" + c.Name + " #" + c.Id; ClearPreview(); } }), Ui.Button("清除 TMDB", () => { manualTmdb=true;tmdbId = null; chosenTmdb.Text = "本次不添加 TMDB 辅助"; ClearPreview(); }),Ui.Button("重新自动匹配",()=>{manualTmdb=false;Run("自动匹配 TMDB",ct=>AutoMatch(ct));}));
        var search = Ui.Button("搜索两个来源", () => Run("搜索身份候选", async ct => {
            var text=query.Text.Trim();if(text.Length==0)return;ani.ItemsSource=null;tmdb.ItemsSource=null;animeRows.Clear();var messages=new List<string>();
            searchNote.Text="正在同时搜索 AniDB / TMDB…";
            async Task AniSearch(){try{var a=await finder.LookupAsync("Series/AniDB/Search?includeTitles=true&pageSize=30&query="+Uri.EscapeDataString(text),ct);foreach(var row in a.Rows())animeRows[row.Int("ID")]=row;ani.ItemsSource=animeRows.Values.Select(x=>new Candidate(x.Int("ID"),x.Text("Title"),x.Int("EpisodeCount")==0?"待下载完整资料":x.Text("Type")+" · "+x.Int("EpisodeCount")+" 集")).ToArray();messages.Add($"AniDB {animeRows.Count} 项");}catch(Exception ex)when(ex is ShokoApiException or HttpRequestException or TimeoutException){messages.Add("AniDB 查询失败或超时，可重试");}searchNote.Text=string.Join(" · ",messages);}
            async Task TmdbSearch(){try{var rows=(await finder.SearchTmdbAsync(text,ct)).Rows();ShowTmdb(rows);messages.Add($"TMDB {rows.Length} 项（包含成人条目）");}catch(Exception ex)when(ex is ShokoApiException or HttpRequestException or TimeoutException){messages.Add("TMDB 查询失败或超时，可重试");}searchNote.Text=string.Join(" · ",messages);}
            await Task.WhenAll(AniSearch(),TmdbSearch());
            searchNote.Text=string.Join(" · ",messages)+"。选择 AniDB 后可自动补查别名。";status.Text=searchNote.Text;
        }));
        async Task Prepare(CancellationToken ct) { using var client = new ShokoIdentityClient(shoko.Address, shoko.Key); foreach(var candidate in ordered)await client.EnsureAniDbAnimeAsync(candidate.Id,ct); await AutoMatch(ct,true);if (tmdbId.HasValue) await client.EnsureTmdbShowAsync(tmdbId.Value, ct); }
        var inspect = Ui.Button("预览分集对应", () => Run("预览分集对应", async ct => {
            ClearPreview();note.Text="正在读取分集对应…";
            if(ordered.Count==0)throw new ArgumentException("请至少选择一个 AniDB 条目。");
            var mode=primary.SelectedIndex;var selectedIds=ordered.Select(x=>x.Id).ToArray();
            if(mode==0&&selectedIds.Length!=1)throw new ArgumentException("AniDB 主身份只能选择一个条目。");
            if(mode==1&&!tmdbId.HasValue)throw new ArgumentException("请选择 TMDB 主身份。");
            try{
                await Prepare(ct);
                if(mode!=primary.SelectedIndex||!selectedIds.SequenceEqual(ordered.Select(x=>x.Id)))throw new InvalidOperationException("选择已变化，请重新预览。");
                var version=Version();var selectedTmdb=tmdbId;IdentityEpisodeRow[] rows;string summary;
                if(mode==0){
                    rows=await IdentityEpisodePreview.LoadAniDbAsync(shoko,selectedIds[0],selectedTmdb,ct);
                    var count=rows.Where(r=>r.AniDbId!="—").Select(r=>r.AniDbId).Distinct().Count();
                    summary=$"AniDB #{selectedIds[0]} 为主 · {count} 集 · 已有对应 {rows.Count(r=>r.State=="已有对应")} 行。"+(selectedTmdb.HasValue?$"TMDB #{selectedTmdb} 为辅助；未对应项不会按顺序强行绑定，编号保留 AniDB。":"未选 TMDB，仅显示 AniDB 分集。");
                }else{
                    var result=await shoko.SendAsync($"ImportFolder/{folder.Id}/Identity/Preview",HttpMethod.Post,new{TmdbShowID=selectedTmdb!.Value,AniDBAnimeIDs=selectedIds,TakeOver=takeover.IsChecked==true},ct);
                    rows=result.At("Rows").Rows().Select(x=>new IdentityEpisodeRow($"#{x.Int("AniDBAnimeID")} 第 {x.Int("AniDBEpisodeNumber")} 集","—",x.Int("AniDBEpisodeID").ToString(),$"S{x.Int("SeasonNumber"):00}E{x.Int("EpisodeNumber"):00}","—",x.Int("TmdbEpisodeID").ToString(),$"确认后拍平为第 {x.Int("AbsoluteNumber")} 集")).ToArray();
                    var animeTitles=new Dictionary<int,string>();foreach(var aid in selectedIds)foreach(var ep in await shoko.AllAsync($"Series/AniDB/{aid}/Episode?includeMissing=True&includeUnaired=True&includeHidden=True",ct))animeTitles[ep.Int("ID")]=ep.Text("Title");
                    var tmdbTitles=(await shoko.AllAsync($"Tmdb/Show/{selectedTmdb}/Episode?includeHidden=True",ct)).ToDictionary(e=>e.Int("ID"),e=>e.Text("Title"));
                    rows=rows.Select(r=>r with{AniDbTitle=animeTitles.GetValueOrDefault(int.Parse(r.AniDbId),"—"),TmdbTitle=tmdbTitles.GetValueOrDefault(int.Parse(r.TmdbId),"—")}).ToArray();
                    if(rows.Length==0)throw new InvalidOperationException("没有可配对的分集，请检查来源元数据。");
                    summary=$"TMDB {result.Int("TmdbEpisodeCount")} 集 / AniDB {result.Int("AniDBEpisodeCount")} 集；可配对 {rows.Length} 集。特别篇不参与拍平，多出的分集不会按此计划创建。";
                }
                if(wizardClosed||version!=Version())throw new InvalidOperationException("选择已变化，请重新预览。");
                preview.ItemsSource=rows;note.Text=summary;previewVersion=version;if(confirmIdentity is not null)confirmIdentity.IsEnabled=true;preview.BringIntoView();
            }catch{note.Text="预览未完成，请查看底部错误提示并重试；尚未确认身份。";throw;}
        }));
        var editLinks=Ui.Button("手动链接分集",()=>{
            if(!tmdbId.HasValue||preview.ItemsSource is not IdentityEpisodeRow[] rows){status.Text="请先选择两个来源并预览分集。";return;}
            ShowEpisodeLinkEditor(window,rows,manualLinks,()=>{preview.ItemsSource=IdentityEpisodePreview.ApplyEdits(rows,manualLinks);note.Text=$"已手动修正 {manualLinks.Count} 个分集；确认身份时保存到 Shoko，编号沿用主身份。";},reverse:primary.SelectedIndex==1,automatic:ct=>AutoEpisodeSuggestions(ordered.Select(c=>c.Id),tmdbId.Value,ct));
        });
        var confirm = Ui.Button("确认身份并导入", () => { if (previewVersion != Version() || previewVersion.Length == 0) { status.Text = "选择发生变化，请先预览。"; return; } if (!Ui.Confirm(window, $"将锁定「{folder.Name}」的主身份并开始扫描。\n目录：{folder.Path}\n已确认后需要重置才能改变身份。")) return; if(takeover.IsChecked==true&&primary.SelectedIndex==1&&!Ui.Confirm(window,"接管会替换所选 AniDB 现有系列与分集资料，文件会重新关联。确定接管？","确认接管"))return; Run("确认主身份", async ct => { await VerifySafeImportAsync(ct); if (primary.SelectedIndex == 0) { using var client = new ShokoIdentityClient(shoko.Address, shoko.Key); await client.EnsureAniDbAnimeAsync(ordered.Single().Id,ct); if(confirmedSeries==0){await client.ConfirmAniDbAsync(folder.Id, ordered.Single().Id, tmdbId, ct);confirmedSeries=(await shoko.SendAsync($"ImportFolder/{folder.Id}",ct:ct)).Int("IdentitySeriesID");}
            foreach(var control in new Control[]{primary,query,ani,tmdb,selectedAni,takeover,autoTmdb,search,inspect})control.IsEnabled=false;selectTools.IsEnabled=false;
            try{await SaveEpisodeLinksAsync(confirmedSeries,manualLinks,ct);}catch{note.Text="主身份已确认，但逐集链接保存失败。请再次点击确认重试保存；不会重复导入身份。";throw;} } else { if(confirmedSeries==0){await shoko.SendAsync($"ImportFolder/{folder.Id}/Identity", HttpMethod.Post, new { TmdbShowID = tmdbId!.Value, AniDBAnimeIDs = ordered.Select(x => x.Id).ToArray(), TakeOver = takeover.IsChecked==true }, ct);confirmedSeries=(await shoko.SendAsync($"ImportFolder/{folder.Id}",ct:ct)).Int("IdentitySeriesID");} foreach(var control in new Control[]{primary,query,ani,tmdb,selectedAni,takeover,autoTmdb,search,inspect})control.IsEnabled=false;selectTools.IsEnabled=false;try{await SaveEpisodeLinksAsync(confirmedSeries,manualLinks,ct);}catch{note.Text="主身份已确认，但逐集链接保存或核对失败。请再次点击确认重试；不会重复导入身份。";throw;} } if(tmdbId.HasValue){try{await TmdbArtwork.QueueAsync(shoko,[tmdbId.Value],ct);}catch(Exception e)when(e is ShokoApiException or HttpRequestException){MessageBox.Show(window,"身份已保存，但 TMDB 图片任务未成功提交。可在作品图片页点击「补齐 TMDB 图片」重试。","图片下载");}} window.Close(); await LoadFoldersAsync(ct); InvalidateShokoCatalog(); }); });
        confirmIdentity=confirm;primary.SelectionChanged+=(_,_)=>ClearPreview();takeover.Checked+=(_,_)=>ClearPreview();takeover.Unchecked+=(_,_)=>ClearPreview();
        var reset = Ui.Button("重置已锁定身份", () => { if (!Ui.Confirm(window, "重置会删除此身份创建的系列和分集资料，并解除文件关联；磁盘上的影片保留。确定继续？", "重置身份")) return; Run("重置身份", async ct => { await shoko.SendAsync($"ImportFolder/{folder.Id}/Identity", HttpMethod.Delete, ct: ct); if (data.Settings.UseEmbedded) await shoko.SendAsync("/api/local/images/cleanup", HttpMethod.Post, ct: ct); window.Close(); await LoadFoldersAsync(ct); InvalidateShokoCatalog(); }); });
        foreach (var control in new Control[] { takeover, primary, query, ani, tmdb, selectedAni, search, inspect, confirm }) control.IsEnabled = !locked; reset.IsEnabled = locked;confirm.IsEnabled=false;
        window.Content = new Border { Padding = new Thickness(22), Child = Ui.Scroll(Ui.Col(Ui.Text(locked ? "主身份已锁定：" + folder.Identity : "选择主身份", 22), primary, Ui.Wrap(query, search), Ui.Text("AniDB 候选", 14), ani, Ui.Text("TMDB 候选", 14), tmdb, searchNote,selectTools, selectedAni,autoTmdb, chosenTmdb, takeover, note, preview, Ui.Wrap(inspect, editLinks, confirm, reset, Ui.Button("编辑已锁定身份的分集链接",()=>OpenLockedEpisodeLinks(window,folder))))) }; return window;
    }
    private async Task EditEpisodeImageAsync(EpisodeRow ep, Image current, CancellationToken ct)
    {
        var images = await shoko.SendAsync($"Episode/{ep.Id}/Images", ct: ct); var body = new StackPanel(); var window = Ui.Dialog(this, "选择分集图片 · " + ep.Number, Ui.Scroll(body), 780, 650); var custom = await shoko.CustomEpisodeImageAsync(ep.Id, ct);
        if (custom is not null) { body.Children.Add(Ui.Text("上传的自定义图（优先显示）")); body.Children.Add(new Image { Source = Ui.Bitmap(custom), Height = 160 }); }
        if((await shoko.SendAsync("User/Current",ct:ct)).At("IsAdmin").ValueKind==JsonValueKind.True) body.Children.Add(Ui.Wrap(Ui.Button("上传图片", () => { var file = Ui.PickFile(window, "图片|*.jpg;*.jpeg;*.png;*.webp"); if (file is null) return; if (new FileInfo(file).Length > 20 * 1024 * 1024) { MessageBox.Show(window, "单张图片不可超过 20 MB。"); return; } Run("上传分集图片", async t => { await shoko.UploadEpisodeAsync(ep.Id, file, t); current.Source = Ui.Bitmap(await shoko.CustomEpisodeImageAsync(ep.Id, t)); window.Close(); }); }), Ui.Button("移除自定义图片", () => { if (!Ui.Confirm(window, "移除自定义图片，恢复提供方图片？")) return; Run("移除分集图片", async t => { await shoko.SendAsync($"/api/local/episodes/{ep.Id}/image", HttpMethod.Delete, ct: t); current.Source = Ui.Bitmap(await shoko.ImageAsync(ep.Data.At("Images", "Thumbnails").Rows().FirstOrDefault(), t)); window.Close(); }); })));
        var rows = images.ValueKind == JsonValueKind.Array ? images.Rows() : images.At("Thumbnails").Rows(); foreach (var reference in rows.Where(x=>x.Text("Source")!="Shoko")) { var path = await shoko.ImageAsync(reference, ct); var image = new Image { Source = Ui.Bitmap(path), Height = 140, Width = 250 }; EnableImagePreview(image,()=>Task.FromResult(path),"分集图片"); var chosen = reference; body.Children.Add(Ui.Row(image, Ui.Button("选用 " + reference.Text("Source"), () => Run("设置分集图片", async t => { await shoko.SendAsync($"Episode/{ep.Id}/Images/Thumbnail", HttpMethod.Put, new { ID = chosen.Int("ID"), Source = chosen.Text("Source") }, t); current.Source = Ui.Bitmap(await shoko.ImageAsync(chosen, t)); window.Close(); })))); }
        window.Show();
    }
}

