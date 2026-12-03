using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ShokoAver.Core;
namespace ShokoAver.Desktop;
public partial class MainWindow
{
    internal static JsonElement PreferredTmdbOverview(IEnumerable<JsonElement> rows) => rows
        .Where(r=>r.Text("Field")=="description"&&!string.IsNullOrWhiteSpace(r.Text("Value")))
        .Where(r=>r.Text("Language").StartsWith("ja",StringComparison.OrdinalIgnoreCase)||r.Text("Language").StartsWith("en",StringComparison.OrdinalIgnoreCase))
        .OrderBy(r=>r.Text("Language").StartsWith("ja",StringComparison.OrdinalIgnoreCase)?0:r.Text("Language")=="en-US"?1:2).FirstOrDefault();
    private static TextBox MetadataInput(string value,bool description) => new() {
        Text=value,Width=double.NaN,HorizontalAlignment=HorizontalAlignment.Stretch,
        MinHeight=description?140:76,MaxHeight=description?320:180,
        Padding=new Thickness(16,12,16,12),Margin=new Thickness(0,4,0,8),
        AcceptsReturn=description,TextWrapping=TextWrapping.Wrap,
        VerticalContentAlignment=VerticalAlignment.Top,VerticalScrollBarVisibility=ScrollBarVisibility.Auto
    };
    private static string MetadataLanguage(string code) {
        try{return CultureInfo.GetCultureInfo(code).DisplayName+" · "+code;}catch(CultureNotFoundException){return code switch {"EnglishAmerican"=>"英语 · en-US","Japanese"=>"日语 · ja","Romaji"=>"日语罗马音",_=>code};}
    }
    private async Task EditMetadataAsync(string kind,int id,CancellationToken ct)
    {
        var choices=await shoko.SendAsync($"{kind}/{id}/MetadataSources",ct:ct);
        var candidates=await shoko.SendAsync($"{kind}/{id}/MetadataSources/Candidates",ct:ct);
        var fields=kind=="Series"?new[]{("title","标题"),("description","简介"),("images","图片"),("cast","演职员"),("tags","标签"),("studios","片商 / 制作")}:new[]{("title","标题"),("description","简介")};
        var body=new StackPanel();var selectors=new Dictionary<string,ComboBox>();var edits=new Dictionary<string,TextBox>();
        var panels=new Dictionary<string,StackPanel>();var seen=new HashSet<string>();
        var window=Ui.Dialog(this,"逐字段元数据来源",Ui.Scroll(body),850,740);
        var loading=CancellationTokenSource.CreateLinkedTokenSource(ct);loading.CancelAfter(TimeSpan.FromSeconds(25));window.Closed+=(_,_)=>{loading.Cancel();loading.Dispose();};
        body.Children.Add(Ui.Text("来源偏好不会改变主身份和分集编号。",13,true));
        var loadNote=Ui.Text("正在读取 TMDB 多语种候选；可先编辑已有内容。",12,true);body.Children.Add(loadNote);
        void AddCandidate(string field,int source,string language,string value){
            if(source==1&&!new[]{"zh","en","ja","chinese","english","japanese"}.Any(prefix=>language.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)))return;
            if(string.IsNullOrWhiteSpace(value)||!panels.TryGetValue(field,out var panel)||!seen.Add(field+"|"+source+"|"+value))return;
            var choose=Ui.Button("",()=>{edits[field].Text=value;selectors[field].SelectedIndex=source+1;});
            choose.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            choose.Content=Ui.Col(Ui.Text((source==1?"TMDB":"AniDB")+" · "+MetadataLanguage(language)+" · 点击选用",12,true),Ui.Text(value,13));panel.Children.Add(choose);
        }
        foreach(var field in fields){
            var combo=Ui.Choice("跟随全局","AniDB","TMDB");var preference=choices.At(field.Item1);combo.SelectedIndex=preference.ValueKind==JsonValueKind.Number?preference.GetInt32()+1:0;selectors[field.Item1]=combo;
            body.Children.Add(Ui.Row(Ui.Text(field.Item2,17),combo));
            if(field.Item1 is not ("title" or "description"))continue;
            var row=candidates.Rows().FirstOrDefault(c=>c.Text("Field")==field.Item1);
            var edit=MetadataInput(row.Text("CustomValue"),field.Item1=="description");edits[field.Item1]=edit;
            body.Children.Add(Ui.Text("手写值（空白表示清除手写内容）",11,true));body.Children.Add(edit);
            var panel=new StackPanel();panels[field.Item1]=panel;body.Children.Add(panel);
            foreach(var c in row.At("Candidates").Rows())AddCandidate(field.Item1,c.Int("Source"),c.Text("Language"),c.Text("Value"));
        }
        body.Children.Add(Ui.Button("保存来源与手写内容",()=>Run("保存元数据来源",async t=>{
            await shoko.SendAsync($"{kind}/{id}/MetadataSources",HttpMethod.Put,selectors.ToDictionary(k=>k.Key,v=>v.Value.SelectedIndex==0?(int?)null:v.Value.SelectedIndex-1),t);
            foreach(var edit in edits)await shoko.SendAsync($"{kind}/{id}/MetadataSources/Field",HttpMethod.Put,new{Field=edit.Key,Source=selectors[edit.Key].SelectedIndex==0?(int?)null:selectors[edit.Key].SelectedIndex-1,CustomValue=edit.Value.Text},t);
            window.Close();InvalidateShokoCatalog();status.Text="来源偏好已保存，刷新媒体库可查看。";
        })));
        window.Show();
        try{
            var rows=await shoko.AllAsync($"/api/local/metadata/{kind}/{id}/translations",loading.Token);
            int Rank(string lang)=>lang.StartsWith("zh",StringComparison.OrdinalIgnoreCase)?0:lang.StartsWith("ja",StringComparison.OrdinalIgnoreCase)?1:lang.StartsWith("en",StringComparison.OrdinalIgnoreCase)?2:3;
            foreach(var row in rows.OrderBy(r=>Rank(r.Text("Language"))).ThenBy(r=>r.Text("Language")))AddCandidate(row.Text("Field"),1,row.Text("Language"),row.Text("Value"));
            loadNote.Text=rows.Length>0?"已补充 TMDB 多语种候选（中文 / 日文 / 英文优先）；点击选用后保存。":"没有可用的 TMDB 多语种候选；可继续使用已有内容或手写。";
        }catch(OperationCanceledException){loadNote.Text="多语种候选读取已取消或超时，已有内容仍可编辑和保存。";}
        catch(Exception){loadNote.Text="暂时无法读取 TMDB 多语种候选，请检查连接或 API Key。已有内容仍可编辑和保存。";}
    }
}
