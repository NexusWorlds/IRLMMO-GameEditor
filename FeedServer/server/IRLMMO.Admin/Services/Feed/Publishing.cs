using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IRLMMO.Admin.Services.Feed;

record Levels(string WindowsMinimum, string WindowsRecommended, int? AndroidMinimum, int? AndroidRecommended, int? AndroidPublished);
record Snapshot(Release Release, Levels Levels, string Id);
static class Publishing
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static RSA OpenKey(string pem)
    {
        var key=RSA.Create();
        try
        {
            pem=pem.Trim();
            if(!pem.StartsWith("-----BEGIN PUBLIC KEY-----")||pem.Contains("PRIVATE KEY"))throw new InvalidDataException("Expected a trusted PUBLIC key.");
            key.ImportFromPem(pem);
            if(key.KeySize<2048)throw new InvalidDataException("Invalid verification key.");
            return key;
        }
        catch {key.Dispose();throw;}
    }
    static bool Digest(string s)=>s.Length==64 && s.All(char.IsAsciiHexDigitUpper);
    static Version Level(string s)
    {
        if(!Version.TryParse(s,out var v)||v.Build<0||v.Revision>=0||v.ToString()!=s)throw new InvalidDataException("Expected Windows major.minor.patch.");
        return v;
    }
    static (JsonObject Envelope,Release Data,Snapshot View) Read(string path, RSA key, bool active)
    {
        if(new FileInfo(path).Length is <1 or >16384)throw new InvalidDataException("Manifest size");
        var raw=File.ReadAllText(path);
        var doc=JsonNode.Parse(raw)!.AsObject();
        var payload=Convert.FromBase64String(doc["payload"]!.GetValue<string>());
        var sig=Convert.FromBase64String(doc["signature"]!.GetValue<string>());
        if(payload.Length>4096||!key.VerifyData(payload,sig,HashAlgorithmName.SHA256,RSASignaturePadding.Pss))
            throw new InvalidDataException("Signature does not match the trusted Windows public key.");
        var data=JsonSerializer.Deserialize<Release>(payload)!;
        if(data.Platform!="win-x64"||data.Channel!="stable"||data.Format!="windows-zip-v1"||
            !Digest(data.Sha256)||!Digest(data.TreeSha256)||data.Bytes is <1 or >1073741824 ||
            Level(data.Minimum)>Level(data.Version) ||
            data.Effects is {} fx && (!Digest(fx.Sha256)||fx.Bytes is <12 or >16777216))
            throw new InvalidDataException("Invalid Windows bundle metadata.");
        var levels=active ? doc["policy"]?.Deserialize<Levels>(Json) : null;
        levels??=new(data.Minimum,data.Version,null,null,null);
        return (doc,data,new Snapshot(data,levels,Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)))));
    }

    internal static Snapshot Inspect(string path,string keyPath,bool active=true)
    {
        using var key=OpenKey(File.ReadAllText(keyPath));
        return Read(path,key,active).View;
    }

}

record Pack(string Sha256,long Bytes);
record Release(string Version,string Minimum,string Platform,string Channel,string Sha256,long Bytes,string Format,string TreeSha256,Pack? Effects);
