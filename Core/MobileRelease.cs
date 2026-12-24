// SPDX-License-Identifier: GPL-3.0
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// A release may identify a version and digest, never an arbitrary download location.
internal sealed record MobileRelease(string VersionName,long Bytes,string Digest) {
    internal const string Repo="mengmian404/WePeiYang-Mobile";
    const string Api="https://api.github.com/repos/"+Repo+"/releases/latest";
    internal string FileName=>"WePeiYang-Mobile-"+VersionName+"-arm64.apk";
    internal string Url=>"https://github.com/"+Repo+"/releases/download/v"+VersionName+"/"+FileName;
    internal static MobileRelease Select(string json,string installed){
        using var document=JsonDocument.Parse(json);
        var r=document.RootElement;
        if(r.GetProperty("draft").GetBoolean()||r.GetProperty("prerelease").GetBoolean())return null;
        string tag=r.GetProperty("tag_name").GetString();
        if(!Regex.IsMatch(tag,@"\Av\d{1,6}\.\d{1,6}\.\d{1,6}\z")||
           !Version.TryParse(tag[1..],out var next)||"v"+next!=tag)throw new InvalidDataException();
        if(next<=Version.Parse(installed))return null;
        var candidate=new MobileRelease(next.ToString(),0,null);
        var a=r.GetProperty("assets").EnumerateArray().Single(x=>x.GetProperty("name").GetString()==candidate.FileName);
        long size=a.GetProperty("size").GetInt64();
        string digest=a.GetProperty("digest").GetString();
        if(size<=0||size>150*1024*1024||a.GetProperty("state").GetString()!="uploaded"||
           a.GetProperty("browser_download_url").GetString()!=candidate.Url||
           !Regex.IsMatch(digest??"",@"\Asha256:[0-9a-f]{64}\z"))throw new InvalidDataException();
        return candidate with {Bytes=size,Digest=digest[7..]};
    }
    internal static bool Trusted(Uri u)=>u.IsAbsoluteUri&&u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo==""&&
        u.Host is "api.github.com" or "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com";
    static async Task<HttpResponseMessage> Open(HttpClient client,string url,CancellationToken stop){
        Uri uri=new(url);
        for(int n=0;n<4&&Trusted(uri);n++){
            var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,stop).ConfigureAwait(false);
            if((int)response.StatusCode==200)return response;
            using(response){
                if((int)response.StatusCode is >=300 and <400 && response.Headers.Location!=null)
                    uri=new Uri(uri,response.Headers.Location);
                else throw new HttpRequestException();
            }
        }
        throw new InvalidDataException();
    }
    internal static HttpClient Client(){
        var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WePeiYang-Mobile/1");
        return client;
    }
    internal static async Task<MobileRelease> Latest(HttpClient client,string current,CancellationToken stop){
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        using var response=await Open(client,Api,limit.Token).ConfigureAwait(false);
        await response.Content.LoadIntoBufferAsync(1024*1024,limit.Token).ConfigureAwait(false);
        return Select(await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false),current);
    }
    internal async Task Download(HttpClient client,string path,Action<int> progress,CancellationToken stop){
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromMinutes(8));
        using var response=await Open(client,Url,limit.Token).ConfigureAwait(false);
        using var stream=await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
        await Copy(stream,path,progress,limit.Token).ConfigureAwait(false);
    }
    internal async Task Copy(Stream source,string path,Action<int> progress,CancellationToken stop){
        var tmp=path+".part";
        try{
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total=0;
            using(var file=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){
                byte[] buffer=new byte[81920];
                int n;
                while((n=await source.ReadAsync(buffer,stop).ConfigureAwait(false))>0){
                    total+=n;
                    if(total>Bytes)throw new InvalidDataException();
                    hash.AppendData(buffer,0,n);
                    await file.WriteAsync(buffer.AsMemory(0,n),stop).ConfigureAwait(false);
                    progress((int)(total*100/Bytes));
                }
            }
            stop.ThrowIfCancellationRequested();
            if(total!=Bytes||!Digest.Equals(Convert.ToHexString(hash.GetHashAndReset()),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            File.Move(tmp,path,true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
