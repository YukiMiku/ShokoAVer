using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Text.Json;
using ShokoAver.Core;
namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private readonly List<TextBlock> aniDbStatusViews=new();
    private bool checkingAniDb;
    private string aniDbStatus="尚未读取状态";
    private async Task RefreshAniDbStatusAsync()
    {
        if(checkingAniDb)return;checkingAniDb=true;
        try{var r=await shoko.SendAsync("Init/Connectivity",ct:lifetime.Token);string Flag(string key)=>r.At(key).ValueKind switch{JsonValueKind.True=>"受限",JsonValueKind.False=>"未报告限制",_=>"未知"};aniDbStatus=$"{DateTime.Now:HH:mm:ss} · 当前连接的 Shoko\nHTTP：{Flag("IsAniDBHttpBanned")} · UDP：{Flag("IsAniDBUdpBanned")}\nUDP 可达：{(r.At("IsAniDBUdpReachable").ValueKind==JsonValueKind.True?"是":"尚未确认")}\n这是服务记录的状态；未报告限制不等于已验证登录成功。";}
        catch(Exception e)when(e is ShokoApiException or HttpRequestException or OperationCanceledException){aniDbStatus="状态未知：当前服务无法提供连接状态；不能据此判断 AniDB 被限制。";}
        finally{checkingAniDb=false;foreach(var view in aniDbStatusViews)view.Text=aniDbStatus;}
    }
    private UIElement BuildAniDbStatus()
    {
        var state=Ui.Text(aniDbStatus,13,true);aniDbStatusViews.Add(state);
        var url=Ui.Input("",530);url.Tag="AniDB HTTP 服务器 URL";var note=Ui.Text("读取当前值后再修改。HTTP 适用于 AniDB 官方元数据接口；这里不填写 Shoko API 地址。",12,true);
        return Ui.Col(Ui.Text("AniDB 连接与状态",20),state,Ui.Wrap(Ui.Button("刷新状态",()=>_ = RefreshAniDbStatusAsync()),Ui.Button("读取 HTTP 服务器 URL",()=>Run("读取 AniDB 接口",async ct=>{var r=await shoko.SendAsync("Settings",ct:ct);url.Text=r.Text("AniDb","HTTPServerUrl");}))),url,Ui.Button("保存 AniDB HTTP 服务器 URL",()=>Run("保存 AniDB 接口",async ct=>{
            if(!Uri.TryCreate(url.Text.Trim(),UriKind.Absolute,out var uri)||uri.Scheme is not ("http" or "https")||uri.UserInfo.Length>0||uri.Query.Length>0||uri.Fragment.Length>0)throw new ArgumentException("请输入不含凭据、查询参数的 HTTP 或 HTTPS 接口地址。");
            await shoko.SendAsync("Settings",HttpMethod.Patch,new[]{new{op="replace",path="/AniDb/HTTPServerUrl",value=uri.AbsoluteUri.TrimEnd('/')}},ct);note.Text="已保存至当前连接的 Shoko；重启该服务后使用新地址。";
        })),note);
    }
    private void EnableImagePreview(Image image,Func<Task<string?>> path,string title)
    {
        image.Cursor=Cursors.Hand;image.ToolTip="单击放大图片";
        image.MouseLeftButtonUp+=async(_,_)=>{try{var file=await path();if(file is null)return;var full=new Image{Source=Ui.Bitmap(file,2400),Stretch=Stretch.Uniform};var dialog=Ui.Dialog(this,title+" · 图片预览",full,1050,760);dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)dialog.Close();};dialog.Show();}catch(Exception e)when(e is HttpRequestException or System.IO.IOException or OperationCanceledException){status.Text="图片暂时无法读取，请重试。";}};
    }
}
