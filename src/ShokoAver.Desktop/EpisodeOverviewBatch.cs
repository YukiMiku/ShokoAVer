using System.Text.Json;
using ShokoAver.Core;
namespace ShokoAver.Desktop;
public partial class MainWindow
{
    internal sealed record OverviewBatchResult(int Japanese,int English,int Missing,int Failed);
    internal static async Task<OverviewBatchResult> SwitchEpisodeOverviewsAsync(IEnumerable<int> ids,Func<int,CancellationToken,Task<JsonElement[]>> read,Func<int,string,CancellationToken,Task> save,CancellationToken ct)
    {
        int ja=0,en=0,missing=0,failed=0;
        foreach(var id in ids.Where(id=>id>0).Distinct()){
            ct.ThrowIfCancellationRequested();
            try{
                var choice=PreferredTmdbOverview(await read(id,ct));
                if(choice.ValueKind==JsonValueKind.Undefined){missing++;continue;}
                await save(id,choice.Text("Value"),ct);
                if(choice.Text("Language").StartsWith("ja",StringComparison.OrdinalIgnoreCase))ja++;else en++;
            }catch(OperationCanceledException){throw;}
            catch(HttpRequestException){failed++;}
            catch(ShokoApiException){failed++;}
        }
        return new(ja,en,missing,failed);
    }
}
