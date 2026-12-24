// SPDX-License-Identifier: GPL-3.0
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Security.Cryptography;



using Map=System.Collections.Generic.Dictionary<string,object>;

partial class Forum {
    // The mobile app's public academic calendar. No personal token is needed.
    internal static async Task<string> TermStart(){
#if QA
        return await Task.FromResult("2026-08-31");
#else
        try{
            using(var req=new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get,"https://api.twt.edu.cn/api/semester"))
            using(var timeout=new System.Threading.CancellationTokenSource(4500)){
                await PublicConfig.Apply(req).ConfigureAwait(false);
                using(var response=await client.SendAsync(req,timeout.Token).ConfigureAwait(false)){
                    var info=Json.Read<Map>(await response.Content.ReadAsStringAsync().ConfigureAwait(false)).Obj("result");
                    string date=info.S("semesterStartAt");
                    DateTime start;
                    if(DateTime.TryParseExact(date,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None,out start)&&start.DayOfWeek==DayOfWeek.Monday)
                        return date;
                }
            }
        }catch{}
        return "";
#endif
    }
    internal Map SchoolCache(Map value=null,bool erase=false){
        if(String.IsNullOrWhiteSpace(schoolNumber))throw new ReadError("缺少账号标识，请重新登录。");
        var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WePeiYangMobile","FlutterAcademics");
#if QA
        dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-academic");
#endif
        byte[] key;
        using(var hash=SHA256.Create())key=hash.ComputeHash(Encoding.UTF8.GetBytes("WPY/EAMS/1/"+schoolNumber));
        var path=Path.Combine(dir,BitConverter.ToString(key).Replace("-","")+".bin");
        if(erase){if(File.Exists(path))File.Delete(path);return new Map();}
        if(value==null){
            if(!File.Exists(path))return new Map();
            var plain=ProtectedData.Unprotect(File.ReadAllBytes(path),key,DataProtectionScope.CurrentUser);
            try{return Json.Read<Map>(Encoding.UTF8.GetString(plain));}
            finally{Array.Clear(plain,0,plain.Length);}
        }
        var raw=Encoding.UTF8.GetBytes(Json.Write(value));
        if(raw.Length>1500000)throw new ReadError("教务数据异常，已保留原缓存。");
        Directory.CreateDirectory(dir);
        var tmp=path+"."+Guid.NewGuid().ToString("N");
        try{
            File.WriteAllBytes(tmp,ProtectedData.Protect(raw,key,DataProtectionScope.CurrentUser));
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{Array.Clear(raw,0,raw.Length);if(File.Exists(tmp))File.Delete(tmp);}
        return value;
    }
}




