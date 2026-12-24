// SPDX-License-Identifier: GPL-3.0
package study;

import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.view.View;
import android.webkit.*;
import android.widget.*;
import java.util.concurrent.*;
import io.flutter.embedding.android.FlutterActivity;
import io.flutter.embedding.engine.FlutterEngine;
import io.flutter.plugin.common.MethodChannel;
import org.json.JSONObject;

public final class AcademicActivity extends FlutterActivity {
    private static final Uri STORE=Uri.parse("content://io.github.mengmian404.weipeiyang.study");
    private static final String EAMS="https://classes.tju.edu.cn/eams/courseTableForStd!index.action";
    private static final String CAS="https://sso.tju.edu.cn/cas/login";
    private final ExecutorService worker=Executors.newSingleThreadExecutor();
    private WebView login;
    private LinearLayout panel;
    private MethodChannel.Result auth,save;
    private byte[] png;
    private boolean remember;
    private String storage(String op,String data){
        Bundle in=new Bundle();in.putString("key",getIntent().getStringExtra("session"));
        Bundle out=getContentResolver().call(STORE,op,data,in);
        if(out==null||out.getString("v")==null)throw new IllegalStateException();
        return out.getString("v");
    }
    @Override public void configureFlutterEngine(FlutterEngine engine){
        new MethodChannel(engine.getDartExecutor().getBinaryMessenger(),"com.twt.service/widget")
          .setMethodCallHandler((call,r)->r.success(null));
        new MethodChannel(engine.getDartExecutor().getBinaryMessenger(),"io.github.mengmian404/academics")
          .setMethodCallHandler((call,r)->{
            switch(call.method){
            case "route":r.success(getIntent().getStringExtra("target"));return;
            case "toast":Toast.makeText(this,String.valueOf(call.arguments),Toast.LENGTH_SHORT).show();r.success(null);return;
            case "saveImage":
                if(save!=null){r.success(false);return;}
                png=(byte[])call.arguments;save=r;
                try{startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).setType("image/png")
                    .addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_TITLE,"微北洋课表.png"),91);}
                catch(Exception e){png=null;save=null;r.success(false);}return;
            case "connect":
                if(auth!=null){r.error("busy","正在同步",null);return;}
                auth=r;
                worker.execute(()->{
                    try{
                        JSONObject prefs=new JSONObject(storage("read",null));
                        remember=prefs.optBoolean("remember",true);
                        JSONObject jar=new JSONObject();
                        if(remember&&!"force".equals(call.arguments)){
                            String text=storage("jar",null);
                            if(!text.isEmpty())jar=new JSONObject(text);
                        }
                        final JSONObject retained=jar;
                        runOnUiThread(()->{if(auth!=null)openSchool(retained,!"auto".equals(call.arguments));});
                    }catch(Exception ex){runOnUiThread(()->endLogin(null));}
                });return;
            case "write":case "read":case "semester":case "forget":
                worker.execute(()->{
                  try{
                    String text=storage(call.method,(String)call.arguments);
                    runOnUiThread(()->r.success(text));
                  }catch(Exception ex){runOnUiThread(()->r.error("store","教务缓存暂不可用",null));}
                });return;
            default:r.notImplemented();
            }
          });
    }
    @Override public void onActivityResult(int request,int code,Intent intent){
        if(request!=91){super.onActivityResult(request,code,intent);return;}
        if(save==null)return;
        MethodChannel.Result result=save;save=null;byte[] bytes=png;png=null;
        if(code!=RESULT_OK||intent==null||intent.getData()==null||!"content".equals(intent.getData().getScheme())){result.success(false);return;}
        worker.execute(()->{
            try(java.io.OutputStream stream=getContentResolver().openOutputStream(intent.getData(),"wt")){
                stream.write(bytes);runOnUiThread(()->result.success(true));
            }catch(Exception e){runOnUiThread(()->result.success(false));}
        });
    }
    private static boolean valid(Uri uri){
        return uri!=null&&"https".equals(uri.getScheme())&&(uri.getPort()==-1||uri.getPort()==443)&&uri.getUserInfo()==null
            &&("classes.tju.edu.cn".equals(uri.getHost())||"sso.tju.edu.cn".equals(uri.getHost()));
    }
    private String selectCookies(String url){
        String cookies=CookieManager.getInstance().getCookie(url);
        if(cookies==null)return "";
        StringBuilder allowed=new StringBuilder();
        for(String pair:cookies.split(";")){
            String part=pair.trim();
            if(part.startsWith("JSESSIONID=")||url.equals(CAS)&&(part.startsWith("CASTGC=")||part.startsWith("TGC="))){
                if(allowed.length()>0)allowed.append("; ");
                allowed.append(part);
            }
        }
        return allowed.toString();
    }
    private void restoreCookies(String url,String cookies){
        for(String part:cookies.split(";"))if(!part.trim().isEmpty())
            CookieManager.getInstance().setCookie(url,part.trim()+"; Secure; HttpOnly; Path="+(url.equals(EAMS)?"/eams":"/cas"));
    }
    private void openSchool(JSONObject jar,boolean interactive){
        if(isFinishing()||isDestroyed())return;
        panel=new LinearLayout(this);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setFitsSystemWindows(true);
        panel.setBackgroundColor(0xffffffff);
        Button cancel=new Button(this);cancel.setText("取消  ·  天津大学统一认证");
        cancel.setOnClickListener(v->endLogin(null));panel.addView(cancel);
        WebView view=new WebView(this);login=view;
        view.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        view.getSettings().setJavaScriptEnabled(true);view.getSettings().setDomStorageEnabled(true);
        view.getSettings().setAllowFileAccess(false);view.getSettings().setAllowContentAccess(false);
        view.getSettings().setUseWideViewPort(true);view.getSettings().setLoadWithOverviewMode(true);
        view.getSettings().setBuiltInZoomControls(true);view.getSettings().setDisplayZoomControls(false);
        view.getSettings().setCacheMode(WebSettings.LOAD_NO_CACHE);
        view.getSettings().setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        CookieManager.getInstance().setAcceptThirdPartyCookies(view,false);
        panel.addView(view,new LinearLayout.LayoutParams(-1,0,1));
        panel.setVisibility(View.INVISIBLE);
        addContentView(panel,new android.view.ViewGroup.LayoutParams(-1,-1));
        view.setWebViewClient(new WebViewClient(){
            @Override public boolean shouldOverrideUrlLoading(WebView v,WebResourceRequest req){return !valid(req.getUrl());}
            @Override public WebResourceResponse shouldInterceptRequest(WebView v,WebResourceRequest req){
                Uri uri=req.getUrl();
                if(valid(uri)||(!req.isForMainFrame()&&"https".equals(uri.getScheme())&&uri.getHost()!=null&&uri.getHost().endsWith(".tju.edu.cn")))return null;
                return new WebResourceResponse("text/plain","UTF-8",new java.io.ByteArrayInputStream(new byte[0]));
            }
            @Override public void onReceivedError(WebView v,WebResourceRequest req,WebResourceError err){
                if(req.isForMainFrame()&&login==v)endLogin(null);
            }
            @Override public void onPageFinished(WebView v,String url){
                if(v!=login||!url.equals(v.getUrl())||!valid(Uri.parse(url)))return;
                if(url.startsWith("https://sso.tju.edu.cn/")){
                    v.postDelayed(()->{
                        if(v!=login||!url.equals(v.getUrl()))return;
                        if(!interactive){endLogin(null);return;}
                        panel.setVisibility(View.VISIBLE);cancel.setText("取消  ·  sso.tju.edu.cn");
                    },950);
                }else if(url.startsWith("https://classes.tju.edu.cn/eams/")){
                    String session=selectCookies(EAMS);
                    if(session.isEmpty()){endLogin(null);return;}
                    try{
                        String text=new JSONObject().put("eams",session).put("cas",selectCookies(CAS)).toString();
                        worker.execute(()->{try{storage(remember?"cookies":"forget",text);}catch(Exception ignored){}});
                        endLogin(session);
                    }catch(Exception e){endLogin(null);}
                }
            }
        });
        CookieManager.getInstance().removeAllCookies(removed->{
            if(login!=view)return;
            restoreCookies(EAMS,jar.optString("eams"));restoreCookies(CAS,jar.optString("cas"));
            view.loadUrl(EAMS);
        });
        view.postDelayed(()->{if(view==login)endLogin(null);},interactive?240000:22000);
    }
    private void endLogin(String value){
        if(login!=null){
            WebView old=login;login=null;old.stopLoading();
            panel.removeView(old);((android.view.ViewGroup)panel.getParent()).removeView(panel);panel=null;
            old.destroy();CookieManager.getInstance().removeAllCookies(null);
        }
        MethodChannel.Result result=auth;auth=null;
        if(result!=null)result.success(value);
    }
    @Override public void onBackPressed(){if(auth!=null){endLogin(null);return;}super.onBackPressed();}
    @Override protected void onDestroy(){endLogin(null);worker.shutdown();super.onDestroy();}
}
