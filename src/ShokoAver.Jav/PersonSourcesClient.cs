using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HtmlAgilityPack;
using ShokoAver.Core;
namespace ShokoAver.Jav;
public sealed record PersonProfile(string Name,string Image,string Source,string Url);
public sealed class PersonSourcesClient : IDisposable
{
    private readonly HttpClient http;
    private static readonly SemaphoreSlim gate=new(1);
    public PersonSourcesClient(Uri? proxy=null){var handler=new HttpClientHandler{AllowAutoRedirect=false};if(proxy is not null){handler.Proxy=new WebProxy(proxy);handler.UseProxy=true;}http=new(handler){Timeout=TimeSpan.FromSeconds(20)};http.DefaultRequestHeaders.UserAgent.ParseAdd("ShokoAver/0.1 (Windows desktop metadata client)");}
    public async Task<PersonProfile[]> SearchAsync(string source,string name,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(name))throw new ArgumentException("请先输入人物姓名。");
        if(source is not ("Bangumi" or "AV女優DB" or "成人声优 Wiki"))throw new ArgumentException("不支持的人物来源。");
        await gate.WaitAsync(ct);try{await Task.Delay(1000,ct);
        if(source=="Bangumi"){
            using var r=await http.PostAsJsonAsync("https://api.bgm.tv/v0/search/persons?limit=12",new{keyword=name},ct);Check(r);var json=await r.Content.ReadFromJsonAsync<JsonElement>(ct);
            return json.At("data").Rows().Select(p=>new PersonProfile(p.Text("name"),p.Text("images","medium"),source,"https://bgm.tv/person/"+p.Int("id"))).ToArray();
        }
        var url=source=="AV女優DB"?"https://actress-db.net/actress?q="+Uri.EscapeDataString(name):"https://adult-seiyu.wikiru.jp/?cmd=search&word="+Uri.EscapeDataString(name);
        using var response=await http.GetAsync(url,ct);Check(response);var html=Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(ct));return ParseHtml(source,html);
        }finally{gate.Release();}
    }
    public static PersonProfile[] ParseHtml(string source,string html)
    {
        var doc=new HtmlDocument();doc.LoadHtml(html);var list=new List<PersonProfile>();
        foreach(var a in doc.DocumentNode.SelectNodes("//a[@href]")??new HtmlNodeCollection(null)){
            var href=HtmlEntity.DeEntitize(a.GetAttributeValue("href",""));var image=a.SelectSingleNode(".//img");
            if(source=="AV女優DB"){
                if(!Uri.TryCreate(new Uri("https://actress-db.net"),href,out var uri)||uri.Host!="actress-db.net"||!System.Text.RegularExpressions.Regex.IsMatch(uri.AbsolutePath,@"^/actress/\d+$"))continue;
                var name=HtmlEntity.DeEntitize(image?.GetAttributeValue("alt","")??a.SelectSingleNode(".//h2|.//h3")?.InnerText??"").Trim();if(name.Length==0)continue;
                var pic=image?.GetAttributeValue("src","")??"";if(pic.StartsWith("http://pics.dmm.co.jp/"))pic="https://"+pic[7..];list.Add(new(name,pic,source,uri.AbsoluteUri));
            }else{
                var name=HtmlEntity.DeEntitize(a.InnerText).Trim();if(name.Length<2||name.Length>40||!href.StartsWith("?"))continue;if(href.Contains("cmd=")||href.Contains("plugin="))continue;list.Add(new(name,"",source,"https://adult-seiyu.wikiru.jp/"+href));
            }
        }return list.DistinctBy(x=>x.Url).Take(20).ToArray();
    }
    public async Task<byte[]> PortraitAsync(PersonProfile person,CancellationToken ct)
    {
        if(!Uri.TryCreate(person.Image,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!new[]{"lain.bgm.tv","pics.dmm.co.jp","actress-db.net","image.tmdb.org","adult-seiyu.wikiru.jp"}.Contains(uri.Host))throw new InvalidOperationException("头像地址不受支持，可手动导入图片。");
        using var request=new HttpRequestMessage(HttpMethod.Get,uri);request.Headers.Referrer=new Uri(person.Url);using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);Check(response);using var input=await response.Content.ReadAsStreamAsync(ct);using var output=new MemoryStream();var buffer=new byte[8192];int read;while((read=await input.ReadAsync(buffer,ct))>0){if(output.Length+read>10*1024*1024)throw new InvalidOperationException("头像过大。");output.Write(buffer,0,read);}return JavWriter.ToJpeg(output.ToArray());
    }
    private static void Check(HttpResponseMessage response){if(!response.IsSuccessStatusCode)throw new InvalidOperationException($"人物来源请求失败（HTTP {(int)response.StatusCode}）；可打开原站核对，或手动补充资料。");}
    public void Dispose()=>http.Dispose();
}
