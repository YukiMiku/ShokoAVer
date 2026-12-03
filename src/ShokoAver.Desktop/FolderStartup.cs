using System.IO;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    private string FolderSnapshotPath => Path.Combine(data.Root,"cache","import-folders.json");
    private JsonElement[] ReadFolderSnapshot()
    {
        // Read the local catalogue only; never enumerate media drives at startup.
        var database=Path.Combine(data.Root,"shoko","SQLite","JMMServer.db3");
        if(File.Exists(database))try
        {
            using var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=database,Mode=SqliteOpenMode.ReadOnly,Pooling=false,DefaultTimeout=1}.ToString());db.Open();
            using var query=db.CreateCommand();query.CommandText="SELECT ImportFolderID,ImportFolderName,ImportFolderLocation,IdentityState,IdentitySource,IdentityProviderID,IdentitySeriesID,IsWatched FROM ImportFolder ORDER BY ImportFolderName";
            using var reader=query.ExecuteReader();var rows=new List<JsonElement>();
            while(reader.Read())rows.Add(JsonSerializer.SerializeToElement(new{ID=reader.GetInt32(0),Name=reader.GetString(1),Path=reader.GetString(2),IdentityState=reader.IsDBNull(3)?0:reader.GetInt32(3),IdentitySource=reader.IsDBNull(4)?0:reader.GetInt32(4),IdentityProviderID=reader.IsDBNull(5)?0:reader.GetInt32(5),IdentitySeriesID=reader.IsDBNull(6)?0:reader.GetInt32(6),WatchForNewFiles=reader.GetInt32(7)==1}));
            return rows.ToArray();
        }
        catch(SqliteException){ }
        try{return JsonSerializer.Deserialize<JsonElement[]>(File.ReadAllText(FolderSnapshotPath))??[];}
        catch(Exception e)when(e is IOException or JsonException){return [];}
    }
    private async Task ScanAnimeFolderAsync(int id,CancellationToken ct)
    {
        await shoko.SendAsync($"/api/local/folders/{id}/scan",HttpMethod.Post,ct:ct);
        InvalidateShokoCatalog();
    }
}
