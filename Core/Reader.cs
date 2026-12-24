// SPDX-License-Identifier: GPL-3.0
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Reader {
    volatile Forum active;
    volatile bool shared;
    int generation;
    internal bool IsDisposed;
    internal Action<string> Notify;
    internal Func<Forum,string,Map,Task<object>> Platform;
    volatile bool paused;
    internal void Pause(bool pause){paused=pause;var f=active;if(f!=null)f.Suspended=pause;}
    internal void Dispose(){IsDisposed=true;EndSession();}
    static string Error(string text)=>Json.Write(new{ok=false,error=text});
    internal int Version=>Volatile.Read(ref generation);
    void EndSession() {
        shared=false; SetPublishing(false); Interlocked.Increment(ref generation);
        var previous=active; active=null; if(previous!=null) previous.Close();
    }
    internal async Task<string> ReadLocal(string[] a) {
        var version=Volatile.Read(ref generation);
        var forum=active;
        if(a==null || a.Length==0 || a.Length>(a[0]=="prepare"?6:5)) return Error("参数无效。");
        if(a[0]=="status") return Json.Write(new{ok=true,session=forum!=null,demo=forum!=null && forum.demo,enabled=shared,publishing=shared&&grant!=null});
        if(forum==null || !shared) return Error("请先登录，然后在底栏 AI 中打开「Codex 读取」。");
        bool publish=a[0]=="prepare"||a[0]=="send"||a[0]=="cancel";
        var result=await (publish?PublishLocal(forum,a):forum.Read(a)).ConfigureAwait(false);
        // A completed send must report its outcome even if the grant was revoked in flight.
        if(a[0]!="send" && (version!=Volatile.Read(ref generation) || active!=forum || !shared))
            return Error("本次读取已关闭。");
        return Json.Write(new{ok=true,demo=forum.demo,source="青年湖底",data=result});
    }
    async Task<object> SignIn(string op,Map msg) {
        if(active!=null)throw new ReadError("请先退出当前账号。");
        int start=Interlocked.Increment(ref generation);
        bool restoring=op=="restore";
        var next=new Forum(op=="demo");

        try{
            if(restoring){
                try{
                    if(!await next.Restore())return new {signedIn=false};
                }catch(InvalidSession ex){
                    if(start==generation)SessionStore.Forget();
                    return new {signedIn=false,warning=ex.Message};
                }
            }else if(!next.demo)await next.Login(msg.S("account"),msg.S("password"));
            if(IsDisposed || start!=generation)throw new ReadError("登录已取消。");
            bool allow=restoring?next.SavedSharing==true:Object.Equals(msg.At("allow"),true);
            string warning="";
            if(!restoring && !next.demo){
                SessionStore.Forget();
                if(msg.S("remember")=="True"){
                    try{next.Remember(true,allow);}
                    catch(ReadError ex){warning=ex.Message;}
                }
            }
            await next.StartArchive();
            if(IsDisposed||start!=generation)throw new ReadError("登录已取消。");
            active=next;next.Suspended=paused;shared=allow;
            return new {signedIn=true,remember=next.SavedSharing.HasValue,sharing=shared,warning=warning};
        }finally{if(active!=next)next.Close();}
    }
    object SetSharing(bool allow){
        // Revoke in-flight reads immediately. Enable only after the saved preference is committed.
        shared=false;SetPublishing(false);Interlocked.Increment(ref generation);
        string warning="";
        if(active.SavedSharing.HasValue){
            try{active.Remember(true,allow);}
            catch(ReadError){
                if(allow)warning="无法保存读取授权，读取仍关闭。请检查本机存储空间和文件权限。";
                else{
                    try{
                        active.Remember(false,false);
                        warning="读取已关闭。因无法更新记录，已一并关闭自动登录。";
                    }catch(ReadError){
                        warning="本次读取已关闭，但无法更新本机记录。下次启动可能重新开启，请检查文件权限后重试。";
                    }
                }
            }
        }
        shared=allow && warning.Length==0;
        return new {sharing=shared,remember=active.SavedSharing.HasValue,warning=warning};
    }
    internal async Task<string> Handle(string json){
        int seq=0;string reply;
        try {
            var msg=Json.Read<Map>(json);
            seq=msg.N("seq"); var op=msg.S("op");
            object data=true;
            if(op=="logout"){
                bool forget=active!=null && !active.demo;
                EndSession();
                if(forget)SessionStore.Forget();
            }else if(op=="forget" && active==null){EndSession();SessionStore.Forget();}
            else if(op=="login" || op=="demo" || op=="restore")data=await SignIn(op,msg);
            else if(op=="downloads")data=await Downloads(msg);
            else if(op=="updates")data=await Platform(null,op,msg);
            else if(active==null) throw new ReadError("请重新登录。");
            else if(op=="remember"){
                bool on=msg.S("enable")=="True";
                active.Remember(on,shared);data=on;
            }
            else if(op=="share") {
                data=SetSharing(Object.Equals(msg.At("allow"),true));
            } else if(op=="allowPublishing") {
                data=SetPublishing(Object.Equals(msg.At("allow"),true));
            } else if(op=="sendText"||op=="copy"||op=="save"||op=="campusLink"||op=="academics"){
                var owner=active;
                data=await Platform(owner,op,msg);
                if(owner!=active)throw new ReadError("本次登录已结束。");
            }
            else if(op=="studyRooms"){
                var owner=active;data=await owner.Study(msg);
                if(active!=owner)throw new ReadError("本次登录已结束。");
            }
            else if(op=="read") data=await active.Read(msg.Items("args").Select(Convert.ToString).ToArray(),true);
            else if(op=="progress"){
                var owner=active;
                data=await owner.Progress(msg);
                if(active!=owner)throw new ReadError("本次登录已结束。");
            }
            else if(op=="archive"){
                var owner=active;
                data=await owner.Local(msg);
                if(active!=owner)throw new ReadError("本次登录已结束。");
            }
            else if(op=="discussionDelay"){
                // Keep pacing outside the forum gate and independent of WebView timer throttling.
#if QA
                await Task.Delay(35);
#else
                await Task.Delay(1100);
#endif
            }
            else if(op=="interact") data=await active.Interact(msg.Obj("payload"));
            else throw new ReadError("无效请求。");
            reply=Json.Write(new{seq=seq,data=data});
        } catch(Exception ex) {reply=Json.Write(new{seq=seq,error=Json.Error(ex)});}
        return reply;
    }
}







