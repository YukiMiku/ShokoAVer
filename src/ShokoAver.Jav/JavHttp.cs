using System.Net;

namespace ShokoAver.Jav;
internal static class JavHttp
{
    public static WebProxy? Proxy(Uri? uri)
    {
        if(uri is null)return null;var clean=new UriBuilder(uri){UserName="",Password=""}.Uri;var proxy=new WebProxy(clean);
        if(uri.UserInfo.Length>0){var pair=uri.UserInfo.Split(':',2);proxy.Credentials=new NetworkCredential(Uri.UnescapeDataString(pair[0]),pair.Length>1?Uri.UnescapeDataString(pair[1]):"");}return proxy;
    }
    public static async Task<HttpResponseMessage> SendAsync(HttpClient http,Uri target,string? search,CancellationToken ct,string? host=null,Uri? referer=null)
    {
        for(var hop=0;hop<6;hop++){
            if(target.Scheme!="https"||target.UserInfo.Length>0||target.IsLoopback||IPAddress.TryParse(target.Host,out _)||host is not null&&!target.Host.Equals(host,StringComparison.OrdinalIgnoreCase))throw new JavSourceException("unsafe_redirect");
            using var request=new HttpRequestMessage(search is null?HttpMethod.Get:HttpMethod.Post,target);
            if(referer is not null)request.Headers.Referrer=referer;
            if(search is not null)request.Content=new FormUrlEncodedContent(new Dictionary<string,string>{{"sn",search}});
            var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if((int)response.StatusCode is >=300 and <400&&response.Headers.Location is {} location){var status=response.StatusCode;target=new Uri(target,location);response.Dispose();if(status is HttpStatusCode.Moved or HttpStatusCode.Redirect or HttpStatusCode.SeeOther)search=null;continue;}
            return response;
        }throw new JavSourceException("too_many_redirects");
    }
}
