// SPDX-License-Identifier: GPL-3.0
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

// Only HandleMessage in the local WebView can reach these operations.
static class Campus {
    internal static string Link(string key){
        switch(key){
        case "course":return "https://i.twt.edu.cn/course/";
        case "news":return "https://news.twt.edu.cn/";
        case "wiki":return "https://wiki.tjubot.cn/";
        case "library":return "https://www.lib.tju.edu.cn/";
        case "eams":return "https://classes.tju.edu.cn/";
        default:throw new ReadError("未知的校园入口。");
        }
    }
// Public study-room data uses a separate cookie-free client, without forum headers.
    static readonly HttpClient rooms=new HttpClient(new HttpClientHandler{
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
    }) {BaseAddress=new Uri("https://selfstudy.twt.edu.cn/"),Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=1000000};
    internal static async Task<object> Study(Map m,bool demo,CancellationToken token){
        string path="campus";
        int campus=m.N("campus"),building=m.N("building"),period=m.N("period");
        if(campus>0)path="campus/"+campus+"/building";
        if(building>0){
            DateTime date;
            if(period<1||period>12||!DateTime.TryParseExact(m.S("date"),"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out date))
                throw new ReadError("请选择日期和节次。");
            path="building/"+building+"/room/session/"+period+"/date/"+m.S("date");
        }
#if QA
        demo=true;
#endif
        if(demo){
            if(building>0)return new[]{new{id=1,name="101",free=true},new{id=2,name="102",free=false}};
            if(campus>0)return new[]{new{id=38,name="47楼"},new{id=39,name="58楼"},new{id=4,name="一教（44楼）"},new{id=16,name="二教（45楼、46楼）"},new{id=9,name="化（50楼）"}};
            return new[]{new{id=1,name="北洋园校区"},new{id=2,name="卫津路校区"}};
        }
        using(var response=await rooms.GetAsync(path,token).ConfigureAwait(false)){
            if(response.IsSuccessStatusCode){
                var data=Json.Read<Map>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                if(data.N("code")==10000&&data.At("data") is System.Collections.IList)return data.At("data");
            }
            throw new ReadError("自习室数据暂不可用，请稍后重试。");
        }
    }
}

partial class Forum {
    internal Task<object> Study(Map m)=>Campus.Study(m,demo,lifetime.Token);
}
