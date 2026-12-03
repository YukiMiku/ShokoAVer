using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using ShokoAver.Core;

namespace ShokoAver.Desktop;
internal static class Bootstrap
{
    public static void ProtectDirectory(string root)
    {
        var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false); var inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        acl.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow)); new DirectoryInfo(root).SetAccessControl(acl);
    }
    public static string HostDirectory => Environment.GetEnvironmentVariable("SHOKOAVER_HOST") ?? Path.Combine(AppContext.BaseDirectory, "vendor", "shoko");
    public static async Task PrepareAsync(LocalData data, CancellationToken ct)
    {
        var root = Path.Combine(data.Root, "shoko"); var marker = Path.Combine(root, "shokoaver-managed.marker");
        if(!File.Exists(marker)&&File.Exists(Path.Combine(AppContext.BaseDirectory,"fresh-install.marker")))await InitializeEmptyAsync(data,root,marker,ct);
        if (!File.Exists(marker))
        {
            var seed = Environment.GetEnvironmentVariable("SHOKOAVER_SEED") ?? Path.Combine(AppContext.BaseDirectory, "seed", "shoko");
            if (!File.Exists(Path.Combine(seed, "SQLite", "JMMServer.db3"))) throw new InvalidOperationException("未找到内置资料库，请使用完整发布包或在设置中连接 Shoko。");
            await Task.Run(() => CopyTree(seed, root, ct), ct); ProtectDirectory(root);
            var database = Path.Combine(root, "SQLite", "JMMServer.db3"); using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString()); db.Open(); using var tx = db.BeginTransaction();
            using var c = db.CreateCommand(); c.Transaction = tx; c.CommandText = "SELECT ImportFolderID,ImportFolderLocation FROM ImportFolder"; using var reader = c.ExecuteReader(); var ids = new List<int>(); while (reader.Read()){var id=reader.GetInt32(0);ids.Add(id);data.Settings.PlaybackRoots[id]=reader.GetString(1);} reader.Close();
            foreach (var id in ids) { var path = Path.Combine(root, "empty-media", id.ToString()); Directory.CreateDirectory(path); c.Parameters.Clear(); c.CommandText = "UPDATE ImportFolder SET ImportFolderLocation=$p,IsWatched=0,IsDropSource=0,IsDropDestination=0 WHERE ImportFolderID=$id"; c.Parameters.AddWithValue("$p", path + Path.DirectorySeparatorChar); c.Parameters.AddWithValue("$id", id); c.ExecuteNonQuery(); }
            var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(); c.Parameters.Clear(); c.CommandText = "DELETE FROM AuthTokens; INSERT INTO AuthTokens(UserID,DeviceName,Token) SELECT JMMUserID,'ShokoAver Desktop',$t FROM JMMUser WHERE IsAdmin=1 LIMIT 1"; c.Parameters.AddWithValue("$t", token); if (c.ExecuteNonQuery() < 1) throw new InvalidDataException("副本中没有管理员账户。"); tx.Commit();
            data.Settings.Credentials = LocalData.Protect(token); data.Settings.PreviewData = true; data.Save(); File.WriteAllText(marker, "ShokoAver managed copy v1");
        }
        // D normalizes lookup tokens to lowercase. Repair only our own early
        // review token, while the managed instance is stopped.
        var saved = LocalData.Unprotect(data.Settings.Credentials);
        if (saved != saved.ToLowerInvariant())
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "SQLite", "JMMServer.db3"), Pooling = false }.ToString()); db.Open(); using var c = db.CreateCommand(); c.CommandText = "UPDATE AuthTokens SET Token=$new WHERE Token=$old AND DeviceName='ShokoAver Desktop'"; c.Parameters.AddWithValue("$old", saved); c.Parameters.AddWithValue("$new", saved.ToLowerInvariant()); if (c.ExecuteNonQuery() == 1) { data.Settings.Credentials = LocalData.Protect(saved.ToLowerInvariant()); data.Save(); }
        }
        var settingsFile = Path.Combine(root, "settings-server.json"); var settings = JsonNode.Parse(await File.ReadAllTextAsync(settingsFile, ct))!.AsObject();
        if(data.Settings.DataRoot.Length>0&&!Path.GetFullPath(data.Settings.DataRoot).Equals(root,StringComparison.OrdinalIgnoreCase)){
            var oldPrefix=Path.GetFullPath(Path.Combine(data.Settings.DataRoot,"empty-media"))+Path.DirectorySeparatorChar;
            using var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(root,"SQLite","JMMServer.db3"),Pooling=false}.ToString());db.Open();using var c=db.CreateCommand();c.CommandText="SELECT ImportFolderID,ImportFolderLocation FROM ImportFolder";using var reader=c.ExecuteReader();var changed=new List<(int Id,string Path)>();while(reader.Read()){var old=reader.GetString(1);if(old.StartsWith(oldPrefix,StringComparison.OrdinalIgnoreCase))changed.Add((reader.GetInt32(0),Path.Combine(root,"empty-media",old[oldPrefix.Length..])));}reader.Close();foreach(var item in changed){Directory.CreateDirectory(item.Path);c.Parameters.Clear();c.CommandText="UPDATE ImportFolder SET ImportFolderLocation=$p WHERE ImportFolderID=$id";c.Parameters.AddWithValue("$p",item.Path);c.Parameters.AddWithValue("$id",item.Id);c.ExecuteNonQuery();}
        }
        var listener = new TcpListener(IPAddress.Loopback, 18117); int port; try { listener.Start(); port = 18117; } catch (SocketException) { listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); port = ((IPEndPoint)listener.LocalEndpoint).Port; } finally { listener.Stop(); }
        settings["Database"]!["MySqliteDirectory"] = Path.Combine(root, "SQLite"); settings["Database"]!["DatabaseBackupDirectory"] = Path.Combine(root, "backups"); settings["Database"]!["OverrideConnectionString"] = "";
        settings["Quartz"]!["ConnectionString"] = "Data Source=" + Path.Combine(root, "SQLite", "Quartz.db3"); settings["ImagesPath"] = Path.Combine(root, "images"); settings["Web"]!["WebUIPath"] = Path.Combine(root, "webui"); settings["Web"]!["Port"] = port;
        settings["Import"]!["MediaInfoPath"] = Path.Combine(HostDirectory, "MediaInfo", "MediaInfo.exe"); settings["Import"]!["RunOnStart"] = false; settings["Import"]!["ScanDropFoldersOnStart"] = false; settings["Import"]!["AutomaticallyDeleteDuplicatesOnImport"] = false;
        foreach (var option in new[] { "MoveOnImport", "RelocateOnImport", "RenameOnImport" }) settings["Plugins"]!["Renamer"]![option] = false;
        using(var udp=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp)){udp.ExclusiveAddressUse=true;try{udp.Bind(new IPEndPoint(IPAddress.Any,settings["AniDb"]!["ClientPort"]!.GetValue<int>()));}catch(SocketException){udp.Bind(new IPEndPoint(IPAddress.Any,0));settings["AniDb"]!["ClientPort"]=((IPEndPoint)udp.LocalEndPoint!).Port;}}
        settings["AniDb"]!["MyList_DeleteType"] = "DeleteLocalOnly";
        settings["SentryOptOut"] = true; Files.AtomicText(settingsFile, settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), true);
        data.Settings.ShokoAddress = $"http://127.0.0.1:{port}/api/v3.0/"; data.Settings.DataRoot = root; data.Save();
    }
    private static async Task InitializeEmptyAsync(LocalData data,string root,string marker,CancellationToken ct)
    {
        Directory.CreateDirectory(Path.Combine(root,"SQLite"));ProtectDirectory(root);
        var dbPath=Path.Combine(root,"SQLite","JMMServer.db3");
        if(File.Exists(dbPath))throw new InvalidOperationException("检测到未完成初始化的资料库，请先备份 data 目录再处理，未覆盖原文件。");
        using(var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=dbPath,Pooling=false}.ToString())){db.Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText=await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"bootstrap","schema.sql"),ct);cmd.ExecuteNonQuery();
            cmd.CommandText="INSERT INTO JMMUser(JMMUserID,Username,Password,IsAdmin,IsAniDBUser,IsTraktUser,CanEditServerSettings) VALUES(1,'ShokoAver',$password,1,0,0,1); INSERT INTO AuthTokens(UserID,DeviceName,Token) VALUES(1,'ShokoAver Desktop',$token)";
            var token=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();cmd.Parameters.AddWithValue("$password",Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));cmd.Parameters.AddWithValue("$token",token);cmd.ExecuteNonQuery();tx.Commit();data.Settings.Credentials=LocalData.Protect(token);}
        var settings=JsonNode.Parse(FreshDefaults.Json)!;
        Files.AtomicText(Path.Combine(root,"settings-server.json"),settings.ToJsonString(),false);data.Settings.PreviewData=false;data.Save();File.WriteAllText(marker,"ShokoAver fresh install v1");
    }
    private static void CopyTree(string source, string target, CancellationToken ct) { Directory.CreateDirectory(target); foreach (var file in Directory.GetFiles(source)) { ct.ThrowIfCancellationRequested(); if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0) File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true); } foreach (var child in Directory.GetDirectories(source)) if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0) CopyTree(child, Path.Combine(target, Path.GetFileName(child)), ct); }
}
