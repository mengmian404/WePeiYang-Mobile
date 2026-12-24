// SPDX-License-Identifier: GPL-3.0
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Widget;
using Uri=Android.Net.Uri;
using FileProvider=AndroidX.Core.Content.FileProvider;

public sealed partial class MainActivity {
    const int InstallPermission=91;
    static readonly SemaphoreSlim updaterLock=new(1,1);
    CancellationTokenSource updateJob;
    bool foreground,offer,started,installing;
    string updateText="尚未检查";
    volatile int percent=-1;
    MobileRelease available;
    bool verified;
    long lastUpdateCheck;
    ISharedPreferences Preferences=>GetSharedPreferences("mobile",FileCreationMode.Private);
    string Installed=>PackageManager.GetPackageInfo(PackageName,0).VersionName;
    string UpdateFolder=>System.IO.Path.Combine(CacheDir.AbsolutePath,"updates");
    string UpdateApk=>System.IO.Path.Combine(UpdateFolder,"update.apk");
    object State()=>new{enabled=Preferences.GetBoolean("auto",true),version=Installed,
        busy=updateJob!=null||installing,ready=verified,next=available?.VersionName,
        text=percent<0?updateText:"正在下载更新 · "+percent+"%"};

    Task<object> Updates(string action){
        switch(action){
            case "auto":
                if(!started&&Preferences.GetBoolean("auto",true))CheckRelease(true);
                started=true;break;
            case "enable":case "disable":
                Preferences.Edit().PutBoolean("auto",action=="enable").Apply();
                if(action=="enable")CheckRelease(true);
                else {offer=false;updateJob?.Cancel();}
                break;
            case "check":CheckRelease(false);break;
            case "cancel":updateJob?.Cancel();break;
            case "install":if(verified&&foreground)InstallRelease();break;
            case "setting":break;
            default:throw new ReadError("未知更新操作。");
        }
        return Task.FromResult(State());
    }
    bool Metered(){
        try{return ((Android.Net.ConnectivityManager)GetSystemService(ConnectivityService)).IsActiveNetworkMetered;}
        catch{return true;}
    }
    // Android parses and verifies APK signatures. Require the same single signer
    // as this installation, including for non-official builds made from source.
    bool ValidApk(string path,MobileRelease release){
        const PackageInfoFlags flags=PackageInfoFlags.SigningCertificates;
        var current=PackageManager.GetPackageInfo(PackageName,flags);
        var next=PackageManager.GetPackageArchiveInfo(path,flags);
        if(next?.PackageName!=PackageName||next.VersionName!=release.VersionName||
           next.LongVersionCode<=current.LongVersionCode||new FileInfo(path).Length!=release.Bytes)return false;
        var mine=current.SigningInfo?.GetApkContentsSigners();
        var theirs=next.SigningInfo?.GetApkContentsSigners();
        if(mine?.Length!=1||theirs?.Length!=1||!mine[0].ToByteArray().SequenceEqual(theirs[0].ToByteArray()))return false;
        using var stream=File.OpenRead(path);
        return release.Digest.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)),StringComparison.OrdinalIgnoreCase);
    }
    async void CheckRelease(bool automatic){
        if(updateJob!=null||installing||!updaterLock.Wait(0))return;
        lastUpdateCheck=Android.OS.SystemClock.ElapsedRealtime();
        using var job=new CancellationTokenSource();
        updateJob=job;offer=false;updateText="正在检查 GitHub 正式版…";
        try{
            var stop=job.Token;
            using var client=MobileRelease.Client();
            string path=UpdateApk,version=Installed;
            Directory.CreateDirectory(UpdateFolder);
            var next=await MobileRelease.Latest(client,version,stop);
            stop.ThrowIfCancellationRequested();
            available=next;verified=false;
            if(next==null){
                updateText="当前已是最新正式版";
                if(File.Exists(path))File.Delete(path);
                return;
            }
            updateText="正在校验安装包…";
            if(!await Task.Run(()=>File.Exists(path)&&ValidApk(path,next),stop)){
                stop.ThrowIfCancellationRequested();
                if(File.Exists(path))File.Delete(path);
                if(automatic&&Metered()){
                    updateText="发现 v"+next.VersionName+"，当前网络可能计费";
                    offer=true;return;
                }
                percent=0;
                await Task.Run(()=>next.Download(client,path,n=>percent=n,stop),stop);
                stop.ThrowIfCancellationRequested();
                percent=-1;
                if(!await Task.Run(()=>ValidApk(path,next),stop)){
                    File.Delete(path);throw new InvalidDataException();
                }
            }
            stop.ThrowIfCancellationRequested();
            updateText="v"+next.VersionName+" 已下载并通过校验";
            verified=true;offer=true;
        }catch(Exception e){
            updateText=job.IsCancellationRequested?"已取消更新":
                e is InvalidDataException?"安装包或签名校验失败，已停止更新":
                e is IOException?"无法保存更新，请检查存储空间后重试":
                "获取更新失败，请检查 GitHub 连接后重试";
        }finally{
            percent=-1;updateJob=null;updaterLock.Release();ShowOffer();
        }
    }
    void ShowOffer(){
        if(!offer||!foreground||IsFinishing||reader.IsDisposed||available==null)return;
        offer=false;
        bool ready=verified;
        var next=available;
        var dialog=new AlertDialog.Builder(this)
            .SetTitle("微北洋独立版 v"+next.VersionName)
            .SetMessage(ready?"更新包已下载并通过签名校验。请先保存草稿，安装时应用将关闭。":
                "当前网络可能计费。安装包约 "+Math.Ceiling(next.Bytes/1048576d)+" MB，是否现在下载？")
            .SetNegativeButton("稍后",(_,_)=>{})
            .SetPositiveButton(ready?"安装更新":"下载更新",(_,_)=>{
                if(available!=next||!foreground)return;
                if(ready)InstallRelease();else CheckRelease(false);
            }).Create();
        dialog.Show();
    }
    void UpdateMessage(string text){
        updateText=text;
        if(foreground)Toast.MakeText(this,text,ToastLength.Long).Show();
    }
    async void InstallRelease(){
        if(!verified||available==null||installing||updateJob!=null||!foreground)return;
        installing=true;
        try{
            if(!PackageManager.CanRequestPackageInstalls()){
                UpdateMessage("请允许此来源安装应用，返回后确认更新。");
                StartActivityForResult(new Intent(Android.Provider.Settings.ActionManageUnknownAppSources,
                    Uri.Parse("package:"+PackageName)),InstallPermission);
                return;
            }
            string path=UpdateApk;
            var target=available;
            if(!await Task.Run(()=>File.Exists(path)&&ValidApk(path,target))){
                verified=false;UpdateMessage("安装包已变化，请重新检查更新。");return;
            }
            if(!foreground||reader.IsDisposed||IsFinishing)return;
            var uri=FileProvider.GetUriForFile(this,PackageName+".updates",new Java.IO.File(path));
            var intent=new Intent(Intent.ActionView).SetDataAndType(uri,"application/vnd.android.package-archive")
                .AddFlags(ActivityFlags.GrantReadUriPermission);
            updateText="v"+target.VersionName+" 已就绪，可再次安装";
            StartActivity(intent);
        }catch{UpdateMessage("无法启动系统安装程序，请在「关于与更新」里重试。");}
        finally{installing=false;}
    }
    bool resumeInstall;
    void ResumeUpdates(){
        foreground=true;
        if(resumeInstall){
            resumeInstall=false;
            if(PackageManager.CanRequestPackageInstalls())InstallRelease();
            else UpdateMessage("尚未允许安装，可稍后在「关于与更新」里重试。");
        }else if(started&&!offer&&Preferences.GetBoolean("auto",true)&&
                 (Android.OS.SystemClock.ElapsedRealtime()-lastUpdateCheck>=1800000||
                  (available!=null&&!verified&&!Metered()&&Android.OS.SystemClock.ElapsedRealtime()-lastUpdateCheck>=60000))){
            CheckRelease(true);
        }else ShowOffer();
    }
}
