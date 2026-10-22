/* Offline acceptance checks for revision 2. NODE_PATH must resolve Playwright. */
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const fs=require('node:fs'),path=require('node:path');
const {pathToFileURL}=require('node:url');
(async()=>{
 const out=path.resolve(process.argv[2]||path.join(__dirname,'test-parameters-preview','revision-2'));fs.mkdirSync(out,{recursive:true});
 const browser=await chromium.launch({headless:true,executablePath:process.env.BROWSER_PATH||'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'});
 const page=await browser.newPage({viewport:{width:1920,height:1080}}),errors=[],requests=[],checks=[];
 page.on('pageerror',e=>errors.push(e.message));page.on('request',r=>{if(/^https?:/.test(r.url()))requests.push(r.url());});
 const url=pathToFileURL(path.join(__dirname,'test-parameters.html')).href;
 const snap=()=>page.evaluate(()=>window.parameterDemo.snapshot());
 const tab=t=>page.locator(`#tab-${t}`).click();
 const input=p=>page.locator(`#pageContent [data-path="${p}"]`);
 const act=a=>page.locator(`[data-action="${a}"]`).first().click();
 const station=async i=>{const s=await snap();await page.locator(`[data-action="station"][data-id="${s.data.stations[i].id}"]`).click();};
 const shot=n=>page.screenshot({path:path.join(out,n+'.png'),fullPage:true});
 const noOverflow=async()=>assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
 const check=async(name,fn)=>{await fn();checks.push(name);console.log('PASS '+name);};
 const addPoint=async(key,mode)=>{await page.locator(`[data-action="point-menu"][data-key="${key}"]`).click();await page.locator(`[data-action="add-point"][data-key="${key}"][data-mode="${mode}"]`).click();};
 async function addStation(name){await act('add-station');await page.locator('#stationForm [name="name"]').fill(name);await page.locator('#stationForm button[type="submit"]').click();}
 try{
  await page.goto(url);
  await check('Compact eight-field LD module and optional preview',async()=>{
   const box=await page.locator('.liv-module').boundingBox();assert.equal(box.width,560);assert.ok(box.height<=260);assert.equal(await page.locator('#pageContent [data-path]').count(),8);assert.equal(await page.locator('#timingPreview').isVisible(),false);assert.equal(await page.evaluate(()=>window.parameterDemo.validate()),null);assert.equal(await page.locator('.eyebrow:visible,.station-foot:visible,.context-title .badge:visible').count(),0);await shot('liv-1920');
   await act('toggle-preview');await input('liv.width').fill('250');assert.match(await page.locator('#timingPreview').innerText(),/25/);await input('liv.mode').selectOption('continuous');assert.equal(await input('liv.width').isDisabled(),true);assert.equal(await input('liv.continuous').isDisabled(),false);assert.match(await page.locator('#timingPreview').innerText(),/连续输出/);await input('liv.mode').selectOption('pulse');await shot('liv-preview');await act('toggle-preview');
  });
  await check('Original fixed cards, algorithms, grouped points and Ith offsets',async()=>{
   await tab('metering');assert.equal(await page.locator('.retained-card').count(),4);assert.equal(await page.locator('#pageContent table').count(),0);const boxes=await page.locator('.retained-card').evaluateAll(els=>els.map(el=>{const r=el.getBoundingClientRect();return {y:r.y,w:r.width,h:r.height};}));for(const b of boxes){assert.equal(b.w,420);assert.equal(b.h,320);}assert.equal(boxes[0].y,boxes[2].y);assert.ok(boxes[3].y>boxes[0].y);await shot('metering-1920');
   await page.locator('[data-action="algorithm"][data-key="Ith"][data-value="differential"]').click();assert.equal((await snap()).data.stations[0].metering.Ith.algo,'differential');await page.locator('.retained-group summary').first().click();assert.equal(await page.locator('.retained-group').first().getAttribute('open'),null);await page.locator('.retained-group summary').first().click();
   await addPoint('Ith','power');await input('metering.Ith.rows.1.start').fill('5');await input('metering.Ith.rows.1.end').fill('15');assert.equal(await page.locator('.retained-card').first().locator('.retained-group').count(),2);await addPoint('Rs','current');await input('metering.Rs.rows.1.ithStart').check();assert.equal((await snap()).data.stations[0].metering.Rs.rows[1].ithStart,true);await addPoint('Iop','voltage');assert.ok(await input('metering.Iop.rows.1.start').isVisible());assert.equal(await input('metering.Iop.rows.1.ith').count(),0);
   await page.locator('[data-action="remove-row"][data-path="metering.Ith.rows"][data-index="1"]').click();assert.equal((await snap()).data.stations[0].metering.Ith.rows.length,1);await page.locator('[data-action="point-menu"][data-key="Ith"]').click();await page.keyboard.press('Escape');assert.equal(await page.locator('.point-menu').count(),0);
   await tab('spectral');await input('spectral.rows.0.ith').check();await addPoint('spectral','power');await input('spectral.rows.1.value').fill('14');assert.equal(await input('spectral.rows.1.start').count(),0);assert.equal(await input('spectral.rows.1.ith').count(),0);assert.equal(await page.locator('.retained-group').count(),2);await shot('spectral');
  });
  await check('Public parameters and original empty views stay completely empty',async()=>{
   await act('common');assert.equal((await page.locator('#pageContent').innerHTML()).trim(),'');assert.equal(await page.locator('#context').isVisible(),false);assert.equal(await page.locator('#tabs').isVisible(),false);assert.deepEqual((await snap()).data.common,{});await act('save');assert.equal((await snap()).error,null);await shot('common-empty');await station(0);
   for(const t of ['ea','temp','qualification','classification','curves']){await tab(t);assert.equal((await page.locator('#pageContent').innerHTML()).trim(),'');}await shot('original-empty-pane');
  });
  await check('Station isolation, remembered tab and cross-station validation',async()=>{
   await tab('liv');await input('liv.end').fill('180');await station(1);assert.equal(await input('liv.end').inputValue(),'160');await tab('metering');await station(0);assert.equal((await snap()).active,'metering');assert.equal(await page.locator('[data-key="Ith"][data-value="differential"]').getAttribute('aria-pressed'),'true');await tab('liv');assert.equal(await input('liv.end').inputValue(),'180');await input('liv.step').fill('0');await station(1);await act('save');assert.equal((await snap()).error.path,'liv.step');await input('liv.step').fill('1');await input('liv.width').fill('2000');await act('save');assert.equal((await snap()).error.path,'liv.period');await input('liv.width').fill('100');await act('save');assert.equal((await snap()).error,null);assert.deepEqual((await snap()).data,(await snap()).saved);
  });
  await check('Original flow geometry, drawers and bottom toolbar',async()=>{
   await tab('flow');const s=await snap();assert.equal(s.data.stations[0].flow.nodes.length,2);assert.equal(s.data.stations[0].flow.connections.length,0);assert.equal((await page.locator('.original-drawer').first().boundingBox()).width,240);const toolbar=await page.locator('.original-toolbar').boundingBox(),canvas=await page.locator('.original-canvas').boundingBox();assert.ok(toolbar.y>canvas.y+canvas.height*.7);await shot('flow-1920');
   await page.locator('.original-drawer [data-action="flow-library"]').click();await page.locator('[data-action="node"][data-id="start"]').click();assert.equal((await page.locator('.original-properties').boundingBox()).width,280);await input('flow.nodes.0.name').fill('开始处理');assert.equal(await page.locator('[data-node-name="start"]').innerText(),'开始处理');await act('zoom-in');assert.ok((await snap()).zoom>1);await act('fit-flow');assert.ok((await snap()).zoom<=1);await act('flow-reset');await page.locator('.original-toolbar [data-action="flow-library"]').click();await page.locator('#actionSearch').fill('光谱');assert.equal(await page.locator('.original-actions button:visible').count(),1);await page.locator('#actionSearch').fill('');await shot('flow-properties');
  });
  await check('Flow canvas pan, fit and reset preserve node data',async()=>{
   const before=(await snap()).data;await page.locator('.original-drawer [data-action="flow-library"]').click();await act('flow-pan');
   const canvas=await page.locator('#originalCanvas').boundingBox(),node=page.locator('[data-action="node"][data-id="start"]'),initial=await node.boundingBox();
   await page.mouse.move(canvas.x+350,canvas.y+300);await page.mouse.down();await page.mouse.move(canvas.x+440,canvas.y+340,{steps:4});await page.mouse.up();
   const moved=await node.boundingBox();assert.equal(Math.round(moved.x-initial.x),90);assert.equal(Math.round(moved.y-initial.y),40);assert.equal(await page.locator('.panning').count(),0);
   await act('fit-flow');for(const el of await page.locator('.original-node').all()){const r=await el.boundingBox();assert.ok(r.x>=canvas.x&&r.x+r.width<=canvas.x+canvas.width);assert.ok(r.y>=canvas.y&&r.y+r.height<=canvas.y+canvas.height-70);}
   await act('flow-reset');const reset=await node.boundingBox();assert.equal(reset.x,initial.x);assert.equal(reset.y,initial.y);assert.deepEqual((await snap()).data,before);await act('flow-select');
  });
  await check('Station editing, deletion, empty state and long grouped rows',async()=>{
   await addStation('<img src=x> 温度光谱联合测试工位');assert.equal(await page.locator('#context img').count(),0);await page.locator('#context [data-action="edit-station"]').click();await page.locator('#stationForm [name="prefix"]').fill('NEW');await page.locator('#stationForm button[type="submit"]').click();assert.equal((await snap()).data.stations.at(-1).prefix,'NEW');await page.locator('#stationSearch').fill('不存在');assert.match(await page.locator('#stationList').innerText(),/没有匹配/);await page.locator('#stationSearch').fill('');
   await page.locator('#context [data-action="edit-station"]').click();await act('delete-station');await act('cancel-delete');assert.equal((await snap()).data.stations.length,4);await act('close-station');for(let i=4;i>0;i--){await page.locator('#context [data-action="edit-station"]').click();await act('delete-station');await act('confirm-delete');assert.equal((await snap()).data.stations.length,i-1);}assert.ok(await page.locator('#pageContent [data-action="add-station"]').isVisible());await act('common');assert.equal((await page.locator('#pageContent').innerHTML()).trim(),'');await act('save');await addStation('新工位');
   await tab('metering');for(let i=0;i<12;i++)await addPoint('Ith','current');const card=page.locator('.retained-card').first();assert.equal((await card.boundingBox()).height,320);assert.ok(await card.locator('.retained-groups').evaluate(el=>el.scrollHeight>el.clientHeight));await shot('metering-long-group');
  });
  await check('Desktop and narrow layouts preserve the original card geometry',async()=>{
   await page.goto(url);for(const [width,height] of [[1920,1080],[1366,768],[1200,800],[768,1024],[390,844]]){await page.setViewportSize({width,height});await tab('liv');await noOverflow();const box=await page.locator('.liv-module').boundingBox();if(width>=1200){assert.equal(box.width,560);assert.ok(box.height<=260);for(const field of await page.locator('.liv-field').all()){const r=await field.boundingBox();assert.ok(r.y+r.height<height-25);}}await shot(`liv-${width}`);for(const t of ['metering','spectral','flow']){await tab(t);await noOverflow();if(t==='metering')assert.equal((await page.locator('.retained-card').first().boundingBox()).width,420);}if(width===1366){await tab('metering');await shot('metering-1366');}await act('common');assert.equal((await page.locator('#pageContent').innerHTML()).trim(),'');await station(0);}await page.setViewportSize({width:1920,height:1080});
  });
  await check('Keyboard save, reload reset and offline operation',async()=>{
   await tab('liv');await page.locator('#tab-liv').focus();await page.keyboard.press('ArrowRight');assert.equal((await snap()).active,'metering');await page.keyboard.press('Home');await input('liv.end').fill('170');await page.keyboard.press('Control+s');assert.equal((await snap()).saved.stations[0].liv.end,'170');await page.goto(url);assert.equal((await snap()).data.stations[0].liv.end,160);assert.deepEqual(errors,[]);assert.deepEqual(requests,[]);
  });
  fs.writeFileSync(path.join(out,'verification.json'),JSON.stringify({passed:true,checks,errors,requests},null,2));console.log('All '+checks.length+' checks passed. '+out);
 }catch(e){await shot('failure').catch(()=>{});fs.writeFileSync(path.join(out,'verification.json'),JSON.stringify({passed:false,checks,errors,requests,failure:e.stack},null,2));throw e;}
 finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
