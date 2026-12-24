// SPDX-License-Identifier: GPL-3.0
const lessonStarts=['08:30','09:20','10:25','11:15','13:30','14:20','15:25','16:15','18:30','19:20','20:10','21:00'];
const lessonEnds=['09:15','10:05','11:10','12:00','14:15','15:05','16:10','17:00','19:15','20:05','20:55','21:45'];
function campusLink(key){
 call('campusLink',{key}).catch(e=>toast(e.message))
}
function campusPage(cls){
 postBuffers.delete(other);pauseDiscussion(query?.talk);hideHints();closeDetail();++sideVer;
 mode='home';feed.hidden=true;other.hidden=false;$('#fab').hidden=true;dock();
 const page=el('section','campus '+cls);other.replaceChildren(page);other.scrollTop=0;return page
}
function campusHeader(title){
 const head=el('div','campusHeader'),back=btn('',campusHome,'campusBack','返回校园首页');
 back.append(icon('left'));head.append(back,el('strong','',title));return head
}
function campusHome(){
 const page=campusPage('campusHome'),hero=el('div','campusHero'),hello=el('h1','','HELLO, '),name=el('span','',me?.author||'北洋人');
 name.id='campusName';hello.append(name);
 const top=el('div','campusHeader');
 top.append(hello,btn('全站帖子  ›',()=>openFeed('list',0),'allPosts'));
 const launch=target=>call('academics',{target}).catch(e=>toast(e.message));
 const card=btn('',()=>launch('schedule'),'coursePreview','我的课表');
 card.id='scheduleApp';
 const text=el('div');
 text.append(el('small','','Schedule    ·    '+dayKey(new Date())),el('strong','','我的课表   ›'));
 card.append(text,pic('circle'));hero.append(top,card);
 const content=el('div','campusPaper'),tools=el('div','campusTools');
 page.append(hero,content);content.append(tools);
 for(const [key,img,en,cn] of [
  ['course','kpw','Course Review','课评网'],['news','news','News','新闻网'],
  ['maps','mapIcon','Map · Calendar','地图·校历'],['wiki','wiki','Wiki','北洋维基'],
  ['grades','gpa','GPA','成绩'],['exams','daily','Exam Detail','考试安排'],
  ['library','building','Library','图书馆'],['sync','schoolrefresh','EAMS','教务同步']
 ]){
  const inside=['grades','exams','sync'].includes(key);
  const button=btn('',key==='maps'?campusMaps:inside?()=>launch(key):()=>campusLink(key),'campusTool',cn+(inside||key==='maps'?'':' · 默认浏览器打开'));
  button.dataset.service=key;
  const label=el('span'),artBox=el('i');artBox.append(pic(img));label.append(el('b','',en),el('span','',cn));
  button.append(artBox,label);tools.append(button)
 }
 const panel=el('div','campusPanel');
 content.append(el('h2','studyTitle','Study Room'),panel);
 studyRooms(panel)
}
function campusMaps(){
 const page=campusPage('campusMaps'),head=campusHeader('地图 · 校历'),choices=el('div','mapChoices'),frame=el('div','mapFrame');
 const image=el('img');frame.append(image);page.append(head,choices,frame);
 for(const [file,label] of [['byy.png','北洋园'],['wjl.png','卫津路'],['first.jpg','26–27 第一学期'],['second.jpg','26–27 第二学期']]){
  const button=btn(label,()=>{
   for(const b of choices.children)b.classList.toggle('on',b===button);
   frame.classList.remove('large');frame.scrollTo(0,0);image.alt=label;
   image.src='https://local.wpy.invalid/art/campus/'+file
  });choices.append(button)
 }
 image.title='点击放大或还原';
 image.onclick=e=>{
  const x=e.offsetX/image.clientWidth,y=e.offsetY/image.clientHeight;
  if(frame.classList.toggle('large'))frame.scrollTo(x*image.clientWidth-frame.clientWidth/2,y*image.clientHeight-frame.clientHeight/2)
 };
 choices.firstChild.click()
}
async function studyRooms(body){
 const controls=el('div','roomControls'),campus=el('select'),date=el('input'),period=el('select'),list=el('div','roomGrid');
 const now=new Date();date.type='date';date.value=dayKey(now);
 campus.title='校区';date.title='自习日期';period.title='节次';
 lessonStarts.forEach((t,i)=>period.add(new Option('第 '+(i+1)+' 节 · '+t,i+1)));
 period.selectedIndex=Math.max(0,lessonEnds.findIndex(t=>t>=now.toTimeString().slice(0,5)));
 controls.append(campus,date,period);body.append(controls,list);
 let serial=0;
 function retry(e,fn){empty(list,e.message,fn)}
 async function buildings(){
  const id=++serial;empty(list,'正在查教学楼…');
  try{
   const rows=await call('studyRooms',{campus:+campus.value});
   if(!list.isConnected||serial!==id)return;
   list.replaceChildren();list.className='roomGrid';
   for(const b of rows){
    const button=btn('',()=>rooms(b),'roomBuilding');button.append(pic('room'),el('span','',b.name));list.append(button)
   }
   if(!rows.length)empty(list,'这个校区暂时没有教学楼数据',buildings)
  }catch(e){if(id===serial)retry(e,buildings)}
 }
 async function rooms(b){
  const id=++serial;
  if(!date.value){date.reportValidity();return}
  list.className='rooms';empty(list,'正在查空教室…');
  date.onchange=period.onchange=()=>rooms(b);
  try{
   const rows=await call('studyRooms',{building:b.id,period:+period.value,date:date.value});
   if(!list.isConnected||serial!==id)return;
   const back=btn('‹  返回教学楼',()=>{date.onchange=period.onchange=null;buildings()},'link');
   const grid=el('div','roomGrid');
   list.replaceChildren(back,el('b','',b.name+' · '+rows.filter(x=>x.free===true).length+' 间空闲'),grid);
   for(const r of rows.slice().sort((a,b)=>Number(b.free)-Number(a.free))){
    const cell=el('div',r.free===true?'roomFree':'roomUsed',r.name);
    cell.append(el('small','',r.free===true?'空闲':r.free===false?'占用':'未知'));grid.append(cell)
   }
   if(!rows.length)empty(grid,'该时段没有教室数据')
  }catch(e){if(id===serial){retry(e,()=>rooms(b));list.prepend(btn('‹  返回教学楼',()=>campus.onchange(),'link'))}}
 }
 date.required=true;
 campus.onchange=()=>{date.onchange=period.onchange=null;buildings()};
 try{
  const rows=await call('studyRooms');
  if(!body.isConnected)return;
  for(const c of rows)campus.add(new Option(c.name,c.id));
  if(rows.length)buildings();else empty(list,'暂无校区数据')
 }catch(e){retry(e,()=>{body.replaceChildren();studyRooms(body)})}
}

