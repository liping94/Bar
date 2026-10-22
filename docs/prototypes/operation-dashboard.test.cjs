/* Acceptance checks for the offline Bar / Chip / station prototype. */
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const {pathToFileURL}=require('node:url');
(async()=>{
 const output=path.resolve(process.argv[2]||path.join(__dirname,'screenshots'));fs.mkdirSync(output,{recursive:true});
 const edge='C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe';
 const browser=await chromium.launch({headless:true,executablePath:process.env.BROWSER_PATH||(fs.existsSync(edge)?edge:undefined)});
 const page=await browser.newPage({viewport:{width:1920,height:1080},acceptDownloads:true});const errors=[],requests=[],checks=[];
 page.on('pageerror',e=>errors.push(e.message));page.on('request',r=>{if(/^https?:/.test(r.url()))requests.push(r.url());});
 const act=action=>page.locator(`[data-action="${action}"]`).first().click();
 const snapshot=()=>page.evaluate(()=>window.dashboardDemo.snapshot());
 const reset=(count=8,scene='empty',options={})=>page.evaluate(([n,s,o])=>window.dashboardDemo.rebuild(n,s,o),[count,scene,options]);
 const advance=ms=>page.evaluate(ms=>window.dashboardDemo.advance(ms),ms);
 const slot=n=>page.locator(`.slot-cell[data-no="${n}"]`);
 const specified=async text=>{await page.locator('#specifiedSlots').fill(text);await act('specify');};
 const selectedNumbers=s=>s.selection.map(id=>s.slots.find(x=>x.id===id).no).sort((a,b)=>a-b);
 const barAt=(s,n)=>s.bars.find(b=>b.id===s.slots.find(x=>x.no===n).barId);
 async function check(name,fn){await fn();checks.push(name);console.log('PASS '+name);}
 async function dragBetween(first,last,modifier=null,{release=true}={}){
  const a=await slot(first).boundingBox(),b=await slot(last).boundingBox();if(modifier)await page.keyboard.down(modifier);
  await page.mouse.move(a.x+3,a.y+3);await page.mouse.down();await page.mouse.move(b.x+b.width-3,b.y+b.height-3,{steps:10});
  if(release){await page.mouse.up();if(modifier)await page.keyboard.up(modifier);}
 }
 try{
  await page.goto(pathToFileURL(path.join(__dirname,'operation-dashboard.html')).href);await page.evaluate(()=>window.dashboardDemo.freeze());await reset(8,'production');
  await check('Offline page: each magazine slot owns one Bar containing 24 Chips',async()=>{
   const s=await snapshot();assert.equal(s.slots.length,34);assert.equal(s.stations.length,8);assert.equal(new Set(s.slots.map(x=>x.barId)).size,34);
   assert.ok(s.bars.every(b=>b.chipCount===24&&b.chips.length===24));assert.ok(s.results.every(r=>s.bars.find(b=>b.id===r.barId)?.slotId===r.slotId));
   const a=await slot(1).boundingBox(),b=await slot(17).boundingBox(),c=await slot(18).boundingBox();assert.equal(a.x,b.x);assert.equal(a.y,c.y);assert.ok(c.x>a.x);assert.deepEqual(requests,[]);
  });
  await check('Specified single slots, lists, ranges and duplicate normalization',async()=>{
   await reset();await specified('1,3,5-7,3');assert.deepEqual(selectedNumbers(await snapshot()),[1,3,5,6,7]);
   for(const bad of ['0','35','8-2','chip5','1,3,99','']){await specified(bad);assert.deepEqual(selectedNumbers(await snapshot()),[1,3,5,6,7]);assert.ok((await page.locator('#selectionError').textContent()).length>0);}
   await specified('2，4、8-9');assert.deepEqual(selectedNumbers(await snapshot()),[2,4,8,9]);
   await act('select-none');assert.deepEqual((await snapshot()).selection,[]);assert.ok(await page.locator('[data-action="start-job"]').isDisabled());
   await act('select-all');assert.equal((await snapshot()).selection.length,34);
  });
  await check('Empty slots cannot be selected; all means all loaded untested Bars',async()=>{
   await reset(8,'empty',{emptySlots:[4,34]});await act('select-all');assert.equal((await snapshot()).selection.length,32);
   const before=selectedNumbers(await snapshot());await specified('1,4');assert.deepEqual(selectedNumbers(await snapshot()),before);assert.match(await page.locator('#selectionError').textContent(),/空孔/);
   await slot(4).click();assert.deepEqual(selectedNumbers(await snapshot()),before);await act('select-none');await slot(1).click();assert.deepEqual(selectedNumbers(await snapshot()),[1]);
  });
  await check('Real pointer rectangle selection, Ctrl add, Alt subtract, no trailing click',async()=>{
   await reset();await act('select-none');await dragBetween(1,20,null,{release:false});
   assert.deepEqual(selectedNumbers(await snapshot()),[1,2,3,18,19,20]);assert.ok(await page.locator('#selectionRect').isVisible());
   await page.screenshot({path:path.join(output,'selection-1920.png'),fullPage:true});await page.mouse.up();
   await page.waitForTimeout(280);assert.deepEqual(selectedNumbers(await snapshot()),[1,2,3,18,19,20]);
   await dragBetween(5,5,'Control');assert.deepEqual(selectedNumbers(await snapshot()),[1,2,3,5,18,19,20]);
   await dragBetween(2,2,'Alt');assert.deepEqual(selectedNumbers(await snapshot()),[1,3,5,18,19,20]);
   const before=selectedNumbers(await snapshot());await dragBetween(7,8,null,{release:false});await page.keyboard.press('Escape');await page.mouse.up();assert.deepEqual(selectedNumbers(await snapshot()),before);
  });
  await check('Rectangle selection auto-scrolls and cancellation restores the selection',async()=>{
   await page.setViewportSize({width:1200,height:680});await page.locator('[data-tab="map"]').click();await act('expand-map');await act('select-none');
   const first=await slot(1).boundingBox(),scroll=await page.locator('#mapScroll').boundingBox();await page.mouse.move(first.x+3,first.y+3);await page.mouse.down();await page.mouse.move(first.x+first.width-3,scroll.y+scroll.height-5,{steps:8});await page.waitForTimeout(350);
   assert.ok(await page.locator('#mapScroll').evaluate(e=>e.scrollTop)>0);await page.keyboard.press('Escape');await page.mouse.up();assert.deepEqual((await snapshot()).selection,[]);
   await act('close-map');await page.setViewportSize({width:1920,height:1080});
  });
  await check('Browsing a Bar and its Chip/station records never changes the test selection',async()=>{
   await reset(8,'production');const before=selectedNumbers(await snapshot());await slot(4).click();let s=await snapshot();assert.equal(s.view,'bar');assert.equal(s.inspectedBarId,barAt(s,4).id);assert.equal(await page.locator('.chip-cell').count(),24);
   await page.locator('[data-action="inspect-chip"][data-chip="3"]').click();await page.locator('[data-action="inspect-stage"]').first().click();s=await snapshot();assert.deepEqual(selectedNumbers(s),before);assert.equal(s.chipNo,3);assert.equal(s.inspectStationId,s.stations[0].Id);
   const r=s.results.find(r=>r.barId===s.inspectedBarId&&r.chipNo===3&&r.stationId===s.inspectStationId);assert.ok(r);assert.match(await page.locator('.measurement').first().textContent(),new RegExp(r.power.toFixed(2).replace('.','\\.')));
   await page.screenshot({path:path.join(output,'bar-detail-1920.png'),fullPage:true});
  });
  await check('Whole Bar completes all Chips at one station before entering the next',async()=>{
   await reset(2,'empty',{chips:3,cols:1,rows:2});await specified('1');await act('start-job');await advance(1200);
   let s=await snapshot(),b=barAt(s,1);assert.equal(b.stages[0].completed,2);assert.equal(b.stages[1].completed,0);assert.equal(b.stageIndex,0);assert.equal(s.stats.completedChips,0);
   await advance(600);s=await snapshot();b=barAt(s,1);assert.equal(b.stageIndex,1);assert.equal(b.stages[0].completed,3);assert.equal(b.stages[0].ended,true);assert.equal(s.stats.completedChips,0);
   await advance(600);assert.equal((await snapshot()).stats.completedChips,1);
   await advance(1200);s=await snapshot();b=barAt(s,1);assert.equal(b.status,'completed');assert.equal(s.results.length,6);assert.equal(s.stats.completedChips,3);assert.equal(s.stats.completedBars,1);assert.ok(b.stages.every(x=>x.ended));
  });
  await check('Multiple Bars have separate progress and each Chip gets one final verdict',async()=>{
   await reset(3,'empty',{chips:4,cols:1,rows:3});await act('start-job');await advance(2400);let s=await snapshot();assert.ok(s.bars.filter(b=>b.status==='running').length>=2);assert.notEqual(barAt(s,1).stageIndex,barAt(s,2).stageIndex);
   await advance(12000);s=await snapshot();assert.equal(s.results.length,36);assert.equal(new Set(s.results.map(r=>r.key)).size,36);assert.equal(s.stats.completedBars,3);assert.equal(s.stats.completedChips,12);
   for(const b of s.bars)for(const chip of b.chips){const results=s.results.filter(r=>r.barId===b.id&&r.chipNo===chip.no);assert.equal(results.length,3);assert.equal(chip.final,results.some(r=>r.status==='NG')?'NG':'OK');}
   assert.equal(s.stats.okChips+s.stats.ngChips,12);
  });
  await check('NG at an early station persists in the final Chip verdict',async()=>{
   await reset(2,'empty',{chips:24,cols:1,rows:1});await act('start-job');await advance(14400);let s=await snapshot();assert.ok(s.results.some(r=>r.status==='NG'));assert.equal(s.stats.completedChips,0);
   await advance(14400);s=await snapshot();const firstStationNg=s.results.filter(r=>r.stationNumber===1&&r.status==='NG');for(const r of firstStationNg)assert.equal(s.bars[0].chips[r.chipNo-1].final,'NG');assert.equal(s.stats.completedChips,24);assert.equal(s.results.length,48);
  });
  await check('Pause locks selection/settings; stop preserves records without completing End',async()=>{
   await reset(2,'empty',{chips:4,cols:1,rows:3});await act('start-job');await advance(1200);await act('pause-job');const before=await snapshot();
   assert.ok(await page.locator('#lot').isDisabled());assert.ok(await page.locator('[data-mode="select"]').isDisabled());await act('settings');assert.ok(await page.locator('#chipsPerBar').isDisabled());assert.ok(await page.locator('#saveSettings').isDisabled());await page.locator('#settingsDialog [data-action="close-dialog"]').first().click();
   await advance(10000);let s=await snapshot();assert.deepEqual(s.results,before.results);assert.deepEqual(s.bars,before.bars);
   await act('resume-job');await advance(100);await act('stop-job');s=await snapshot();const b=barAt(s,1);assert.equal(b.status,'interrupted');assert.equal(b.stages[0].ended,false);assert.equal(s.results.length,2);assert.equal(barAt(s,2).status,'pending');assert.equal(barAt(s,3).status,'pending');
   await advance(10000);assert.equal((await snapshot()).results.length,2);assert.equal((await snapshot()).stats.completedChips,0);assert.ok(!(await page.locator('#lot').isDisabled()));
  });
  await check('Result filters and CSV include exact Box/Bar/Chip/station associations',async()=>{
   await reset(8,'production');await act('stop-job');let s=await snapshot();const r=s.results.find(x=>x.slotNo===1&&x.stationNumber===2&&x.chipNo===3);
   await page.locator('#resultStation').selectOption(r.stationId);await page.locator('#resultBar').selectOption(r.barId);await page.locator('#resultChip').selectOption('3');assert.equal(await page.locator('#resultRows tr[data-record]').count(),1);
   const downloading=page.waitForEvent('download');await act('export');const download=await downloading;await download.saveAs(path.join(output,'bar-chip-station-results.csv'));const csv=fs.readFileSync(path.join(output,'bar-chip-station-results.csv'),'utf8');assert.ok(csv.startsWith('\uFEFF'));assert.equal(csv.split('\r\n').length,2);assert.ok(csv.includes(r.barId));assert.ok(csv.includes(r.stationId));
   const selection=s.selection;await page.locator('#resultRows tr[data-record]').click();s=await snapshot();assert.equal(s.inspectedBarId,r.barId);assert.equal(s.chipNo,3);assert.equal(s.inspectStationId,r.stationId);assert.deepEqual(s.selection,selection);
   await page.locator('#resultStatus').selectOption(r.status==='OK'?'NG':'OK');assert.equal(await page.locator('#resultRows tr[data-record]').count(),0);
  });
  await check('New magazine/Chip count preserves historical Bars and their result schema',async()=>{
   const before=await snapshot();await act('settings');await page.locator('#chipsPerBar').fill('48');await page.locator('#boxCols').fill('1');await page.locator('#boxRows').fill('5');await page.locator('#saveSettings').click();const s=await snapshot();
   assert.equal(s.slots.length,5);assert.equal(s.box.chips,48);assert.equal(s.results.length,before.results.length);assert.equal(s.stats.completedChips,0);
   const oldId=before.results[0].barId;assert.equal(s.bars.find(b=>b.id===oldId).chipCount,24);assert.ok(s.slots.every(slot=>s.bars.find(b=>b.id===slot.barId).chipCount===48));
   await page.locator('#resultBar').selectOption(oldId);await page.locator('#resultRows tr[data-record]').first().click();assert.equal(await page.locator('.chip-cell').count(),24);
  });
  await check('Zero/many stations, long identifiers, many Chips and empty filters',async()=>{
   for(const n of [0,1,2,8,32,100]){await reset(n,'empty',{longNames:n===100,chips:n===100?257:24});assert.equal(await page.locator('.station-card').count(),n);if(!n)assert.ok(await page.locator('[data-action="start-job"]').isDisabled());}
   await page.locator('#search').fill('no-station-matches');assert.equal(await page.locator('.station-card').count(),0);await page.locator('#search').fill('');await page.locator('[data-mode="browse"]').click();await slot(1).click();assert.equal(await page.locator('.chip-cell').count(),257);assert.ok(await page.locator('.chip-scroll').evaluate(e=>e.scrollHeight>e.clientHeight));assert.ok(await page.locator('.bar-route').evaluate(e=>e.scrollWidth>e.clientWidth));
   assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));await page.screenshot({path:path.join(output,'many-stations-many-chips.png'),fullPage:true});
  });
  await check('Curve comparison, bottom tabs, collapse and resizing',async()=>{
   await reset(8,'production');for(let i=0;i<4;i++)await page.locator('.station-card .pin').nth(i).click();assert.equal(await page.locator('.compare-grid .chart-panel').count(),4);await page.locator('.station-card .pin').nth(4).click();assert.equal((await snapshot()).pinned.length,4);await page.locator('#compareType').selectOption('spectrum');assert.equal((await snapshot()).chartType,'spectrum');
   await page.locator('[data-tab="logs"]').click();assert.ok(await page.locator('#logList').isVisible());await act('collapse');assert.equal((await snapshot()).collapsed,true);await act('collapse');assert.equal((await snapshot()).collapsed,false);await page.locator('[data-tab="results"]').click();
   const h=await page.locator('#resizeHandle').boundingBox(),before=await page.locator('.dock').evaluate(e=>e.clientHeight);await page.mouse.move(h.x+h.width/2,h.y+4);await page.mouse.down();await page.mouse.move(h.x+h.width/2,h.y-40);await page.mouse.up();assert.ok(await page.locator('.dock').evaluate(e=>e.clientHeight)>before);
  });
  await check('Responsive screenshots, expanded magazine, no page overflow or clipped default charts',async()=>{
   await page.evaluate(()=>document.documentElement.style.removeProperty('--dock-height'));
   for(const [width,height]of [[1920,1080],[1366,768],[1200,680],[768,1024],[390,844]]){
    await page.setViewportSize({width,height});await reset(8,'production');await advance(60);await page.waitForTimeout(120);
    assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),`horizontal overflow at ${width}`);
    assert.equal(await page.locator('#mapPanel').evaluate(e=>e.parentElement.id),width<1440?'dockMap':'mapSlot');
    if(width>=901){const bounds=await page.locator('#detail').evaluate(el=>({bottom:el.getBoundingClientRect().bottom,charts:[...el.querySelectorAll('.chart-panel')].map(c=>c.getBoundingClientRect().bottom)}));assert.ok(bounds.charts.every(bottom=>bottom<=bounds.bottom+2),`clipped default charts at ${width}: ${JSON.stringify(bounds)}`);}
    if(width===1920){
     const clipped=await page.locator('.slot-cell').evaluateAll(slots=>slots.filter(slot=>{const b=slot.getBoundingClientRect();return [...slot.querySelectorAll('.bar-label,.slot-status')].some(child=>{const c=child.getBoundingClientRect();return c.top<b.top||c.bottom>b.bottom-1;});}).map(slot=>slot.dataset.no));
     assert.deepEqual(clipped,[],'Clipped magazine labels');
    }
    await page.screenshot({path:path.join(output,`operation-${width}x${height}.png`),fullPage:true});
    if(width===1200){await page.locator('[data-tab="map"]').click();await act('expand-map');assert.ok(await page.locator('#mapDialog').isVisible());await page.screenshot({path:path.join(output,'expanded-magazine-1200.png'),fullPage:true});await act('close-map');assert.equal(await page.locator('#mapPanel').evaluate(e=>e.parentElement.id),'dockMap');}
   }
  });
  const assign=async(numbers,index)=>{await specified(numbers);const s=await snapshot();await page.locator('#assignmentStation').selectOption(s.stations[index].Id);await act('assign-selected');};
  const local=async(index,action)=>{const s=await snapshot();await page.locator(`.station-select[data-id="${s.stations[index].Id}"]`).click();await page.locator(`[data-action="station-${action}"]`).click();};
  await page.setViewportSize({width:1920,height:1080});
  await check('Modes are explicit; independent Bars require exactly one assigned station',async()=>{
   await reset(2,'empty',{chips:3,cols:1,rows:4});await page.locator('[data-run-mode="independent"]').click();let s=await snapshot();assert.equal(s.mode,'independent');assert.ok(s.bars.every(b=>b.stages.length===0));assert.ok(await page.locator('[data-action="start-job"]').isDisabled());
   await act('assign-selected');assert.match(await page.locator('#selectionError').textContent(),/目标工位/);assert.ok((await snapshot()).bars.every(b=>b.assignedStationId===null));
   await assign('1,3',0);await assign('2,4',1);s=await snapshot();assert.ok(s.bars.every(b=>b.stages.length===1));assert.equal(barAt(s,1).assignedStationId,s.stations[0].Id);assert.equal(barAt(s,2).assignedStationId,s.stations[1].Id);
   await act('unassign-selected');assert.equal(barAt(await snapshot(),2).stages.length,0);await act('assign-selected');
   await page.screenshot({path:path.join(output,'independent-assignment-1920.png'),fullPage:true});
  });
  await check('Independent station controls isolate pause/resume and complete Bars at their own station',async()=>{
   await local(0,'start');await advance(600);let s=await snapshot();assert.equal(s.results.length,1);assert.equal(barAt(s,2).status,'pending');
   await local(1,'start');await local(0,'pause');const saved=(await snapshot()).results.filter(r=>r.stationId===s.stations[0].Id);
   assert.ok(await page.locator('[data-run-mode="sequential"]').isDisabled());await advance(3600);s=await snapshot();assert.deepEqual(s.results.filter(r=>r.stationId===s.stations[0].Id),saved);assert.equal(barAt(s,2).status,'completed');assert.equal(barAt(s,4).status,'completed');assert.equal(barAt(s,1).status,'running');assert.equal(barAt(s,3).status,'queued');assert.equal(s.stats.completedChips,7);
   await local(0,'resume');await advance(3000);s=await snapshot();assert.equal(s.stats.completedBars,4);assert.equal(s.stats.completedChips,12);assert.equal(s.results.length,12);assert.ok(s.bars.every(b=>b.status==='completed'&&b.stages.length===1&&b.stages[0].ended));assert.ok(s.results.every(r=>r.stationId===barAt(s,r.slotNo).assignedStationId&&r.mode==='independent'&&r.flowId&&r.flowName));assert.ok(s.results.filter(r=>r.slotNo===2).every(r=>r.stationNumber===2));
   await slot(2).click();assert.equal(await page.locator('.bar-route .route-step').count(),1);assert.match(await page.locator('.bar-route .route-step').textContent(),/工位 02/);assert.match(await page.locator('.independent-flow').textContent(),/测试流程 02/);assert.ok(!(await page.locator('#detail').textContent()).includes('下一站'));
   await page.screenshot({path:path.join(output,'independent-bar-detail-1920.png'),fullPage:true});
  });
  await check('Stopping one independent station preserves its records and the other station continues',async()=>{
   await reset(2,'empty',{mode:'independent',chips:4,cols:1,rows:4});await assign('1,3',0);await assign('2,4',1);await act('start-job');await advance(600);await local(0,'pause');await local(0,'stop');let s=await snapshot();assert.equal(barAt(s,1).status,'interrupted');assert.equal(barAt(s,1).stages[0].ended,false);assert.equal(barAt(s,3).status,'pending');assert.equal(s.stationJobs[1].status,'running');assert.equal(s.results.filter(r=>r.slotNo===1).length,1);assert.equal(barAt(s,1).chips[0].final,s.results.find(r=>r.slotNo===1).status);
   await advance(1000);s=await snapshot();assert.equal(s.results.filter(r=>r.slotNo===1).length,1);assert.ok(s.results.filter(r=>r.slotNo===2).length>1);
   await local(0,'start');assert.equal(barAt(await snapshot(),3).status,'running');await act('pause-job');const before=await snapshot();await advance(10000);assert.deepEqual((await snapshot()).results,before.results);assert.ok((await snapshot()).stationJobs.every(j=>j.status==='paused'));
   await act('resume-job');await advance(6000);s=await snapshot();assert.equal(s.stats.completedBars,3);assert.equal(s.stats.completedChips,13);assert.equal(s.results.length,13);assert.equal(barAt(s,1).status,'interrupted');assert.ok(!s.logs.some(l=>l.barId===barAt(s,1).id&&l.message.includes('结束处理完成')));
  });
  await check('Mode changes preserve historical routes, verdicts and CSV flow/mode attribution',async()=>{
   await reset(2,'empty',{mode:'independent',chips:3,cols:1,rows:2});await assign('1',1);await act('start-job');await advance(1800);const before=await snapshot();await page.locator('[data-run-mode="sequential"]').click();let s=await snapshot();assert.equal(s.mode,'sequential');assert.deepEqual(s.results,before.results);assert.deepEqual(barAt(s,1),barAt(before,1));assert.equal(barAt(s,2).mode,'sequential');assert.equal(barAt(s,2).stages.length,2);
   await page.locator('[data-mode="browse"]').click();await slot(1).click();assert.equal(await page.locator('.bar-route .route-step').count(),1);assert.match(await page.locator('.bar-route-wrap').textContent(),/独立测试/);
   await page.locator('[data-mode="select"]').click();await specified('2');await act('start-job');await advance(1800);assert.equal(barAt(await snapshot(),2).stageIndex,1);await advance(1800);s=await snapshot();assert.equal(s.stats.completedBars,2);assert.equal(s.stats.completedChips,6);assert.equal(s.results.length,9);
   await page.locator('#resultBar').selectOption('all');const downloading=page.waitForEvent('download');await act('export');const download=await downloading;const csvPath=path.join(output,'both-modes-results.csv');await download.saveAs(csvPath);const csv=fs.readFileSync(csvPath,'utf8');assert.match(csv,/运行模式/);assert.match(csv,/流程ID/);assert.match(csv,/独立测试/);assert.match(csv,/依次测试/);assert.match(csv,/测试流程 02/);
  });
  await check('Independent mode scenes, controls and layout at desktop and narrow sizes',async()=>{
   await act('demo');await page.locator('#demoRunMode').selectOption('independent');await page.locator('#demoScene').selectOption('production');await page.locator('#demoCount').fill('8');await page.locator('#demoForm button[type="submit"]').click();assert.equal((await snapshot()).mode,'independent');
   for(const [width,height]of [[1920,1080],[1366,768],[1200,680],[390,844]]){
    await page.setViewportSize({width,height});await reset(8,'production',{mode:'independent'});await advance(60);await page.waitForTimeout(100);const s=await snapshot();assert.equal(s.stationJobs.length,8);assert.ok(s.bars.filter(b=>b.status==='running').every(b=>b.stages.length===1));assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
    assert.equal(await page.locator('[data-action="station-pause"]').count(),1);assert.match(await page.locator('#pageSubtitle').textContent(),/本站完成即结束/);
    if(width>=901){const bounds=await page.locator('#detail').evaluate(el=>({bottom:el.getBoundingClientRect().bottom,charts:[...el.querySelectorAll('.chart-panel')].map(c=>c.getBoundingClientRect().bottom)}));assert.ok(bounds.charts.every(bottom=>bottom<=bounds.bottom+2),`Independent charts clipped at ${width}: ${JSON.stringify(bounds)}`);}
    await page.screenshot({path:path.join(output,`independent-${width}x${height}.png`),fullPage:true});
   }
  });
  assert.deepEqual(errors,[],'JavaScript errors');assert.deepEqual(requests,[],'Unexpected external dependencies');fs.writeFileSync(path.join(output,'verification.json'),JSON.stringify({checks,errors,externalRequests:requests},null,2));console.log(`Completed ${checks.length} checks. Artifacts: ${output}`);
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
