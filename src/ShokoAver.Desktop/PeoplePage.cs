using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShokoAver.Core;
using ShokoAver.Jav;
namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private string PersonFile(string key)=>Path.Combine(data.Root,"people",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))+".json");
    private PersonProfile? ReadPerson(string key){try{return JsonSerializer.Deserialize<PersonProfile>(File.ReadAllText(PersonFile(key)));}catch(Exception e)when(e is IOException or JsonException){return null;}}
    private async Task<UIElement> BuildPeopleAsync(LibraryItem item,CancellationToken ct)
    {
        var wall=new WrapPanel();var entries=new List<(string Key,string Name,string Role,JsonElement Image)>();
        if(item.Movie is {} movie){foreach(var actor in movie.Metadata?.Actors??movie.Actors.Split(" / ",StringSplitOptions.RemoveEmptyEntries))entries.Add(("jav:"+actor,actor,"演员",default));}
        else{var roles=await shoko.SendAsync($"Series/{item.Id}/Cast",ct:ct);foreach(var role in roles.Rows()){var staff=role.At("Staff");var original=staff.Text("Name");var native=staff.Text("AlternateName");var name=string.IsNullOrWhiteSpace(native)?original:native;var character=role.At("Character");var characterName=character.Text("AlternateName");if(characterName.Length==0)characterName=character.Text("Name");entries.Add(($"anime:{staff.Int("ID")}:{original}",name,string.Join(" · ",new[]{role.Text("RoleName"),characterName,role.Text("RoleDetails")}.Where(x=>x.Length>0)),staff.At("Image")));}}
        foreach(var entry in entries.DistinctBy(x=>(x.Key,x.Role))){ct.ThrowIfCancellationRequested();var key=DetailKey(item)+"|"+entry.Key;var saved=ReadPerson(key);var path=saved?.Image;if(string.IsNullOrEmpty(path)&&entry.Image.ValueKind==JsonValueKind.Object)path=await shoko.ImageAsync(entry.Image,ct);var profile=saved??new PersonProfile(entry.Name,path??"","Shoko 来源","");
            var image=new Image{Source=Ui.Bitmap(path),Height=160,Stretch=Stretch.UniformToFill};var frame=new Grid{Height=160,ClipToBounds=true};frame.Children.Add(Ui.Text("暂无头像",13,true));frame.Children.Add(image);var name=Ui.Text(profile.Name,18);name.ToolTip=profile.Name;name.MaxHeight=55;var body=Ui.Col(frame,name,Ui.Text(entry.Role,12,true),Ui.Text(profile.Source,11,true),Ui.Button("补全 / 编辑人物",()=>EditPerson(item,key,profile)));var card=Ui.Card(body);card.Width=220;card.Margin=new Thickness(0,0,14,14);wall.Children.Add(card);
        }
        var page=new DockPanel();var info=Ui.Text("优先显示来源原文姓名与头像；缺失资料可逐人检索、核对后保存。人物修正仅保存在本机，不更改作品主身份。",12,true);DockPanel.SetDock(info,Dock.Top);page.Children.Add(info);page.Children.Add(Ui.Scroll(entries.Count==0?Ui.Col(Ui.Text("当前演职员来源暂无资料。可检查来源偏好，选择已有资料的 AniDB 或 TMDB。",16,true),Ui.Button("检查演职员来源",()=>Run("读取来源偏好",t=>EditMetadataAsync("Series",item.Id,t)))):wall));return page;
    }
    private void EditPerson(LibraryItem item,string key,PersonProfile profile)
    {
        var sources=item.Movie is not null?new[]{"AV女優DB"}:item.Audience==Audience.Adult?new[]{"成人声优 Wiki","Bangumi"}:new[]{"Bangumi"};var source=Ui.Choice(sources);var query=Ui.Input(profile.Name,360);var name=Ui.Input(profile.Name,500);var note=Ui.Text("检索只发送人物姓名；候选必须手动核对，不自动合并艺名。",12,true);var preview=new Image{Source=Ui.Bitmap(profile.Image),Height=150,Stretch=Stretch.Uniform};var candidates=new StackPanel();byte[]? portrait=null;var draft=profile;
        var dialog=Ui.Dialog(this,"人物资料 · "+profile.Name,new Grid(),900,740);
        var search=Ui.Button("检索人物",()=>Run("检索人物资料",async token=>{candidates.Children.Clear();using var client=new PersonSourcesClient(Proxy());try{var found=await client.SearchAsync(source.SelectedItem.ToString()!,query.Text.Trim(),token);note.Text=$"找到 {found.Length} 个候选，请核对姓名与来源页面。";foreach(var p in found){var candidate=p;candidates.Children.Add(Ui.Card(Ui.Col(Ui.Text(p.Name,18),Ui.Text(p.Url,11,true),Ui.Wrap(Ui.Button("打开来源",()=>OpenPath(candidate.Url)),Ui.Button("选用此人物",()=>Run("读取人物头像",async t=>{draft=candidate;name.Text=candidate.Name;portrait=null;preview.Source=null;if(candidate.Image.Length>0){using var imageClient=new PersonSourcesClient(Proxy());portrait=await imageClient.PortraitAsync(candidate,t);var cache=Path.Combine(data.Root,"people","portraits",Convert.ToHexString(SHA256.HashData(portrait))+".jpg");Files.AtomicBytes(cache,portrait,false);preview.Source=Ui.Bitmap(cache);}note.Text="已选候选，点击保存后应用。";}))))));}}catch(InvalidOperationException e){note.Text=e.Message;}}));
        var upload=Ui.Button("导入本地头像",()=>{var file=Ui.PickFile(dialog,"图片|*.jpg;*.jpeg;*.png;*.webp");if(file is null)return;try{if(new FileInfo(file).Length>10*1024*1024)throw new ArgumentException("头像不能超过 10 MB。");portrait=JavWriter.ToJpeg(File.ReadAllBytes(file));preview.Source=Ui.Bitmap(file);draft=draft with{Source="手动补充"};}catch(Exception e)when(e is IOException or ArgumentException){note.Text="图片无法读取或过大。";}});
        var save=Ui.Button("保存人物资料",()=>Run("保存人物资料",async token=>{if(string.IsNullOrWhiteSpace(name.Text))throw new ArgumentException("请填写姓名。");var image=draft.Image;if(portrait is not null){image=Path.Combine(data.Root,"people","portraits",Convert.ToHexString(SHA256.HashData(portrait))+".jpg");Files.AtomicBytes(image,portrait,false);}else if(Uri.TryCreate(image,UriKind.Absolute,out var remote)&&remote.Scheme=="https")image="";var saved=draft with{Name=name.Text.Trim(),Image=image};Files.AtomicText(PersonFile(key),JsonSerializer.Serialize(saved),true);dialog.Close();if(activeDetailBody is not null)activeDetailBody.Content=await BuildPeopleAsync(item,token);}));
        var open=Ui.Button("打开网站检索",()=>OpenPath(source.SelectedItem.ToString() switch{"AV女優DB"=>"https://actress-db.net/actress?q="+Uri.EscapeDataString(query.Text),"成人声优 Wiki"=>"https://adult-seiyu.wikiru.jp/?cmd=search&word="+Uri.EscapeDataString(query.Text),_=>"https://bgm.tv/person_search/"+Uri.EscapeDataString(query.Text)}));
        var body=new DockPanel();var footer=Ui.Wrap(save,Ui.Button("取消",dialog.Close));DockPanel.SetDock(footer,Dock.Bottom);body.Children.Add(footer);body.Children.Add(Ui.Scroll(Ui.Col(Ui.Text("日文姓名与头像",23),Ui.Wrap(source,query,search,open),note,Ui.Text("显示姓名"),name,preview,upload,Ui.Text("来源候选",18),candidates)));dialog.Content=new Border{Padding=new Thickness(20),Child=body};dialog.Show();
    }
}
