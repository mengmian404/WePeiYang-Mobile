// SPDX-License-Identifier: GPL-3.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class Forum {
    // The screen may be filtered or closed. Use a fresh, unfiltered cursor for
    // the selected post and release the shared API gate between page requests.
    internal async Task GatherDownload(Map msg,CancellationToken stop,Action<string> report){
        bool first=true;
        async Task<Map> Page(string path){
            for(int attempt=0;;attempt++){
                if(!demo&&!first)await Task.Delay(220,stop).ConfigureAwait(false);
                first=false;
                try{
                    await gate.WaitAsync(stop).ConfigureAwait(false);
                    try{return await Get(path,true).ConfigureAwait(false);}
                    finally{gate.Release();}
                }catch(Exception ex)when(!stop.IsCancellationRequested&&Temporary(ex)&&attempt<2){
                    int wait=Math.Max(1<<attempt,(ex as ReadError)?.RetrySeconds??0);
                    if(wait>30)throw;
                    report($"连接中断，{wait} 秒后重试");
                    await Task.Delay(TimeSpan.FromSeconds(wait),stop).ConfigureAwait(false);
                }
            }
        }
        await GatherDiscussion(msg,Page,stop,report).ConfigureAwait(false);
    }
    static bool Temporary(Exception e)=>e is HttpRequestException or TaskCanceledException ||
        e is ReadError r&&(r.Code==408||r.Code>=500&&r.Code<600);

    internal static async Task GatherDiscussion(Map msg,Func<string,Task<Map>> getPage,CancellationToken stop,Action<string> report){
        int post=msg.N("id");
        var roots=new List<Map>();
        var official=new List<Map>();
        var jobs=new List<(Map floor,int expected)>();
        var known=new HashSet<int>();
        int children=0,expectedChildren=0;
        int reported=msg.Obj("post").N("comments");
        var gaps=new HashSet<string>();
        bool interrupted=false;
        string stage="评论";
        string Stats()=>$"{roots.Count+official.Count} 条评论 · {children} 条楼中楼";

        bool Valid(Map row)=>row.N("id")>0&&(row.N("post_id")==0||row.N("post_id")==post);
        Map ConvertRow(Map raw){
            var row=Json.Read<Map>(Json.Write(Comment(raw,1)));
            row.Remove("look");
            return row;
        }
        async Task<Map[]> Request(string path){
            stop.ThrowIfCancellationRequested();
            var data=await getPage(path).ConfigureAwait(false);
            stop.ThrowIfCancellationRequested();
            if(data.At("list") is not System.Collections.IList)throw new ReadError("讨论列表格式异常。");
            var rows=data.Rows().ToArray();
            if(rows.Length!=data.Items("list").Count()||rows.Any(x=>!Valid(x)))gaps.Add(stage);
            return rows;
        }
        void AddFloor(Map raw,List<Map> destination){
            if(!Valid(raw)||!known.Add(raw.N("id")))return;
            var floor=ConvertRow(raw);
            var replies=raw.Rows("sub_floors").Where(Valid).DistinctBy(x=>x.N("id")).Select(ConvertRow).ToList();
            children+=replies.Count;
            floor["replies"]=replies;
            destination.Add(floor);
            var expected=raw.N("sub_floor_cnt");
            expectedChildren+=Math.Max(expected,replies.Count);
            if(expected>replies.Count||raw.At("sub_floor_cnt")==null&&
                (destination==roots||replies.Count>0))jobs.Add((floor,expected));
        }
        try{
            if(msg.Obj("post").N("type")==1){
                stage="校务回复";
                report("正在读取校务回复");
                try{
                    foreach(var raw in await Request("post/replys?post_id="+post))AddFloor(raw,official);
                }catch(ReadError e)when(e.Code is 404 or 410 or 40001){gaps.Add(stage);}
            }
            stage="评论";
            for(int page=1;;page++){
                report($"评论第 {page} 页 · "+Stats());
                var rows=await Request(FloorPath(post,page,0,0));
                int before=roots.Count;
                foreach(var raw in rows)AddFloor(raw,roots);
                if(rows.Length==0)break;
                if(roots.Count==before){gaps.Add(stage);break;}
                if(rows.Length<10&&roots.Count+official.Count+expectedChildren>=reported)break;
            }
            if(reported>0&&known.Count==0)gaps.Add("评论");
            stage="楼中楼";
            for(int j=0;j<jobs.Count;j++){
                var (floor,expected)=jobs[j];
                var replies=(List<Map>)floor["replies"];
                var seen=replies.Select(x=>x.N("id")).ToHashSet();
                for(int page=1;;page++){
                    report($"楼中楼 {j+1}/{jobs.Count} · "+Stats());
                    Map[] rows;
                    try{rows=await Request(ReplyPath(floor.N("id"),page));}
                    catch(ReadError e)when(e.Code is 404 or 410 or 40001){gaps.Add(stage);break;}
                    int before=replies.Count;
                    foreach(var raw in rows){
                        if(!Valid(raw)||!seen.Add(raw.N("id")))continue;
                        replies.Add(ConvertRow(raw));children++;
                    }
                    if(rows.Length==0||rows.Length<10&&replies.Count>=expected)break;
                    // Page zero can consist entirely of the inline preview.
                    if(page>1&&before==replies.Count){gaps.Add(stage);break;}
                    if(expected>0&&replies.Count>=expected)break;
                }
                if(replies.Count<expected)gaps.Add(stage);
            }
        }catch(Exception ex)when(!stop.IsCancellationRequested&&ex is ReadError or HttpRequestException or TaskCanceledException){
            gaps.Add(stage);interrupted=true;
            if(stage!="楼中楼"&&jobs.Count!=0)gaps.Add("楼中楼");
            if(stage=="校务回复")gaps.Add("评论");
        }
        stop.ThrowIfCancellationRequested();
        // On a failed first download preserve any extra discussion already in
        // the reader. Never use the visible subset as a successful full result.
        if(interrupted||gaps.Count!=0){
            void Recover(string key,List<Map> target){
                var index=target.ToDictionary(x=>x.N("id"));
                foreach(var row in msg.Rows(key)){
                    if(!index.TryGetValue(row.N("id"),out var floor)){
                        if(known.Add(row.N("id"))){target.Add(row);children+=row.Rows("replies").Count();}
                        continue;
                    }
                    var list=(List<Map>)floor["replies"];
                    var seen=list.Select(x=>x.N("id")).ToHashSet();
                    foreach(var child in row.Rows("replies"))if(seen.Add(child.N("id"))){list.Add(child);children++;}
                }
            }
            Recover("comments",roots);Recover("official",official);
        }
        msg["comments"]=roots;msg["official"]=official;
        msg["discussionGap"]=string.Join("、",gaps);
        msg["replyTotal"]=children;
        report("正在保存图片 · "+Stats());
    }
}
