// SPDX-License-Identifier: GPL-3.0
using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

static class ReleaseChecks {
    static void Require(bool condition){if(!condition)throw new Exception("Android release check failed");}
    internal static async Task Run(string folder){
        byte[] data={1,2,3,4,5};
        string digest=Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        var example=new MobileRelease("1.4.0",data.Length,digest);
        string json=Json.Write(new{draft=false,prerelease=false,tag_name="v1.4.0",assets=new[]{
            new{name=example.FileName,state="uploaded",size=data.Length,digest="sha256:"+digest,browser_download_url=example.Url}
        }});
        Require(MobileRelease.Select(json,"1.3.0")==example);
        Require(MobileRelease.Select(json,"1.4.0")==null&&MobileRelease.Select(json,"1.10.0")==null);
        Require(MobileRelease.Select(json.Replace("false","true"),"1.3.0")==null);
        foreach(var bad in new[]{json.Replace("github.com","example.org"),json.Replace("arm64","x86"),json.Replace(digest,""),json.Replace("uploaded","starter")}){
            try{MobileRelease.Select(bad,"1.3.0");throw new Exception("Untrusted update");}
            catch(Exception e)when(e is InvalidDataException or InvalidOperationException){}
        }
        Require(!MobileRelease.Trusted(new Uri("https://github.com.example.org/"))&&!MobileRelease.Trusted(new Uri("http://github.com/")));
        string path=Path.Combine(folder,"update.apk");
        await example.Copy(new MemoryStream(data),path,_=>{},CancellationToken.None);
        foreach(var bad in new[]{new byte[4],new byte[5],new byte[6]}){
            try{await example.Copy(new MemoryStream(bad),path,_=>{},CancellationToken.None);throw new Exception("Accepted corrupt bytes");}
            catch(InvalidDataException){}
        }
        try{await example.Copy(new MemoryStream(data),path,_=>{},new CancellationToken(true));throw new Exception("Cancellation ignored");}
        catch(OperationCanceledException){}
        Require(!File.Exists(path+".part")&&File.ReadAllBytes(path).AsSpan().SequenceEqual(data));
        Console.Error.WriteLine("PASS stable Android release, version, URL, size, SHA-256, cancellation and atomic replacement");
    }
}
