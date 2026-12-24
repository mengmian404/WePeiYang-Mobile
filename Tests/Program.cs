// Windows offline fixture host. No live login or desktop session storage.
using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

Console.InputEncoding=Console.OutputEncoding=new UTF8Encoding(false);
var dir=Directory.CreateTempSubdirectory();
try{
    if(args.Length==3 && args[0]=="--verify-live"){
        using var client=MobileRelease.Client();
        var release=await MobileRelease.Latest(client,"0.0.0",default);
        if(release==null||release.VersionName!=args[1])throw new InvalidDataException("Unexpected GitHub version");
        await release.Download(client,Path.Combine(args[2],release.FileName),_=>{},default);
        Console.WriteLine("PASS public Android updater and GitHub SHA-256");
        return;
    }
    DownloadShelf.root=Path.Combine(dir.FullName,"downloads");
    await ReleaseChecks.Run(dir.FullName);
    await DownloadChecks.Run();
    await ThreadChecks.Run();
    var path=Path.Combine(dir.FullName,"demo.sqlite");
    using(var db=new Forum.Archive(path)){
        db.Control("resume");
        foreach(var query in new[]{"posts?type=0&content=&page=1","floors?post_id=8001&page=1","floor/replys?floor_id=31&page=0"})
            db.Observe(query,Examples.Response(query));
    }
    using(var db=new Forum.Archive(path)){
        foreach(var (q,s,t) in new[]{("@湖边散步","posts","窗"),("东侧","comments","长桌"),("@一只白鹭","replies","充电线")}){
            var data=Json.Read<Map>(Json.Write(db.Search(q,s,0,0,true)));
            if(!System.Text.RegularExpressions.Regex.Unescape(Json.Write(data)).Contains(t))throw new Exception("index "+s);
        }
    }
    bool auto=true;
    var r=new Reader{Notify=line=>{if(line.Contains("downloadProgress"))Console.WriteLine(line);},Platform=(_,op,msg)=>{
        if(op!="updates")return Task.FromResult<object>(true);
        if(msg.S("action")=="disable")auto=false;
        if(msg.S("action")=="enable")auto=true;
        return Task.FromResult<object>(new {version="1.4.0",enabled=auto,text="当前已是最新正式版"});
    }};
    await r.Handle(Json.Write(new{op="demo",allow=true}));
    if(!Json.Read<Map>(await r.ReadLocal(new[]{"post","8001"})).S("ok").Equals("True"))throw new Exception("read");
    if(Json.Read<Map>(await r.Handle(Json.Write(new{op="allowPublishing",allow=true}))).S("data")!="True")throw new Exception("grant");
    var preview=Json.Read<Map>(await r.ReadLocal(new[]{"prepare","comment","8001","测试评论"}));
    string id=preview.Obj("data").S("ticket");
    var send=Json.Read<Map>(await r.ReadLocal(new[]{"send",id}));
    if(send.Obj("data").S("sent")!="True")throw new Exception("comment");
    try{await r.ReadLocal(new[]{"send",id});throw new Exception("replay");}catch(ReadError){}
    await r.Handle(Json.Write(new{op="logout"}));
    if(Json.Read<Map>(await r.ReadLocal(new[]{"post","8001"})).S("ok")!="False")throw new Exception("logout");
    Console.Error.WriteLine("PASS offline index reopen, nickname / comment / reply, assistant grant, demo send, replay, logout");
    if(args.Length==1 && args[0]=="--once"){r.Dispose();return;}
    while(Console.ReadLine() is string line){
        var request=Json.Read<Map>(line);
        if(request.S("op")=="restore"){Console.WriteLine(Json.Write(new{seq=request.N("seq"),data=new{signedIn=false}}));continue;}
        if(request.S("op")=="login")throw new Exception("demo only");
        Console.WriteLine(await r.Handle(line));
    }
    r.Dispose();
}finally{dir.Delete(true);}
enum DataProtectionScope{CurrentUser}
static class ProtectedData {
    static readonly byte[] Key=RandomNumberGenerator.GetBytes(32);
    public static byte[] Protect(byte[] value,byte[] purpose,DataProtectionScope scope){
        using var aes=new AesGcm(Key,16);var b=new byte[28+value.Length];RandomNumberGenerator.Fill(b.AsSpan(0,12));
        aes.Encrypt(b.AsSpan(0,12),value,b.AsSpan(28),b.AsSpan(12,16),purpose);return b;
    }
    public static byte[] Unprotect(byte[] b,byte[] purpose,DataProtectionScope scope){
        using var aes=new AesGcm(Key,16);var value=new byte[b.Length-28];aes.Decrypt(b.AsSpan(0,12),b.AsSpan(28),b.AsSpan(12,16),value,purpose);return value;
    }
}



