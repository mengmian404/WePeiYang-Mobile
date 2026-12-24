const {chromium}=require('playwright-core'), fs=require('node:fs'), path=require('node:path');
const assert=require('node:assert/strict');
const child=require('node:child_process').spawn('dotnet',['Tests/bin/Debug/net10.0/Smoke.dll'],{stdio:['pipe','pipe','inherit']});
fs.mkdirSync('.tools',{recursive:true});let browser;
(async()=>{
 browser=await chromium.launch({executablePath:process.env.EDGE||'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',headless:true});
 const p=await browser.newPage({viewport:{width:393,height:852},isMobile:true,hasTouch:true});
 p.setDefaultTimeout(5000);
 const errors=[];
 p.on('pageerror',e=>{console.error(e.message);errors.push(e.message)});
 p.on('console',m=>{if(m.type()==='error')console.error(m.text().slice(0,130))});
 await p.route('**/*',route=>{
   const u=new URL(route.request().url());
   if(u.origin!=='https://local.wpy.invalid')return route.abort();
   return route.fulfill({path:path.join(process.cwd(),'Web',u.pathname)});
 });
 await p.exposeFunction('android',msg=>child.stdin.write(msg+'\n'));
 require('node:readline').createInterface({input:child.stdout}).on('line',line=>p.evaluate(r=>window.receiveNative(r),JSON.parse(line)).catch(()=>{}));
 await p.addInitScript(()=>window.Lake={send:window.android});
 await p.goto('https://local.wpy.invalid/index.html');
 const capture=async name=>{await p.waitForTimeout(220);await p.screenshot({path:'.tools/'+name+'.png'})};
 const back=async()=>{await p.evaluate(()=>window.phoneBack());await p.waitForTimeout(130)};
 await p.waitForSelector('#sample');await capture('welcome');
 await p.tap('#loginUpdates');await p.waitForSelector('#mobileUpdateStatus');
 assert.equal(await p.getAttribute('#actions .toggle','aria-checked'),'true');
 await p.tap('#actions .toggle');await p.waitForSelector('#actions [aria-checked=false]');
 await p.tap('#actions .toggle');await p.waitForSelector('#actions [aria-checked=true]');
 await capture('mobile-update');await p.tap('#close');
 await p.tap('#sample');await p.waitForSelector('.item[data-id="8001"]');await capture('feed');
 await p.tap('.item[data-id="8001"] .visitLink');await p.waitForSelector('#visitName');await capture('visit');await back();
 await p.tap('.item[data-id="8001"] .title');await p.waitForSelector('.comment');await capture('story');
 await p.tap('#detailbar .like');await p.waitForSelector('#detailbar .like[aria-pressed=true]');
 await p.tap('#detailbar .favorite');await p.waitForSelector('#detailbar .favorite[aria-pressed=false]');
 await back();
 await p.fill('#keyword','@一只白鹭');await p.press('#keyword','Enter');
 await p.tap('[data-scope="comments"]');await p.waitForFunction(()=>document.querySelector('#feed').innerText.includes('长桌'));await capture('comments');
 await p.tap('[data-scope="replies"]');await p.waitForFunction(()=>document.querySelector('#feed').innerText.includes('充电线'));await capture('replies');
 await back();await p.tap('#go-home');await p.waitForSelector('#campusName');await capture('campus');
 await back();await p.tap('#fab');await p.waitForSelector('#editor[open]');await capture('editor');await back();
 await p.tap('.item[data-id="8001"] .title');await p.waitForSelector('.comment .replies .comment');
 await p.tap('#owner');await p.waitForFunction(()=>document.querySelector('#floors').innerText.includes('楼主还没有评论'));
 await p.tap('.downloadPost');await p.tap('.confirmSave');await p.waitForSelector('.downloadPost.stored');
 await capture('saved-post');
 await p.tap('#options');await p.getByText('删除帖子',{exact:true}).tap();await p.getByText('确认删除',{exact:true}).tap();
 await p.waitForSelector('article',{state:'hidden'});
 assert.equal(await p.locator('.item[data-id="8001"]').count(),0);
 await p.tap('#go-my');await p.waitForSelector('.savedShortcut');await capture('saved-profile');await p.tap('.savedShortcut');
 await p.waitForSelector('.savedRow');await capture('saved-list');
 await p.fill('.savedControls input','不存在的帖子');assert.equal(await p.locator('.savedRow').count(),0);
 await p.fill('.savedControls input','8001');await p.tap('.savedRow');
 await p.waitForSelector('#downloads .story');await capture('saved-detail');
 assert((await p.innerText('#downloads')).includes('图书馆'));
 assert((await p.innerText('#downloads')).includes('长桌'));
 assert.equal(await p.locator('#downloads .replies .comment').count(),2);
 assert((await p.innerText('#downloads')).includes('充电线'));
 assert((await p.innerText('#downloads')).includes('2 条评论 · 2 条楼中楼'));
 assert.equal(await p.locator('#downloads .tile').count(),3);
 await p.tap('#downloads .tile >> nth=1');await p.waitForSelector('#viewer[open]');await back();
 assert(await p.isVisible('#downloads .story'));
 for(const width of [320,360,430]){
    await p.setViewportSize({width,height:740});
    assert(await p.evaluate(()=>document.querySelector('#shelfContent').scrollWidth<=window.innerWidth));
 }
 await back();await p.tap('.savedRow');await p.tap('#shelfRemove');await p.tap('#removeCheck .danger');
 await p.waitForSelector('#downloads .empty');assert.equal(await p.locator('.savedRow').count(),0);
 await back();await back();
 console.log('PASS local download survives demo post deletion, comments, zoom, filters, removal');
 for(const width of [320,360,430]){
    await p.setViewportSize({width,height:740});
    assert(await p.evaluate(()=>document.body.scrollWidth<=window.innerWidth));
 }
 assert.deepEqual(errors,[]);
 console.log('PASS mobile demo: feed, author, thread, likes, favorites, nickname search, comments, replies, campus, editor, back, widths');
})().catch(e=>{console.error(String(e).slice(0,620));process.exitCode=1}).finally(async()=>{child.stdin.end();await browser?.close()});




