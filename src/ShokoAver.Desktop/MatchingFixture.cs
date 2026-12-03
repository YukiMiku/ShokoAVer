using Microsoft.Data.Sqlite;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
public sealed partial class MainWindow
{
    // Verification only: a fabricated file in the managed copy, never real media.
    private (int Id,string Path) CreateMatchingFixture()
    {
        var root=Path.GetFullPath(data.Settings.DataRoot);
        if(!data.Settings.UseEmbedded||!File.Exists(Path.Combine(root,"shokoaver-managed.marker"))||!root.StartsWith(data.Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("verification_requires_managed_copy");
        using var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(root,"SQLite","JMMServer.db3"),Pooling=false}.ToString());db.Open();
        using var tx=db.BeginTransaction();using var c=db.CreateCommand();c.Transaction=tx;c.CommandText="SELECT ImportFolderID,ImportFolderLocation FROM ImportFolder ORDER BY ImportFolderID LIMIT 1";using var r=c.ExecuteReader();if(!r.Read())throw new InvalidOperationException("fixture_folder_missing");var folder=r.GetInt32(0);var directory=Path.GetFullPath(r.GetString(1));r.Close();
        if(!directory.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("fixture_path_not_isolated");
        var name="ShokoAver-match-"+Guid.NewGuid().ToString("N")+".mp4";var path=Path.Combine(directory,name);Directory.CreateDirectory(directory);File.WriteAllBytes(path,[1,2,3,4]);
        c.CommandText="INSERT INTO VideoLocal(Hash,CRC32,MD5,SHA1,HashSource,FileSize,IsIgnored,DateTimeUpdated,FileName,DateTimeCreated,MediaVersion,MyListID,IsVariation) VALUES($h,'','','',0,4,0,$d,$n,$d,0,0,0);SELECT last_insert_rowid();";c.Parameters.AddWithValue("$h",Guid.NewGuid().ToString("N"));c.Parameters.AddWithValue("$d",DateTime.Now);c.Parameters.AddWithValue("$n",name);var id=Convert.ToInt32(c.ExecuteScalar());
        c.Parameters.Clear();c.CommandText="INSERT INTO VideoLocal_Place(VideoLocalID,FilePath,ImportFolderID,ImportFolderType) VALUES($v,$p,$f,0)";c.Parameters.AddWithValue("$v",id);c.Parameters.AddWithValue("$p",name);c.Parameters.AddWithValue("$f",folder);c.ExecuteNonQuery();tx.Commit();return(id,path);
    }
}
