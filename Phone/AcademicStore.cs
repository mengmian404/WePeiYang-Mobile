// SPDX-License-Identifier: GPL-3.0
using Android.Content;
using Android.Database;
using Android.OS;
using System;
using Map=System.Collections.Generic.Dictionary<string,object>;
using Uri=Android.Net.Uri;

// Private, same-process channel. Nothing here is routed through the ADB assistant.
[ContentProvider(new[]{"io.github.mengmian404.weipeiyang.study"},Exported=false)]
public sealed class AcademicStore:ContentProvider {
    static readonly object gate=new();
    static Forum owner;
    static string session;
    internal static string Open(Forum forum){
        lock(gate){
            owner=forum;return session=Guid.NewGuid().ToString("N");
        }
    }
    internal static void Close(){lock(gate){owner=null;session=null;}}
    public override bool OnCreate()=>true;
    public override Bundle Call(string method,string arg,Bundle extras){
        if(Binder.CallingUid!=Android.OS.Process.MyUid())throw new Java.Lang.SecurityException();
        var b=new Bundle();
        try{
            if(method=="semester"){b.PutString("v",Forum.TermStart().GetAwaiter().GetResult());return b;}
            lock(gate){
                if(owner==null||extras?.GetString("key")!=session)return b;
                if(owner.demo){b.PutString("v",method=="read"?"{\"demo\":true}":"");return b;}
                var saved=owner.SchoolCache();
                switch(method){
                    case "read":
                        var prefs=saved.S("prefs") is string s&&s.Length>0?Json.Read<Map>(s):new Map();
                        if(owner.CampusNickname.Length>0)prefs["lakeNickname"]=owner.CampusNickname;
                        b.PutString("v",Json.Write(prefs));return b;
                    case "jar":b.PutString("v",saved.S("jar"));return b;
                    case "write":Json.Read<Map>(arg);saved["prefs"]=arg;break;
                    case "cookies":saved["jar"]=arg;break;
                    case "forget":saved.Remove("jar");break;
                    default:return b;
                }
                owner.SchoolCache(saved);b.PutString("v","ok");
            }
        }catch(Exception){b.PutString("error","无法访问本机教务缓存");}
        return b;
    }
    public override ICursor Query(Uri u,string[] p,string s,string[] a,string order)=>null;
    public override string GetType(Uri u)=>null;
    public override Uri Insert(Uri u,ContentValues v)=>null;
    public override int Delete(Uri u,string s,string[] a)=>0;
    public override int Update(Uri u,ContentValues v,string s,string[] a)=>0;
}

