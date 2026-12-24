using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

static class DownloadChecks {
    internal static async Task Run(){
        var dir=Directory.CreateTempSubdirectory();
        var root=DownloadShelf.root;
        DownloadShelf.root=dir.FullName;
        try{
            var a=new DownloadShelf("accountA");
            var jpeg=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
            int hits=0;
            a.TestFetch=url=>{hits++;return Task.FromResult(jpeg);};
            Map Command(string action,string version="")=>Json.Read<Map>(Json.Write(new{action,id=75,version,
                post=new{id=75,type=2,title="private-title",text="hello",images=new[]{"photo.png"}},
                comments=new[]{new{text="private-comment",images=new[]{"photo.png"},replies=new[]{new{text="nested"}}}}}));
            var saved=(Map)await a.Run(Command("save"));
            if(saved.N("count")!=2||hits!=1||saved.N("images")!=1)throw new Exception("snapshot counts");
            var file=Directory.GetFiles(dir.FullName,"*.wpy",SearchOption.AllDirectories).Single();
            if(Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("private-"))throw new Exception("plaintext");
            var b=new DownloadShelf("accountB");
            if(await b.Run(Command("status"))!=null)throw new Exception("isolation");
            var again=new DownloadShelf("accountA");
            var result=Json.Read<Map>(Json.Write(await again.Run(Command("open"))));
            var image=result.Obj("body").Obj("post").Items("images").OfType<string>().Single();
            var path=new Uri(image).AbsolutePath.TrimStart('/');
            if(!again.Picture(path).bytes.SequenceEqual(jpeg))throw new Exception("picture");
            try{b.Picture(path);throw new Exception("image isolation");}catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
            again.TestFetch=_=>throw new System.Net.Http.HttpRequestException();
            var v=saved.S("version");
            try{await again.Run(Command("save",v));throw new Exception("incomplete overwrite");}catch(ReadError){}
            if(!again.Picture(path).bytes.SequenceEqual(jpeg))throw new Exception("atomic update");
            await again.Run(Command("remove",v));
            if(File.Exists(file))throw new Exception("remove");
            var missing=(Map)await again.Run(Command("save"));
            if(missing.N("missing")!=2||missing.N("images")!=0)throw new Exception("missing image");
            var updated=(Map)await a.Run(Command("save",missing.S("version")));
            if(updated.N("images")!=1)throw new Exception("redownload");
            try{await a.Run(Command("remove",missing.S("version")));throw new Exception("stale delete");}catch(ReadError){}
            Console.Error.WriteLine("PASS encrypted pictures, dedup, isolation, offline reopen, preservation, update, removal");
        }finally{DownloadShelf.root=root;dir.Delete(true);}
    }
}
