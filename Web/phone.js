'use strict';
window.phoneBack=()=>{
 const dialogs=[...document.querySelectorAll('dialog[open]')];
 if(dialogs.length){
  const d=document.querySelector('dialog[open]:focus-within')||dialogs.at(-1);
  if(d.dispatchEvent(new Event('cancel',{cancelable:true})))d.close();
  return true
 }
 if(main.hidden)return false;
 if(!article.hidden||feed.hidden||!$('#searchHints').hidden||!$('#filters').hidden||!$('#insideFind').hidden){
  document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape'}));return true
 }
 if(section?.cmd!=='list'||Number(section.key)!==2){openFeed('list',2);return true}
 return false
};

$('#loginUpdates').onclick=()=>mobileUpdates();
call('updates',{action:'auto'}).catch(()=>{});
login(false,true);
let updateView=0;
async function mobileUpdates(command='setting'){
 const request=++updateView;
 try{
  const state=await call('updates',{action:command});
  if(request!==updateView)return;
  const toggle=btn('启动时自动更新',()=>mobileUpdates(state.enabled?'disable':'enable'),'toggle');
  toggle.setAttribute('role','switch');toggle.setAttribute('aria-checked',String(state.enabled));
  const text=el('p','prompt',state.text);
  text.id='mobileUpdateStatus';text.setAttribute('role','status');
  const controls=[el('strong','','微北洋 · Android 独立版 v'+state.version),text,toggle,
   el('small','','启动时检查 GitHub 正式版，非计费网络下自动下载。安装前会校验安装包并请你确认。')];
  if(state.busy){
   controls.push(btn('取消更新',()=>mobileUpdates('cancel')));
  }else{
   if(state.ready)controls.push(action('安装更新',()=>call('updates',{action:'install'}).catch(e=>toast(e.message)),'link'));
   controls.push(btn(state.next&&!state.ready?'下载更新':'立即检查',()=>mobileUpdates('check'),'link'));
  }
  menu('关于与更新',controls);
  if(state.busy){
   const poll=async()=>{
    if(request!==updateView||!text.isConnected||!sheet.open)return;
    try{
     const current=await call('updates',{action:'setting'});
     if(request!==updateView||!text.isConnected||!sheet.open)return;
     if(!current.busy)return mobileUpdates();
     text.textContent=current.text;setTimeout(poll,600)
    }catch(e){text.textContent=e.message}
   };
   setTimeout(poll,450)
  }
 }catch(e){toast(e.message)}
}
