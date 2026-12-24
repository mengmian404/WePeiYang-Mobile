// SPDX-License-Identifier: GPL-3.0
'use strict';
paths.download='M12 3v12m-5-5 5 5 5-5M4 15v4a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-4';
paths.stored='M5 12l5 5L20 6';
const shelf=$('#downloads'),shelfContent=$('#shelfContent');
const downloadCall=(action,args={})=>call('downloads',{action,...args});
const downloadDate=ms=>new Date(ms).toLocaleString('zh-CN',{year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',hour12:false});
const downloadStats=x=>x.images+' 张图 · '+(x.autoDiscussion?
 (x.count-x.replyTotal)+' 条评论 · '+x.replyTotal+' 条楼中楼':x.count+' 条讨论 · 旧版副本')+
 (x.discussionGap?' · '+x.discussionGap+'未下全':'')+(x.missing?' · '+x.missing+' 张图未下载':'');
let savingId=0,shelfVersion=0,shelfItem=null,shelfFilter='',shelfOffset=0;
const downloadRun=$('#downloadRun'),cancelDownload=$('#downloadRun button');
function downloadProgress({id,text}){
 if(savingId===id&&!cancelDownload.disabled)$('#downloadRun span').textContent='#MP'+id+'　'+text
}
cancelDownload.onclick=async()=>{
 if(!savingId)return;
 cancelDownload.disabled=true;$('#downloadRun span').textContent='正在取消…';
 try{await downloadCall('cancel',{id:savingId})}catch(e){toast(e.message)}
};
function setDownloadState(b,info){
 if(!b)return;
 const busy=savingId===Number(b.dataset.id);
 b.disabled=busy;
 b.classList.toggle('stored',!!info);
 b.replaceChildren(icon(info?'stored':'download'),busy?'下载中':info?.discussionGap?'未下全':info?'已下载':'下载');
 b.title=busy?'正在保存':info?'查看本地副本或更新下载':'下载帖子';
}
function addDownloadButton(meta,p){
 const b=btn('',()=>downloadStory(p),'downloadPost');
 b.dataset.id=p.id;setDownloadState(b,null);
 meta.insertBefore(b,meta.lastChild);
 downloadCall('status',{id:p.id}).then(info=>{if(b.isConnected&&!b.classList.contains('stored'))setDownloadState(b,info)}).catch(()=>{});
}
async function downloadStory(p){
 if(!p||current!==p||savingId){if(savingId)toast('正在保存帖子，请稍候');return}
 try{
  const info=await downloadCall('status',{id:p.id});
  if(current!==p)return;
  const note=el('p','prompt','自动下载正文、投票、配图和所有可见评论、楼中楼及校务回复。无需滑动，可继续浏览其他帖子。');
  const options=[note];
  if(info)options.push(el('small','',downloadDate(info.saved)+' · '+downloadStats(info)+'。更新将用当前内容替换旧副本。'),
    action('查看已下载的版本',()=>openShelf(p.id)));
  options.push(action(info?'更新下载':'保存到我的下载',()=>saveDownload(p,info),'confirmSave'));
  menu(info?'已下载 · #MP'+p.id:'下载帖子',options);
 }catch(e){toast(e.message)}
}
async function saveDownload(p,previous){
 if(savingId||current!==p)return;
 const b=$('.downloadPost'),session=ver;
 savingId=p.id;setDownloadState(b,previous);
 downloadRun.hidden=false;cancelDownload.disabled=false;
 downloadProgress({id:p.id,text:'正在读取全部讨论…'});
 let saved=previous;
 function snapshotRow({look,images,replies,...row}){
   row.images=images||[];
   if(replies)row.replies=replies.map(snapshotRow);
   return row
 }
 try{
  const payload={id:p.id,version:previous?.version,post:snapshotRow(p),
   official:official.map(snapshotRow),comments:comments.map(snapshotRow)};
  if(demo)payload.demoPics=Object.fromEntries([...demoImages].map(([key,value])=>['https://qnhdpic.twt.edu.cn/download/origin/'+key,value]));
  if(JSON.stringify(payload).length>29999000){payload.comments=[];payload.official=[];delete payload.demoPics}
  saved=await downloadCall('save',payload);
  if(ver===session)toast(saved.discussionGap?'已保存部分内容，'+saved.discussionGap+'未下全，请更新下载':
   saved.missing?'已保存讨论，'+saved.missing+' 张图片未下载':'已保存到「我的下载」 · '+saved.count+' 条讨论');
 }catch(e){if(ver===session)toast(e.message)}
 finally{
  savingId=0;downloadRun.hidden=true;
  const activeButton=$('.downloadPost');
  if(session===ver&&Number(activeButton?.dataset.id)===p.id)setDownloadState(activeButton,saved);
 }
}
$('#offlineShelf').onclick=()=>openShelf();
$('#shelfBack').append(icon('left'));
$('#shelfBack').onclick=()=>shelfItem?listDownloads():shelf.close();
shelf.oncancel=e=>{
 if($('#removeCheck')){e.preventDefault();$('#removeCheck').remove();return}
 if(shelfItem){e.preventDefault();listDownloads()}
};
shelf.onclose=()=>{++shelfVersion;shelfContent.replaceChildren();shelfItem=null;$('#shelfRemove').onclick=null};
function openShelf(id=0){
 shelfFilter='';shelfOffset=0;
 if(!shelf.open)shelf.showModal();
 if(id)showDownload(id);else listDownloads()
}
function shelfPage(id){
 shelfItem=id;$('#shelfTitle').textContent=id?'本地副本':'我的下载';
 $('#shelfRemove').hidden=true;
 shelfContent.replaceChildren();shelfContent.scrollTop=0;
 return ++shelfVersion
}
async function listDownloads(){
 const v=shelfPage(null);
 try{
  const items=await downloadCall('list');if(v!==shelfVersion)return;
  const bar=el('div','savedControls'),filter=el('input'),stats=el('div','savedStats'),box=el('div','savedList');
  filter.type='search';filter.placeholder='搜索标题、作者或帖号';filter.value=shelfFilter;
  const size=items.reduce((sum,x)=>sum+(x.size||0),0);
  stats.textContent=items.length+' 篇 · '+(size<1048576?Math.ceil(size/1024)+' KB':(size/1048576).toFixed(1)+' MB')+' · 仅在本机';
  bar.append(filter,stats);shelfContent.append(bar,box);
  function render(){
    const q=filter.value.trim().toLowerCase();box.replaceChildren();
    for(const item of items){
      if(![item.title,item.author,'#MP'+item.id].join(' ').toLowerCase().includes(q))continue;
      const row=btn('',()=>{shelfOffset=shelfContent.scrollTop;showDownload(item.id,item)},'savedRow');
      const head=el('div','savedWho');head.append(el('span','',item.author||'匿名'),el('span','','#MP'+item.id));
      row.append(head,el('strong','',item.title||'图片帖'));
      if(!item.broken)row.append(el('span','savedDetails',downloadStats(item)),el('small','',downloadDate(item.saved)+' 下载'));
      box.append(row)
    }
    if(!box.childElementCount)empty(box,items.length?'没有匹配的下载':'还没有下载。在帖子正文下方点「下载」，即可保存到这里。')
  }
  filter.oninput=()=>{shelfFilter=filter.value;shelfContent.scrollTop=0;render()};
  render();shelfContent.scrollTop=shelfOffset
 }catch(e){if(v===shelfVersion)empty(shelfContent,e.message,listDownloads)}
}
function savedComment(c){
 const row=el('div','comment'),body=el('div','words');
 const name=el('div','name');name.append(el('b','',c.author||'匿名'),el('time','',time(c)));
 body.append(name,el('p','',(c.to?'回复 '+c.to+'：':'')+c.text));
 pictures(body,{...c,offline:true},true);
 if(c.replies?.length){
   const box=el('div','replies');box.append(...c.replies.map(savedComment));body.append(box)
 }
 row.append(avatar(c),body);return row
}
async function showDownload(id,known){
 const v=shelfPage(id);
 if(known?.broken){empty(shelfContent,'本地文件损坏或密钥不可用。');allowRemove(known);return}
 try{
  const {info,body}=await downloadCall('open',{id});
  if(v!==shelfVersion)return;
  allowRemove(info);
  const p=body.post,story=el('div','story'),head=el('div','byline'),person=el('div','person');
  const stamp=el('div','savedStamp');
  stamp.append(icon('download'),el('span','',downloadDate(info.saved)+' 下载\n'+downloadStats(info)));
  person.append(el('b','',p.author||'匿名'),el('time','',time(p)));
  head.append(avatar(p),person,el('span','ref','#MP'+id));story.append(head);
  content(story,{...p,offline:true,sample:body.sample},true);
  if(p.tag||p.department)story.append(el('p','link','# '+(p.tag||p.department)));
  shelfContent.append(stamp,story);
  if(info.discussionGap||!info.autoDiscussion){
    const tip=el('div','savedHint',info.discussionGap?'本次下载未完成。':'旧版副本仅保存了当时已加载的讨论。');
    tip.append('原帖仍可见时，可打开原帖，点「更新下载」补全。');
    if(!main.hidden)tip.append(btn('打开原帖',()=>{shelf.close();show({id})},'link'));
    stamp.after(tip)
  }
  for(const [label,rows] of [['校务回复',body.official],['已保存的评论',body.comments]]){
    if(!rows.length)continue;
    shelfContent.append(el('h3','savedSection',label),...rows.map(savedComment))
  }
 }catch(e){if(v===shelfVersion)empty(shelfContent,e.message,listDownloads)}
}
function allowRemove(info){
 if(main.hidden)return;
 const remove=$('#shelfRemove');remove.hidden=false;
 remove.onclick=()=>{
  if($('#removeCheck'))return;
  const box=el('div','savedStamp');box.id='removeCheck';
  const confirm=btn('确认移除',async()=>{
    confirm.disabled=true;
    const v=shelfVersion;
    try{
      await downloadCall('remove',{id:info.id,version:info.version,broken:info.broken});
      if(current?.id===info.id)setDownloadState($('.downloadPost'),null);
      if(v===shelfVersion)listDownloads()
    }catch(e){confirm.disabled=false;box.firstChild.textContent=e.message}
  },'danger');
  box.append(el('span','','移除本机副本和配图？原帖不受影响。'),btn('取消',()=>box.remove()),confirm);
  shelfContent.prepend(box);shelfContent.scrollTop=0
 }
}

