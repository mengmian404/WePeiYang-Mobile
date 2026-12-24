// SPDX-License-Identifier: GPL-3.0
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using Map=System.Collections.Generic.Dictionary<string,object>;
using Uri=Android.Net.Uri;
using View=Android.Views.View;

[Activity(MainLauncher=true,Exported=true,LaunchMode=LaunchMode.SingleTask,
    WindowSoftInputMode=SoftInput.AdjustResize,
    ConfigurationChanges=ConfigChanges.Orientation|ConfigChanges.ScreenSize|ConfigChanges.KeyboardHidden|ConfigChanges.SmallestScreenSize)]
public sealed partial class MainActivity:Activity {
    const string Origin="https://local.wpy.invalid/";
    readonly Reader reader=new();
    FrameLayout root;
    WebView page;
    Bridge native;
    IValueCallback picker;
    TaskCompletionSource<bool> saving;
    byte[] pending;
    sealed class Insets:Java.Lang.Object,View.IOnApplyWindowInsetsListener {
        public WindowInsets OnApplyWindowInsets(View v,WindowInsets i) {
            if(OperatingSystem.IsAndroidVersionAtLeast(35)){
                var safe=i.GetInsets(WindowInsets.Type.SystemBars()|WindowInsets.Type.DisplayCutout()|WindowInsets.Type.Ime());
                v.SetPadding(safe.Left,safe.Top,safe.Right,safe.Bottom);
            }
            return i;
        }
    }
    partial void CheckStorage();
    protected override void OnCreate(Bundle state){
        base.OnCreate(state);CheckStorage();
        root=new FrameLayout(this);
        root.SetBackgroundColor(Android.Graphics.Color.White);
        root.SetOnApplyWindowInsetsListener(new Insets());
        Window.DecorView.SystemUiVisibility=(StatusBarVisibility)(SystemUiFlags.LightStatusBar|SystemUiFlags.LightNavigationBar);
        Window.SetStatusBarColor(Android.Graphics.Color.White);
        Window.SetNavigationBarColor(Android.Graphics.Color.White);
        page=NewBrowser();
        root.AddView(page);SetContentView(root);
        page.Settings.DomStorageEnabled=true;
        page.SetWebViewClient(new LocalClient(reader));
        page.SetWebChromeClient(new Picker(this));
        reader.Notify=Tell;reader.Platform=Platform;
        native=new Bridge(this);
        page.AddJavascriptInterface(native,"Lake");
        page.LoadUrl(Origin+"index.html");
    }
    WebView NewBrowser(){
        var view=new WebView(this);
        var s=view.Settings;
        s.AllowFileAccess=false;s.AllowContentAccess=false;s.JavaScriptEnabled=true;
        s.JavaScriptCanOpenWindowsAutomatically=false;s.MixedContentMode=MixedContentHandling.NeverAllow;
        CookieManager.Instance.SetAcceptThirdPartyCookies(view,false);
        view.ImportantForAutofill=ImportantForAutofill.NoExcludeDescendants;
        return view;
    }
    sealed class LocalClient(Reader reader):WebViewClient {
        public override bool ShouldOverrideUrlLoading(WebView view,IWebResourceRequest request)=>true;
        public override WebResourceResponse ShouldInterceptRequest(WebView v,IWebResourceRequest request){
            string url=request.Url.ToString();
            if(url.StartsWith(Origin,StringComparison.Ordinal)){
                var path=url.Substring(Origin.Length);
                if(path.StartsWith("downloads/",StringComparison.Ordinal)){
                    try{
                        var (mime,bytes)=reader.DownloadImage(path);
                        return new WebResourceResponse(mime,null,200,"OK",new System.Collections.Generic.Dictionary<string,string>{
                            {"Cache-Control","no-store"},{"X-Content-Type-Options","nosniff"}},new MemoryStream(bytes));
                    }catch{return Deny();}
                }
                string type=Path.GetExtension(path) switch{
                    ".js"=>"application/javascript",".html"=>"text/html",".css"=>"text/css",".otf"=>"font/otf",
                    ".png"=>"image/png",".jpg"=>"image/jpeg",_=>null
                };
                if(type!=null&&!path.Contains("..")&&!path.Contains('\\')&&!path.Contains('%')){
                    try{return new WebResourceResponse(type,"utf-8",Application.Context.Assets.Open("web/"+path));}
                    catch{}
                }
            }
            if(!request.IsForMainFrame && request.Url.Scheme=="https" && request.Url.Host?.EndsWith(".twt.edu.cn",StringComparison.Ordinal)==true)return null;
            return Deny();
        }
    }
    static WebResourceResponse Deny()=>new("text/plain","utf-8",403,"Forbidden",null,new MemoryStream());
    sealed class Bridge(MainActivity app):Java.Lang.Object {
        [JavascriptInterface,Java.Interop.Export("send")]
        public void Send(string msg){
            if(msg==null||msg.Length>30000000)return;
            app.RunOnUiThread(async ()=>{
                if(!app.reader.IsDisposed&&app.page.Url==Origin+"index.html")
                    app.Tell(await app.reader.Handle(msg));
            });
        }
    }
    void Tell(string json)=>RunOnUiThread(()=>{
        if(!reader.IsDisposed&&page.Url==Origin+"index.html")page.EvaluateJavascript("window.receiveNative("+json+");",null);
    });
    sealed class Value(Action<string> result):Java.Lang.Object,IValueCallback {
        public void OnReceiveValue(Java.Lang.Object v)=>result(v?.ToString());
    }
    public override void OnBackPressed(){
        page.EvaluateJavascript("window.phoneBack?.()??false",new Value(v=>{if(v!="true")MoveTaskToBack(true);}));
    }
    protected override void OnResume(){
        base.OnResume();AcademicStore.Close();page.OnResume();reader.Pause(false);Assistant.Current=reader;ResumeUpdates();
    }
    protected override void OnPause(){
        foreground=false;
        if(Assistant.Current==reader)Assistant.Current=null;
        reader.Pause(true);page.OnPause();base.OnPause();
    }
    protected override void OnDestroy(){
        updateJob?.Cancel();AcademicStore.Close();reader.Dispose();saving?.TrySetResult(false);pending=null;
        root.RemoveView(page);page.RemoveJavascriptInterface("Lake");page.Destroy();
        base.OnDestroy();
    }
    sealed class Picker(MainActivity host):WebChromeClient {
        public override bool OnShowFileChooser(WebView view,IValueCallback callback,FileChooserParams options){
            host.picker?.OnReceiveValue(null);host.picker=callback;
            var intent=new Intent(Intent.ActionOpenDocument).AddCategory(Intent.CategoryOpenable).SetType("image/*");
            intent.PutExtra(Intent.ExtraMimeTypes,new[]{"image/jpeg","image/png","image/webp"});
            try{host.StartActivityForResult(intent,7);}
            catch{host.picker=null;callback.OnReceiveValue(null);}
            return true;
        }
    }
    protected override async void OnActivityResult(int request,Result result,Intent data){
        base.OnActivityResult(request,result,data);
        var uri=result==Result.Ok&&data?.Data?.Scheme=="content"?data.Data:null;
        if(request==InstallPermission){resumeInstall=true;if(foreground)ResumeUpdates();return;}
        if(request==7){
            var cb=picker;picker=null;
            cb?.OnReceiveValue(uri==null?null:Java.Lang.Object.FromArray(new Uri[]{uri}));
        } else if(request==8&&saving!=null){
            var t=saving;var bytes=pending;saving=null;pending=null;
            if(uri==null){t.TrySetResult(false);return;}
            try{using(var stream=ContentResolver.OpenOutputStream(uri,"wt"))await stream.WriteAsync(bytes);t.TrySetResult(true);}
            catch{t.TrySetException(new ReadError("写入失败，请检查目标文件夹。"));}
        }
    }
    async Task<object> Platform(Forum owner,string op,Map msg){
        switch(op){
          case "updates":return await Updates(msg.S("action"));
          case "academics":
            var target=msg.S("target");
            if(target!="schedule"&&target!="grades"&&target!="exams"&&target!="sync")throw new ReadError("无效教务入口");
            var study=new Intent().SetClassName(this,"study.AcademicActivity");
            study.PutExtra("target",target);study.PutExtra("session",AcademicStore.Open(owner));
            StartActivity(study);return true;
          case "campusLink":
            StartActivity(new Intent(Intent.ActionView,Uri.Parse(Campus.Link(msg.S("key")))));break;
          case "copy":
            ((ClipboardManager)GetSystemService(ClipboardService)).PrimaryClip=ClipData.NewPlainText("青年湖底",msg.S("text"));break;
          case "sendText":
            if(msg.S("text").Length>100000)throw new ReadError("内容过长，请另存为文本。");
            StartActivity(Intent.CreateChooser(new Intent(Intent.ActionSend).SetType("text/plain").PutExtra(Intent.ExtraText,msg.S("text")),"分享帖子"));break;
          case "save":
            if(saving!=null)throw new ReadError("请先完成上一次保存。");
            var bytes=Encoding.UTF8.GetBytes(msg.S("text"));
            var intent=new Intent(Intent.ActionCreateDocument).AddCategory(Intent.CategoryOpenable).SetType("text/plain");
            intent.PutExtra(Intent.ExtraTitle,"青年湖底-"+msg.N("id")+".txt");
            pending=bytes;saving=new(TaskCreationOptions.RunContinuationsAsynchronously);
            try{StartActivityForResult(intent,8);return await saving.Task;}
            catch{saving=null;pending=null;throw;}
        }
        return true;
    }
}






