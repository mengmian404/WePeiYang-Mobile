// SPDX-License-Identifier: GPL-3.0
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class Forum {
    internal DownloadShelf Downloads => DownloadStore(lifetime.Token);
    internal DownloadShelf DownloadStore(CancellationToken stop)=>new(demo ? "sample" : DownloadShelf.Account(schoolNumber),demo,stop);
    internal CancellationToken DownloadLifetime=>lifetime.Token;
    internal static string DownloadImageUrl(string value)=>SafeImage(value);
}

// One atomic file per user-selected post. Entries are encrypted separately so that
// listing a shelf or viewing a single picture does not load the whole discussion.
sealed class DownloadShelf {
    const int MB=1024*1024, ImageLimit=12*MB;
    static readonly HttpClient photos=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
        Timeout=TimeSpan.FromSeconds(14),MaxResponseContentBufferSize=ImageLimit
    };
    static readonly SemaphoreSlim writes=new(1,1);
#if ANDROID
    static readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WePeiYangMobile","Downloads");
#else
    internal static string root;
    internal Func<string,Task<byte[]>> TestFetch;
#endif
    readonly string folder;
    readonly bool demo;
    readonly CancellationToken stop;
    internal static string Account(string school){
        if(string.IsNullOrWhiteSpace(school))throw new ReadError("请先登录原账号，再查看我的下载。");
        return "school/"+school;
    }
    public DownloadShelf(string owner,bool demo=false,CancellationToken stop=default){
        this.demo=demo;this.stop=stop;
        var key=SHA256.HashData(Encoding.UTF8.GetBytes("wpy/download/v1/"+owner));
        folder=Path.Combine(root,Convert.ToHexString(key));
    }
    string FileFor(int id)=>Path.Combine(folder,id+".wpy");
    byte[] Purpose(int id,string name)=>Encoding.UTF8.GetBytes("wpy/download/v1/"+Path.GetFileName(folder)+"/"+id+"/"+name);
    void Write(ZipArchive z,int id,string name,byte[] raw){
        var cipher=ProtectedData.Protect(raw,Purpose(id,name),DataProtectionScope.CurrentUser);
        using var stream=z.CreateEntry(name,CompressionLevel.NoCompression).Open();
        stream.Write(cipher);
    }
    byte[] Read(ZipArchive z,int id,string name){
        var entry=z.GetEntry(name);
        if(entry==null||entry.Length>ImageLimit+128)throw new InvalidDataException();
        using var stream=entry.Open();
        var cipher=new byte[(int)entry.Length];stream.ReadExactly(cipher);
        return ProtectedData.Unprotect(cipher,Purpose(id,name),DataProtectionScope.CurrentUser);
    }
    ZipArchive Open(int id)=>new(new FileStream(FileFor(id),FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete),ZipArchiveMode.Read);
    Map Info(ZipArchive z,int id,string name="info")=>Json.Read<Map>(Encoding.UTF8.GetString(Read(z,id,name)));
    static string Mime(byte[] b){
        if(b.Length<12)return null;
        if(b[0]==255&&b[1]==216&&b[2]==255)return "image/jpeg";
        if(b.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))return "image/png";
        var tag=Encoding.ASCII.GetString(b,0,12);
        if(tag.StartsWith("GIF87a")||tag.StartsWith("GIF89a"))return "image/gif";
        if(tag.StartsWith("RIFF")&&tag.EndsWith("WEBP"))return "image/webp";
        if(tag.EndsWith("ftypavif"))return "image/avif";
        return null;
    }
    internal (string mime,byte[] bytes) Picture(string path){
        var a=path.Split('/');
        if(a.Length!=4||a[0]!="downloads"||!int.TryParse(a[1],out int id)||id<=0||
            !Guid.TryParseExact(a[2],"N",out _)||!int.TryParse(a[3],out int i)||i<0)throw new InvalidDataException();
        using var z=Open(id);
        if(Info(z,id).S("version")!=a[2])throw new InvalidDataException();
        var bytes=Read(z,id,"image"+i);
        return (Mime(bytes)??throw new InvalidDataException(),bytes);
    }
    async Task<byte[]> Fetch(string source,CancellationToken cancel){
        const string jpg="data:image/jpeg;base64,";
        if(demo&&source.StartsWith(jpg)&&source.Length<3*MB)return Convert.FromBase64String(source.Substring(jpg.Length));
        var url=Forum.DownloadImageUrl(source);
        if(url==""||demo)return null;
#if !ANDROID
        if(TestFetch!=null)return await TestFetch(url);
#endif
        return await photos.GetByteArrayAsync(url,cancel).ConfigureAwait(false);
    }
    async Task<Map> Save(int id,Map msg,Func<Task> prepare){
        var post=msg.Obj("post");
        if(post==null||post.N("id")!=id||post.At("type")==null)throw new ReadError("请先打开帖子。");
        string version=Guid.NewGuid().ToString("N");
        var path=FileFor(id);
        var updating=File.Exists(path);
        if(updating){
            using var old=Open(id);
            if(Info(old,id).S("version")!=msg.S("version"))throw new ReadError("已有下载，请重新打开帖子后确认更新。");
        }
        if(prepare!=null)await prepare().ConfigureAwait(false);
        var gap=msg.S("discussionGap");
        if(updating&&gap!="")throw new ReadError(gap+"未下全，已保留原下载。请稍后重试。");
        Directory.CreateDirectory(folder);
        var tmp=path+".part";
        using var timer=CancellationTokenSource.CreateLinkedTokenSource(stop);
        timer.CancelAfter(TimeSpan.FromSeconds(90));
        var sources=new Dictionary<string,int>();
        int missing=0,bytes=0,images=0,count=0;
        async Task Collect(ZipArchive archive,Map row){
            var local=new List<string>();
            foreach(string src in row.Items("images").OfType<string>()){
                stop.ThrowIfCancellationRequested();
                if(!sources.TryGetValue(src,out var index)){
                    index=-1;
                    if(sources.Count<48&&bytes<64*MB&&!timer.IsCancellationRequested){
                        byte[] raw=null;
                        var source=demo&&msg.Obj("demoPics").S(src)!=""?msg.Obj("demoPics").S(src):src;
                        try{raw=await Fetch(source,timer.Token).ConfigureAwait(false);}
                        catch(Exception e) when(e is HttpRequestException or OperationCanceledException or FormatException or IOException){}
                        if(raw!=null&&raw.Length<=ImageLimit&&bytes+raw.Length<=64*MB&&Mime(raw)!=null){
                            index=images++;bytes+=raw.Length;
                            Write(archive,id,"image"+index,raw);
                        }
                    }
                    sources[src]=index;
                }
                if(index<0){missing++;continue;}
                local.Add("https://local.wpy.invalid/downloads/"+id+"/"+version+"/"+index);
            }
            row["images"]=local.ToArray();
            row.Remove("look");
        }
        Map info;
        try{
            using(var output=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){
                using(var archive=new ZipArchive(output,ZipArchiveMode.Create,true)){
                    await Collect(archive,post);
                    foreach(var c in msg.Rows("official").Concat(msg.Rows("comments"))){
                        count++;await Collect(archive,c);
                        foreach(var r in c.Rows("replies")){count++;await Collect(archive,r);}
                    }
                    if(updating&&missing!=0)throw new ReadError("图片未下全，已保留原下载。");
                    var body=Json.Write(new{post,comments=msg.Rows("comments"),official=msg.Rows("official"),sample=demo&&id==8001});
                    var data=Encoding.UTF8.GetBytes(body);
                    if(data.Length>ImageLimit)throw new ReadError("讨论文本超过单帖存储上限，未覆盖已有副本。");
                    Write(archive,id,"body",data);
                    var title=post.S("title").Trim();
                    if(title=="")title=post.S("text").Trim();
                    info=new Map{{"id",id},{"version",version},{"title",string.Concat(title.EnumerateRunes().Take(100))},
                        {"author",post.S("author")},{"saved",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()},
                        {"images",images+(demo&&id==8001?3:0)},{"missing",missing},{"count",count},
                        {"discussionGap",gap},{"autoDiscussion",prepare!=null},{"replyTotal",msg.N("replyTotal")}};
                    Write(archive,id,"info",Encoding.UTF8.GetBytes(Json.Write(info)));
                }
                output.Flush(true);
            }
            stop.ThrowIfCancellationRequested();
            File.Move(tmp,path,true);
            return info;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }

    internal async Task<object> Run(Map msg,Func<Task> prepare=null){
        string action=msg.S("action");
        int id=msg.N("id");
        try{
            if(action=="list"){
                var rows=new List<Map>();
                if(Directory.Exists(folder))foreach(var path in Directory.EnumerateFiles(folder,"*.wpy")){
                    if(!int.TryParse(Path.GetFileNameWithoutExtension(path),out int n))continue;
                    try{
                        using var z=Open(n);var row=Info(z,n);row["size"]=new FileInfo(path).Length;rows.Add(row);
                    }catch(Exception){if(File.Exists(path))rows.Add(new Map{{"id",n},{"broken",true},{"title","本地文件无法读取"}});}
                }
                return rows.OrderByDescending(x=>Convert.ToInt64(x.At("saved"))).ToArray();
            }
            if(id<=0)throw new ReadError("无效帖号。");
            if(action=="open"||action=="status"){
                if(action=="status"&&!File.Exists(FileFor(id)))return null;
                using var z=Open(id);
                var info=Info(z,id);
                if(action=="status")return info;
                return new{info,body=Info(z,id,"body")};
            }
            if(action!="save"&&action!="remove")throw new ReadError("未知下载操作。");
            if(!await writes.WaitAsync(0,stop))throw new ReadError("正在保存其他帖子，请稍后再试。");
            try{
                if(action=="save")return await Save(id,msg,prepare);
                var file=FileFor(id);
                if(File.Exists(file)){
                    Map info=null;
                    try{using var z=Open(id);info=Info(z,id);}catch(Exception)when(msg.S("broken")=="True"){}
                    if(info!=null&&info.S("version")!=msg.S("version"))throw new ReadError("下载已更新，请重新打开后再移除。");
                    File.Delete(file);
                }
                return true;
            }finally{writes.Release();}
        }catch(OperationCanceledException)when(stop.IsCancellationRequested){throw new ReadError("已取消下载。");}
        catch(ReadError){throw;}
        catch(Exception){throw new ReadError("无法处理本机下载，请检查存储空间或文件是否可读。");}
    }
}

sealed partial class Reader {
    CancellationTokenSource downloading;
    int downloadingId;
    DownloadShelf Shelf(Forum owner){
        if(owner!=null)return owner.Downloads;
        // A remembered login still identifies the local account when there is no network.
        return new DownloadShelf(DownloadShelf.Account(SessionStore.Load().S("school")));
    }
    internal (string mime,byte[] bytes) DownloadImage(string path)=>Shelf(active).Picture(path);
    async Task<object> Downloads(Map msg){
        var owner=active;
        if(owner==null&&msg.S("action")!="list"&&msg.S("action")!="open")throw new ReadError("请先登录。");
        var version=Version;
        object result;
        if(msg.S("action")=="cancel"){
            if(downloadingId==msg.N("id"))downloading?.Cancel();
            return true;
        }
        if(msg.S("action")=="save"){
            if(downloading!=null)throw new ReadError("已有帖子正在下载。");
            using var job=CancellationTokenSource.CreateLinkedTokenSource(owner.DownloadLifetime);
            downloading=job;
            int id=downloadingId=msg.N("id");
            void Report(string text){
                if(active==owner&&!job.IsCancellationRequested)
                    Notify?.Invoke(Json.Write(new{downloadProgress=new{id,text}}));
            }
            try{
                result=await Task.Run(()=>owner.DownloadStore(job.Token).Run(msg,
                    ()=>owner.GatherDownload(msg,job.Token,Report)));
            }finally{downloading=null;downloadingId=0;}
        }else result=await Task.Run(()=>Shelf(owner).Run(msg));
        if(owner!=active||version!=Version)throw new ReadError("登录状态已变化。");
        return result;
    }
}

