using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Map=System.Collections.Generic.Dictionary<string,object>;

static class ThreadChecks {
    static Map Row(int id,int count=0)=>new Map{{"id",id},{"nickname","示例作者"},{"content","讨论 "+id},{"post_id",77},{"sub_floor_cnt",count}};
    static Map Command(string version="")=>new Map{{"id",77},{"action","save"},{"version",version},
        {"post",new Map{{"id",77},{"type",1},{"title","分页测试"}}}};
    static Map List(params Map[] items)=>new Map{{"list",items},{"total",items.Length}};
    public static async Task Run(){
        var shelf=new DownloadShelf("discussionTest");
        var calls=new List<string>();var reports=new List<string>();
        var roots=Enumerable.Range(1,26).Select(i=>Row(i,i==1?23:i==26?12:0)).ToArray();
        roots[0]["sub_floors"]=Enumerable.Range(101,10).Select(i=>Row(i)).ToArray();
        var paused=false;
        Task<Map> Page(string url){
            calls.Add(url);
            var uri=new Uri("https://example.invalid/"+url);
            var q=HttpUtility.ParseQueryString(uri.Query);
            if(uri.AbsolutePath=="/post/replys")return Task.FromResult(List(Row(501)));
            if(q["page_size"]!="10")throw new Exception("page size");
            int n=int.Parse(q["page"]);
            if(uri.AbsolutePath=="/floors"){
                if(q["post_id"]!="77"||q["only_owner"]!="0"||n<1)throw new Exception("floor query");
                return Task.FromResult(List(roots.Skip((n-1)*10).Take(10).ToArray()));
            }
            if(q["pageBase"]!="0"||uri.AbsolutePath!="/floor/replys")throw new Exception("wire page");
            int id=int.Parse(q["floor_id"]);
            if(id!=1&&id!=26)throw new Exception("unnecessary page");
            if(paused&&n==1)throw new ReadError("test interruption",429);
            return Task.FromResult(List(Enumerable.Range(id==1?101:201,id==1?23:12).Skip(n*10).Take(10).Select(i=>Row(i)).ToArray()));
        }
        async Task<Map> Save(Map msg,CancellationToken token=default)=>(Map)await shelf.Run(msg,
            ()=>Forum.GatherDiscussion(msg,Page,token,reports.Add));
        var full=await Save(Command());
        if(full.N("count")!=62||full.N("replyTotal")!=35||full.S("discussionGap")!=""||calls.Count!=9||reports.Count<9)
            throw new Exception("count "+Json.Write(full)+" requests:"+calls.Count);
        async Task<Map> Open()=>Json.Read<Map>(Json.Write(await shelf.Run(new Map{{"action","open"},{"id",77}})));
        var body=(await Open()).Obj("body");var main=body.Rows("comments").ToArray();
        if(main.Length!=26||body.Rows("official").Single().N("id")!=501||
           !main.First().Rows("replies").Select(x=>x.N("id")).SequenceEqual(Enumerable.Range(101,23))||
           main.Last().Rows("replies").Last().N("id")!=212)throw new Exception("lost or duplicated discussion");
        var v=full.S("version");
        paused=true;
        try{await Save(Command(v));throw new Exception("partial update allowed");}catch(ReadError){}
        if((await Open()).Obj("info").S("version")!=v)throw new Exception("old version lost");
        await shelf.Run(new Map{{"action","remove"},{"id",77},{"version",v}});
        var partial=await Save(Command());
        if(partial.S("discussionGap")!="楼中楼"||partial.N("count")!=37)throw new Exception("partial flag");
        paused=false;
        var updated=await Save(Command(partial.S("version")));
        if(updated.N("count")!=62||updated.S("discussionGap")!="")throw new Exception("redownload");
        using var cancel=new CancellationTokenSource();
        cancel.Cancel();
        try{await Save(Command(updated.S("version")),cancel.Token);throw new Exception("cancel ignored");}catch(ReadError){}
        if((await Open()).Obj("info").S("version")!=updated.S("version"))throw new Exception("cancel replaced file");
        var repeat=Command();int requests=0;
        await Forum.GatherDiscussion(repeat,path=>{
            if(++requests>4)throw new Exception("pagination loop");
            return Task.FromResult(path.StartsWith("post/")?List():List(roots.Skip(1).Take(10).ToArray()));
        },default,_=>{});
        if(repeat.S("discussionGap")!="评论")throw new Exception("repeated page accepted");
        Console.Error.WriteLine("PASS full discussion: 26 floors, 35 nested replies, 1 official, partial save/retry, rollback, cancellation, duplicate pages");
    }
}
