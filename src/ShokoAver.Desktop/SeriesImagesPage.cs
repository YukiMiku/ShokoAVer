using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private async Task<UIElement> BuildSeriesImagesAsync(LibraryItem item,CancellationToken ct)
    {
        var references=await shoko.SendAsync($"Series/{item.Id}/Images",ct:ct);
        var tabs=new TabControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        foreach(var category in new[]{(Key:"Posters",Name:"海报",Api:"Poster"),(Key:"Backdrops",Name:"背景",Api:"Fanart"),(Key:"Banners",Name:"横幅",Api:"Banner")})
        {
            var wall=new WrapPanel();var list=references.At(category.Key).Rows();var buttons=new List<(Button Button,JsonElement Reference)>();
            foreach(var reference in list)
            {
                var chosen=reference;var preview=new Image{Source=Ui.Bitmap(await shoko.ImageAsync(chosen,ct)),Width=245,Height=category.Api=="Poster"?310:145,Stretch=Stretch.Uniform};
                EnableImagePreview(preview,()=>shoko.ImageAsync(chosen,lifetime.Token),category.Name);
                var use=Ui.Button(chosen.At("Preferred").ValueKind==JsonValueKind.True?"✓ 当前默认":"设为默认" ,()=>{});
                use.Click+=(_,_)=>Run("选择系列图片",async token=>{
                    await shoko.SendAsync($"Series/{item.Id}/Images/{category.Api}",HttpMethod.Put,new{ID=chosen.Int("ID"),Source=chosen.Text("Source")},token);
                    var current=await shoko.SendAsync($"Series/{item.Id}/Images/{category.Api}",ct:token);
                    if(current.Int("ID")!=chosen.Int("ID")||current.Text("Source")!=chosen.Text("Source"))throw new InvalidOperationException("服务没有保存所选图片，请刷新后核对。");
                    foreach(var pair in buttons)pair.Button.Content=pair.Reference.Int("ID")==chosen.Int("ID")&&pair.Reference.Text("Source")==chosen.Text("Source")?"✓ 当前默认":"设为默认";
                    if(category.Api=="Poster")item.Image=preview.Source;InvalidateShokoCatalog();status.Text=category.Name+"已设为默认。";
                });
                buttons.Add((use,chosen));var card=Ui.Card(preview,Ui.Text(chosen.Text("Source"),12,true),use);if(category.Api=="Fanart"&&card.Child is StackPanel content)content.Children.Add(Ui.Button("用作详情背景",()=>Run("保存作品背景",async token=>{var path=await shoko.ImageAsync(chosen,token);if(path is null)throw new InvalidOperationException("背景图片暂不可用。");SaveDetailBackground(item,path);})));card.Margin=new Thickness(0,0,14,14);wall.Children.Add(card);
            }
            tabs.Items.Add(new TabItem{Header=$"{category.Name} ({list.Length})",Content=Ui.Scroll(list.Length==0?Ui.Text("这个类别暂无图片。",14,true):wall)});
        }
        var custom=Appearances.Read(DetailKey(item)+":poster").Image;
        if(custom is not null){var picture=new Image{Source=Ui.Bitmap(custom),Height=360,Stretch=Stretch.Uniform};EnableImagePreview(picture,()=>Task.FromResult<string?>(custom),"自定义封面");tabs.Items.Insert(0,new TabItem{Header="自定义封面",Content=Ui.Scroll(Ui.Col(Ui.Text("已导入的本地封面 · 点击放大",14),picture))});tabs.SelectedIndex=0;}
        var page=new DockPanel();var tools=Ui.Wrap(LocalBackgroundButton(item),Ui.Button("导入本地封面",()=>ImportAnimePoster(item)),Ui.Button("恢复来源封面",()=>Run("恢复来源封面",async token=>{var source=await shoko.ImageAsync(item.Series.At("Images","Posters").Rows().FirstOrDefault(),token);if(source is null)throw new InvalidOperationException("来源封面暂不可用，已保留自定义封面。");await SyncAnimePosterNfoAsync(item,ShokoAver.Jav.JavWriter.ToJpeg(await System.IO.File.ReadAllBytesAsync(source,token)),token);Appearances.Reset(DetailKey(item)+":poster");item.Image=Ui.Bitmap(source);InvalidateShokoCatalog();if(activeDetailBody is not null)activeDetailBody.Content=await BuildSeriesImagesAsync(item,token);})));tools.Children.Add(Ui.Button("补齐 TMDB 图片",()=>Run("补齐 TMDB 图片",async token=>{var series=await shoko.SendAsync($"Series/{item.Id}",ct:token);var ids=TmdbArtwork.ShowIds(series);if(ids.Length==0)throw new InvalidOperationException("此作品尚未关联 TMDB 剧集身份，请先添加关联。");await TmdbArtwork.QueueAsync(shoko,ids,token);MessageBox.Show(this,"图片任务已提交，服务将在后台下载海报、背景和剧照。稍后点击「刷新列表」查看。","TMDB 图片");})));tools.Children.Add(Ui.Button("刷新列表",()=>Run("刷新图片列表",async token=>{if(activeDetailBody is not null)activeDetailBody.Content=await BuildSeriesImagesAsync(item,token);})));DockPanel.SetDock(tools,Dock.Top);page.Children.Add(tools);page.Children.Add(tabs);return page;
    }
}

