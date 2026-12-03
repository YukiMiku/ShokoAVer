using System.Text.Json;
﻿using System.Windows;
using System.Windows.Controls;
using ShokoAver.Core;
namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private void OpenLockedEpisodeLinks(Window owner,FolderRow folder)
    {
        if(folder.Data.Int("IdentityState")!=2){status.Text="请先锁定主身份。";return;}
        Run("读取辅助来源",async ct=>{
            var sid=folder.Data.Int("IdentitySeriesID");var shows=(await shoko.SendAsync($"Series/{sid}/TMDB/Show",ct:ct)).Rows();
            var reverse=folder.Data.Int("IdentitySource")==1;var input=Ui.Input(reverse?folder.Data.Int("IdentityProviderID").ToString():shows.Length==1?shows[0].Int("ID").ToString():"",300);input.IsEnabled=!reverse;
            var picker=Ui.Dialog(owner,"选择要编辑对应的 TMDB 作品",new Grid(),640,300);
            picker.Content=new Border{Padding=new Thickness(20),Child=Ui.Col(Ui.Text("TMDB 剧集 ID（不是分集 ID）"),input,Ui.Text("已有来源："+string.Join("；",shows.Select(x=>$"{x.Text("Title")} #{x.Int("ID")}")),12,true),Ui.Button("读取分集",()=>Run("读取分集链接",async token=>{
                if(!int.TryParse(input.Text,out var show)||show<=0)throw new ArgumentException("请输入有效的 TMDB 剧集 ID。");
                using var client=new ShokoIdentityClient(shoko.Address,shoko.Key);await client.EnsureTmdbShowAsync(show,token);
                IdentityEpisodeRow[] rows;
                if(reverse){
                    var local=await shoko.AllAsync($"Series/{sid}/Episode?includeMissing=True&includeHidden=True&includeUnaired=True&includeDataFrom=AniDB",token);
                    var animeEpisodes=local.Select(e=>e.At("AniDB")).Where(e=>e.Int("ID")>0).ToArray();
                    var links=await ReadEpisodeLinksAsync(sid,true,token);
                    var targets=await shoko.AllAsync($"Tmdb/Show/{show}/Episode?includeHidden=True",token);
                    var combined=new List<IdentityEpisodeRow>();
                    foreach(var anime in animeEpisodes.GroupBy(e=>links.FirstOrDefault(l=>l.Int("AnidbEpisodeID")==e.Int("ID")).Int("AnidbAnimeID")))combined.AddRange(IdentityEpisodePreview.AniDb(anime.Key,show,anime.ToArray(),targets,links));
                    var used=combined.Where(r=>r.AniDbId!="—").Select(r=>r.TmdbId).ToHashSet();rows=combined.Where(r=>r.AniDbId!="—"||!used.Contains(r.TmdbId)).Distinct().ToArray();
                }else rows=await IdentityEpisodePreview.LoadAniDbAsync(shoko,folder.Data.Int("IdentityProviderID"),show,token);
                var edits=new Dictionary<int,int>();
                ShowEpisodeLinkEditor(picker,rows,edits,()=>Run("保存逐集链接",async t=>{await SaveEpisodeLinksAsync(sid,edits,t);InvalidateShokoCatalog();status.Text="逐集链接已保存并核对。";}),reverse:folder.Data.Int("IdentitySource")==1,automatic:async t=>{
                    var series=await shoko.SendAsync($"Series/{sid}",ct:t);
                    var existing=await ReadEpisodeLinksAsync(sid,series.Int("IdentitySource")==1,t);
                    var animeIds=existing.Select(l=>l.Int("AnidbAnimeID")).Append(series.Int("IDs","AniDB")).Where(id=>id>0).Distinct();
                    return await AutoEpisodeSuggestions(animeIds,show,t);
                });
            })))};picker.Show();
        });
    }
    private sealed record EpisodeChoice(int Id,string Label){public override string ToString()=>Label;}
    private Window ShowEpisodeLinkEditor(Window owner,IdentityEpisodeRow[] rows,Dictionary<int,int> edits,Action applied,bool show=true,bool reverse=false,Func<CancellationToken,Task<Dictionary<int,int>>>? automatic=null)
    {
        if(reverse){
            var swapped=rows.Select(r=>new IdentityEpisodeRow(r.TmdbNumber,r.TmdbTitle,r.TmdbId,r.AniDbNumber,r.AniDbTitle,r.AniDbId,r.State)).ToArray();
            var reverseEdits=new Dictionary<int,int>();
            var dialog=ShowEpisodeLinkEditor(owner,swapped,reverseEdits,()=>{
                if(reverseEdits.Values.Where(x=>x>0).Distinct().Count()!=reverseEdits.Values.Count(x=>x>0))throw new InvalidOperationException("同一个 AniDB 分集不能重复选择，请修正对应关系。");
                foreach(var pair in reverseEdits){foreach(var row in rows.Where(r=>r.TmdbId==pair.Key.ToString()&&int.TryParse(r.AniDbId,out _)))edits[int.Parse(row.AniDbId)]=0;}
                foreach(var pair in reverseEdits)if(pair.Value>0)edits[pair.Value]=pair.Key;
                applied();
            },false,automatic:automatic is null?null:async ct=>{
                var result=await automatic(ct);return result.Where(x=>x.Value>0).GroupBy(x=>x.Value).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.First().Key);
            });
            dialog.Title="手动链接 TMDB → AniDB 分集";
            void Rename(DependencyObject o){if(o is TextBlock text)text.Text=text.Text.Replace("AniDB #","TMDB #").Replace("不会修改 AniDB 编号","保留 TMDB 拍平编号");if(o is ComboBox c){var chosen=c.SelectedValue;c.ItemsSource=((IEnumerable<EpisodeChoice>)c.ItemsSource).Select(x=>x with{Label=x.Label.Replace("TMDB","AniDB")}).ToArray();c.SelectedValue=chosen;}foreach(var child in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>())Rename(child);}
            Rename(dialog);if(show)dialog.Show();return dialog;
        }
        var window=Ui.Dialog(owner,"手动链接 AniDB / TMDB 分集",new Grid(),1280,760);
        var targets=rows.Where(r=>int.TryParse(r.TmdbId,out _)).GroupBy(r=>r.TmdbId).Select(g=>g.First()).Select(r=>new EpisodeChoice(int.Parse(r.TmdbId),$"{r.TmdbNumber} · {r.TmdbTitle}  (#{r.TmdbId})")).Prepend(new EpisodeChoice(0,"不链接 TMDB / 解除原对应")).ToArray();
        var body=new StackPanel();var choices=new Dictionary<int,ComboBox>();
        foreach(var group in rows.Where(r=>int.TryParse(r.AniDbId,out _)).GroupBy(r=>int.Parse(r.AniDbId)))
        {
            var row=group.First();var existing=group.Where(r=>int.TryParse(r.TmdbId,out _)).ToArray();
            var options=targets.Prepend(new EpisodeChoice(-1,"保留原对应（不修改）")).ToArray();
            var combo=new ComboBox{ItemsSource=options,DisplayMemberPath="Label",SelectedValuePath="Id",SelectedValue=edits.GetValueOrDefault(group.Key,-1),MinWidth=240,HorizontalAlignment=HorizontalAlignment.Stretch};choices[group.Key]=combo;
            var line=new Grid();line.ColumnDefinitions.Add(new ColumnDefinition());line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(90)});line.ColumnDefinitions.Add(new ColumnDefinition());
            var left=Ui.Card(Ui.Col(Ui.Text($"{row.AniDbNumber} · {row.AniDbTitle}",16),Ui.Text($"AniDB #{group.Key}",12,true)));left.Margin=new Thickness(0,0,8,8);line.Children.Add(left);
            var state=Ui.Text(existing.Length>0?"已关联":"未关联",13);state.HorizontalAlignment=HorizontalAlignment.Center;state.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(state,1);line.Children.Add(state);
            combo.SelectionChanged+=(_,_)=>state.Text=combo.SelectedValue is int id&&id>=0?(id==0?"待解除":"待保存"):(existing.Length>0?"已关联":"未关联");
            var right=Ui.Card(Ui.Col(Ui.Text(existing.Length==0?"选择对应分集":string.Join("；",existing.Select(r=>$"{r.TmdbNumber} · {r.TmdbTitle}")),14),combo));right.Margin=new Thickness(8,0,0,8);Grid.SetColumn(right,2);line.Children.Add(right);body.Children.Add(line);
        }
        var panel=new DockPanel();var header=Ui.Col(Ui.Text("元数据关联",23),Ui.Text($"{choices.Count} 个分集 · 已关联 {rows.Where(r=>r.AniDbId!="—"&&r.TmdbId!="—").Select(r=>r.AniDbId).Distinct().Count()} · 左侧主来源 / 右侧对应来源",13,true));DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);
        var suggest=Ui.Button("自动对应",()=>Run("生成自动对应建议",async ct=>{
            if(automatic is null)return;var suggestions=await automatic(ct);var used=rows.Where(r=>int.TryParse(r.TmdbId,out _)&&r.AniDbId!="—"&&!r.State.StartsWith("确认后拍平")).Select(r=>int.Parse(r.TmdbId)).ToHashSet();
            foreach(var c in choices.Values)if(c.SelectedValue is int selected&&selected>0)used.Add(selected);
            var count=0;foreach(var pair in suggestions){if(pair.Value<=0||!choices.TryGetValue(pair.Key,out var combo)||combo.SelectedValue is not int selected||selected!=-1)continue;
                if(rows.Any(r=>r.AniDbId==pair.Key.ToString()&&r.TmdbId!="—"&&!r.State.StartsWith("确认后拍平"))||used.Contains(pair.Value)||!targets.Any(t=>t.Id==pair.Value))continue;
                combo.SelectedValue=pair.Value;used.Add(pair.Value);count++;
            }status.Text=$"已填入 {count} 条自动建议；已有对应和手动选择均保留。请核对后应用。";
        }));suggest.IsEnabled=automatic is not null;
        var buttons=Ui.Wrap(suggest,Ui.Button("应用链接修改",()=>{edits.Clear();foreach(var pair in choices)if(pair.Value.SelectedValue is int id&&id>=0)edits[pair.Key]=id;try{applied();window.Close();}catch(InvalidOperationException ex){MessageBox.Show(window,ex.Message,"请检查对应关系");}}),Ui.Button("取消",window.Close));DockPanel.SetDock(buttons,Dock.Top);panel.Children.Add(buttons);panel.Children.Add(Ui.Scroll(body));window.Content=new Border{Padding=new Thickness(20),Child=panel};if(show)window.Show();return window;
    }
    private async Task<Dictionary<int,int>> AutoEpisodeSuggestions(IEnumerable<int> animeIds,int showId,CancellationToken ct)
    {
        var links=await shoko.SendAsync($"/api/local/identity/auto?animeIds={string.Join(',',animeIds)}&showId={showId}",ct:ct);
        return links.Rows().Where(l=>l.Int("AnidbEpisodeID")>0&&l.Int("TmdbEpisodeID")>0).GroupBy(l=>l.Int("AnidbEpisodeID")).Where(g=>g.Select(l=>l.Int("TmdbEpisodeID")).Distinct().Count()==1).ToDictionary(g=>g.Key,g=>g.First().Int("TmdbEpisodeID"));
    }
    private Task<JsonElement[]> ReadEpisodeLinksAsync(int seriesId,bool tmdbPrimary,CancellationToken ct) =>
        shoko.AllAsync(tmdbPrimary?$"/api/local/series/{seriesId}/episode-links":$"Series/{seriesId}/TMDB/Show/CrossReferences/Episode",ct);
    private async Task SaveEpisodeLinksAsync(int seriesId,Dictionary<int,int> edits,CancellationToken ct)
    {
        if(edits.Count==0)return;
        if(seriesId<=0)throw new InvalidOperationException("身份已确认，但未读到系列 ID；请刷新资源库后编辑分集链接。");
        var series=await shoko.SendAsync($"Series/{seriesId}",ct:ct);
        var endpoint=series.Int("IdentitySource")==1?$"/api/local/series/{seriesId}/episode-links":$"Series/{seriesId}/TMDB/Show/CrossReferences/Episode";
        await shoko.SendAsync(endpoint,HttpMethod.Post,new{UnsetAll=false,Mapping=edits.Select(x=>new{AniDBID=x.Key,TmdbID=x.Value,Replace=true}).ToArray()},ct);
        var links=await ReadEpisodeLinksAsync(seriesId,series.Int("IdentitySource")==1,ct);
        foreach(var pair in edits)if(pair.Value>0 ? !links.Any(x=>x.Int("AnidbEpisodeID")==pair.Key&&x.Int("TmdbEpisodeID")==pair.Value) : links.Any(x=>x.Int("AnidbEpisodeID")==pair.Key&&x.Int("TmdbEpisodeID")>0))throw new InvalidOperationException("保存后的链接核对失败，请重新读取预览。");
    }
}
