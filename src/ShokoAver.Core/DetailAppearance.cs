using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace ShokoAver.Core;
public sealed record DetailAppearance(string? Image=null,double Strength=.42,bool Hidden=false);
public sealed class DetailAppearanceStore(string root)
{
    private string FileFor(string key)=>Path.Combine(root,Hash(Encoding.UTF8.GetBytes(key))+".json");
    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    public DetailAppearance Read(string key){try{return JsonSerializer.Deserialize<DetailAppearance>(File.ReadAllText(FileFor(key)))??new();}catch(IOException){return new();}catch(JsonException){return new();}}
    public void Save(string key,DetailAppearance value){if(!double.IsFinite(value.Strength))throw new ArgumentException("背景强度无效。");Files.AtomicText(FileFor(key),JsonSerializer.Serialize(value with{Strength=Math.Clamp(value.Strength,.1,.8)}),true);}
    public DetailAppearance Import(string key,byte[] jpeg){var path=Path.Combine(root,"images",Hash(jpeg)+".jpg");Files.AtomicBytes(path,jpeg,false);var value=Read(key) with{Image=path,Hidden=false};Save(key,value);return value;}
    public void Reset(string key)=>Save(key,new());
}
