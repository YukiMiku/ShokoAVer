using ShokoAver.Jav;
using System.Text.Json;

static class PeopleChecks
{
    public static async Task<int> LiveAsync()
    {
        using var client=new PersonSourcesClient(new Uri("http://127.0.0.1:7897"));
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var passed=true;
        foreach(var (source,name) in new[]{("Bangumi","宮野真守"),("AV女優DB","小野六花")})
        {
            try
            {
                var candidates=await client.SearchAsync(source,name,timeout.Token);
                var exact=candidates.FirstOrDefault(p=>p.Name==name);
                var image=exact is null?[]:await client.PortraitAsync(exact,timeout.Token);
                var ok=exact is not null&&image.Length>100;
                passed &= ok;
                Console.WriteLine(JsonSerializer.Serialize(new{Source=source,Query=name,Candidates=candidates.Length,ExactMatch=exact is not null,PortraitBytes=image.Length,Passed=ok}));
            }
            catch(Exception e){passed=false;Console.WriteLine(JsonSerializer.Serialize(new{Source=source,ErrorType=e.GetType().Name}));}
        }
        return passed?0:1;
    }
}
