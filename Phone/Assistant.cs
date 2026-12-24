// SPDX-License-Identifier: GPL-3.0
using System;
using System.Text;
using System.Linq;
using Android.OS;
using Android.Content;
using Android.Database;
using Uri=Android.Net.Uri;

// ADB only. No network listener or broad storage permissions.
[ContentProvider(new[]{"io.github.mengmian404.weipeiyang.assistant"},Exported=true,GrantUriPermissions=false,InitOrder=-100)]
public sealed class Assistant:ContentProvider {
    internal static volatile Reader Current;
    static readonly object gate=new();
    static string result,id;
    static int version;
    static DateTime expires;
    static WeakReference<Reader> owner;
    public override bool OnCreate()=>true;
    public override Bundle Call(string method,string arg,Bundle extras){
        if(Binder.CallingUid!=2000)throw new Java.Lang.SecurityException("ADB shell only");
        lock(gate){
            var session=Current;
            if(session==null)return Pack(Json.Write(new{ok=false,error="请在手机前台打开微北洋。"}));
            if(method=="next"){
                if(owner!=null&&owner.TryGetTarget(out var old)&&old==session&&version==session.Version&&DateTime.UtcNow<expires&&arg==id)return Chunk();
                return Pack(Json.Write(new{ok=false,error="结果已过期，请重新查询。"}));
            }
            if(method!="query"||string.IsNullOrEmpty(arg)||arg.Length>16000)throw new Java.Lang.IllegalArgumentException();
            version=session.Version;owner=new(session);
            try{
                var args=Json.Read<object[]>(Encoding.UTF8.GetString(Convert.FromBase64String(arg))).Cast<string>().ToArray();
                if(args.Any(a=>a==null))throw new ReadError("无效参数。");
                var json=session.ReadLocal(args).GetAwaiter().GetResult();
                return Pack(json);
            }catch(Exception ex){return Pack(Json.Write(new{ok=false,error=Json.Error(ex)}));}
        }
    }
    static Bundle Pack(string text){
        expires=DateTime.UtcNow.AddMinutes(1);
        result=Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
        return Chunk();
    }
    static Bundle Chunk(){
        var data=new Bundle();
        int n=Math.Min(24000,result.Length);
        data.PutString("payload",result[..n]);
        result=result[n..];id=result.Length==0?"end":Guid.NewGuid().ToString("N");
        data.PutString("cursor",id);
        return data;
    }
    public override ICursor Query(Uri u,string[] p,string s,string[] a,string order)=>null;
    public override string GetType(Uri u)=>null;
    public override Uri Insert(Uri u,ContentValues v)=>null;
    public override int Delete(Uri u,string s,string[] a)=>0;
    public override int Update(Uri u,ContentValues v,string s,string[] a)=>0;
}

