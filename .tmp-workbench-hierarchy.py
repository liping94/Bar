from pathlib import Path
import re

p=Path('docs/prototypes/cursor-workbench.html')
s=p.read_text(encoding='utf-8')
def replace(start,end,content):
    global s
    a=s.index(start);b=s.index(end,a)
    s=s[:a]+content.strip()+'\n'+s[b:]

# Keep the single-file prototype and its interaction model; replace the competing shell layers.
s=s.replace('<section class="bottom-panel" id="bottom-panel" aria-label="测试记录和日志"></section>','')
s=s.replace('   <button class="icon-btn layout-toggle" data-action="toggle-inspector" title="切换详情栏" aria-label="切换详情栏" aria-expanded="true"><span data-icon="panel"></span></button>','')
s=s.replace('<span class="theme-dot"></span><span class="theme-label"','<span data-icon="palette"></span><span class="theme-label"')
s=s.replace('state.bottomCollapsed=innerHeight<=820;', 'state.bottomCollapsed=true;state.inspectorOpen=false;')
replace('function navigate(page)', 'function btn(', r'''
function navigate(page){
 if(!pages[page])return;
 state.page=page;state.bottomCollapsed=true;state.inspectorOpen=false;
 if(page==='flow')state.bottom='logs';
 $('#workspace').classList.remove('nav-expanded');
 render();$('#page').scrollTop=0;
}
function changeStation(index){
 if(state.running||state.paused){notify('请先停止演示，再切换工位。');return}
 state.stationParams[state.station]={...state.params};state.stationDrafts[state.station]={...state.draft};
 state.station=index;state.params={...defaultParams,...state.stationParams[index]};state.draft={...state.stationDrafts[index]};
 state.dirty=Object.keys(state.draft).length>0;state.tick=0;render();
}
''')
replace('function renderRail()', 'function chartSvg(', r'''
function renderRail(){
 const root=pages[state.page].parent||state.page;
 $('#rail').innerHTML=`<div class="nav-section-label">工作区</div>`+
 Object.entries(pages).filter(([,p])=>!p.parent).map(([key,p])=>
 `<button data-page="${key}" class="${root===key?'active':''}" aria-current="${root===key?'page':'false'}" title="${p.name}">
 ${icon(p.icon)}<span class="nav-full">${p.name}</span><span class="nav-short">${p.short}</span></button>`).join('')+
 `<div class="rail-bottom"><button data-action="help" title="使用帮助">${icon('info')}<span class="nav-full">使用帮助</span><span class="nav-short">帮助</span></button>
 <div class="nav-footer"><span class="row"><i class="dot good"></i>本地工作区</span><span>BarChip · UI Preview</span></div></div>`;
}
function renderExplorer(){ $('#explorer').innerHTML=''; }
function renderTabs(){
 $('#worktabs').innerHTML='';
 const label=pages[state.page].parent?'测试参数':'工作区';
 $('#breadcrumb').innerHTML=`<span>${label}</span>${icon('right')}<span class="current-location">${pages[state.page].name}</span>`;
}
function stationSelect(){return `<label class="scope-select"><span>当前工位</span><select id="station-select" aria-label="当前工位" ${state.running||state.paused?'disabled':''}>
 ${stationNames.map((name,i)=>`<option value="${i}" ${state.station===i?'selected':''}>${name}</option>`).join('')}</select></label>`}
function parameterNavigation(){
 const current=state.page==='params'?state.paramTab:state.page;
 const items=[['liv','测试条件'],['metering','计量点'],['spectral','光谱'],['classification','分档'],['curves','曲线'],['flow','流程'],['csv','导出配置']];
 return `<div class="module-scope">${stationSelect()}<span class="scope-note">${state.page==='csv'?'公共导出配置':'配置按工位独立保存'}</span></div>
 <nav class="module-tabs" aria-label="测试参数分类">${items.map(([id,label])=>`<button data-param-tab="${id}" class="${current===id?'active':''}" aria-current="${current===id?'page':'false'}">${label}</button>`).join('')}
 <label class="more-conditions"><span class="sr-only">其他测试条件</span><select id="more-conditions" aria-label="其他测试条件"><option value="">其他条件</option>${[['ea','EA 测试'],['temperature','温度条件'],['qualification','合格条件']].map(([v,t])=>`<option value="${v}" ${current===v?'selected':''}>${t}</option>`).join('')}</select></label></nav>`;
}
''')
replace('function operationPage()', 'function paramPage()', r'''
function operationPage(){
 const status=state.running?'测试中':state.paused?'已暂停':'准备就绪';
 const active=state.selectedBar<=14?24:state.tick;
 return `<div class="page-heading operation-heading">
 <div><h1>生产测试</h1><p><span>DFB-1310</span><span class="heading-separator">/</span>LOT-20261024</p></div>
 <div class="actions run-actions"><button class="btn primary" data-action="start" ${state.running?'disabled':''}>${icon('play')}${state.paused?'继续测试':'开始测试'}</button>
 <button class="btn" data-action="pause" aria-label="暂停演示" ${!state.running?'disabled':''}>${icon('pause')}暂停</button>
 <button class="btn danger" data-action="stop" aria-label="停止演示" ${!state.running&&!state.paused?'disabled':''}>${icon('stop')}停止</button></div></div>
 <section class="run-overview" aria-label="当前测试任务">
 <div class="task-state"><span class="eyebrow">当前任务</span><strong><i class="dot ${state.paused?'warn':'good'}"></i>${status}</strong><button class="text-action" data-action="devices-detail">测试设备就绪 ${icon('right')}</button></div>
 <div class="overview-metric"><span>综合良率</span><strong class="good">95.83<small>%</small></strong><p>322 OK / 336 Chip</p></div>
 <div class="overview-metric"><span>已完成 Bar</span><strong>14 <small>/ 34</small></strong><p>本盒完成 41.2%</p></div>
 <div class="overview-config"><label class="scope-select"><span>测试模式</span><select id="test-mode" aria-label="测试模式" ${state.running||state.paused?'disabled':''}><option value="independent" ${state.modeTest==='independent'?'selected':''}>独立测试</option><option value="sequential" ${state.modeTest==='sequential'?'selected':''}>依次测试</option></select></label><button class="text-action" data-action="magazine">${icon('box')}查看料盒与 Chip ${icon('right')}</button></div>
 </section>
 <div class="testing-workspace">
 <section class="station-panel" aria-label="工位运行"><div class="station-panel-heading"><h2>工位运行</h2><span class="muted">04</span></div>
 <div class="station-list">${stationNames.map((name,i)=>`<button class="station-row ${state.station===i?'active':''}" data-station="${i}" aria-pressed="${state.station===i}" ${state.running||state.paused?'disabled':''}>
 <span class="station-index">0${i+1}</span><span class="station-row-main"><strong>${name}</strong><span>${i===state.station?status:'待机'}</span></span>${state.station===i?icon('right'):'<i class="dot muted"></i>'}</button>`).join('')}</div>
 <div class="station-panel-note"><span>当前工位节拍</span><strong class="mono">1.28 <small>s / Chip</small></strong></div>
 </section>
 <section class="measurement-panel" aria-label="当前工位曲线与测量结果">
 <div class="measurement-heading"><div><h2>${stationNames[state.station]}</h2><p>Bar B${String(state.selectedBar).padStart(3,'0')} <span>·</span> Chip ${String(state.selectedChip).padStart(2,'0')}</p></div><span class="pill ${state.running?'good':''}"><i class="dot"></i>${state.running?'采集中':state.paused?'采集暂停':'最近样本'}</span></div>
 <div class="readings-strip"><div><span>光功率 Po</span><strong class="mono">26.83 <small>mW</small></strong></div><div><span>正向电压 Vf</span><strong class="mono">1.248 <small>V</small></strong></div><div><span>中心波长 λc</span><strong class="mono">1310.24 <small>nm</small></strong></div></div>
 <div class="chart-grid"><article class="chart-card"><div class="chart-header"><h3>LIV 特性</h3><button class="icon-btn" data-chart="liv" title="放大 LIV 曲线" aria-label="放大 LIV 曲线">${icon('expand')}</button></div>${chartSvg('liv')}<div class="legend"><span><i class="dot" style="background:var(--accent)"></i>光功率 Po</span><span><i class="dot" style="background:var(--plot2)"></i>Vf 归一化趋势</span></div></article>
 <article class="chart-card"><div class="chart-header"><h3>光谱分布</h3><button class="icon-btn" data-chart="spectral" title="放大光谱曲线" aria-label="放大光谱曲线">${icon('expand')}</button></div>${chartSvg('spectral')}<div class="legend"><span><i class="dot" style="background:var(--accent)"></i>100 mA</span><span>中心波长 / 半高宽</span></div></article></div>
 <div class="sample-progress"><span>本站 Chip 进度</span><div class="progress"><i style="width:${active/24*100}%"></i></div><strong class="mono">${active} / 24</strong><button class="text-action" data-action="magazine">查看明细 ${icon('right')}</button></div>
 </section></div>`;
}
function openMagazine(){
 const done=state.selectedBar<=14;
 modal('上料盒与 Chip 明细',`<p>上料盒 01 · 17 × 2 孔 · 每根 Bar 24 Chip</p><div class="magazine-dialog-layout"><section><h3>选择 Bar</h3><div class="magazine">${Array.from({length:34},(_,i)=>`<button class="slot ${i<14?'done':''} ${state.selectedBar===i+1?'selected':''}" data-bar="${i+1}" aria-pressed="${state.selectedBar===i+1}"><span>${String(i+1).padStart(2,'0')}</span><span>B${String(i+1).padStart(3,'0')}${i<14?' ✓':''}</span></button>`).join('')}</div></section>
 <section class="bar-detail"><div class="row between"><h3>Bar B${String(state.selectedBar).padStart(3,'0')}</h3><span class="pill">${done?'已完成':'待测 / 演示'}</span></div><p class="help">选择 Chip 查看其位置，曲线为固定预览样本。</p><div class="chip-grid">${Array.from({length:24},(_,i)=>`<button class="chip ${(done||i<state.tick)?(i===7?'ng':'done'):''} ${state.selectedChip===i+1?'active':''}" data-chip="${i+1}" aria-label="Chip ${i+1}" aria-pressed="${state.selectedChip===i+1}">${String(i+1).padStart(2,'0')}</button>`).join('')}</div><div class="detail-row"><span>当前 Chip</span><span>${state.selectedChip}</span></div><div class="detail-row"><span>所属工位</span><span>${stationNames[state.station]}</span></div><p class="help">${state.modeTest==='independent'?'独立测试：本站测完整根 Bar 后完成。':'依次测试：全部工位测完后形成最终判定。'}</p></section></div>`,760);
}
''')
replace('function paramNav()', 'function flowPage()', 'function paramNav(){return parameterNavigation()}')
replace('function renderPage()', 'function filteredRecords()', r'''
function renderPage(){
 const fn={operation:operationPage,params:paramPage,flow:flowPage,hardware:hardwarePage,calibration:calibrationPage,users:usersPage,classification:classificationPage,csv:csvPage,curves:curvesPage};
 $('#page').innerHTML=fn[state.page]();$('#page').dataset.screen=state.page;
 if(['flow','classification','csv','curves'].includes(state.page))$('#page .page-heading').insertAdjacentHTML('afterend',parameterNavigation());
 if(state.page==='hardware'){
   $('#page .page-heading').insertAdjacentHTML('afterend',`<nav class="module-tabs hardware-tabs" aria-label="系统配置分类">${[['devices','硬件配置'],['database','数据配置'],['storage','数据存储'],['factory','工厂模式']].map(([key,label])=>`<button data-hardware-section="${key}" class="${state.hardwareSection===key?'active':''}">${label}${key==='storage'||key==='factory'?'<span class="planned-tag">规划中</span>':''}</button>`).join('')}</nav>`);
   if(state.hardwareSection==='devices'){const list=$('#page .device-grid'),panel=$('#page>.panel');if(list&&panel){const wrap=document.createElement('div');wrap.className='device-workspace';list.before(wrap);wrap.append(list,panel)}}
 }
 if(['operation','flow'].includes(state.page))$('#page').insertAdjacentHTML('beforeend','<section class="bottom-panel" id="bottom-panel" aria-label="测试记录和日志"></section>');
 if(state.page==='params'){
   const scope=state.station+':'+state.paramTab;
   for(const [id,value]of Object.entries(state.formValues[scope]||{})){const el=document.getElementById(id);if(el)el.value=value}
 }
 if(state.page==='classification'&&state.grades){for(const g of state.grades){$('[data-grade="'+g.n+'-min"]').value=g.min;$('[data-grade="'+g.n+'-max"]').value=g.max}}
 if(state.page==='curves'&&state.curveSettings){const c=state.curveSettings;$('#curve-name').value=c.name;$('#curve-min').value=c.min;$('#curve-max').value=c.max;$('#curve-type').value=c.type}
 hydrateIcons($('#page'));renderBottom();
}
function renderInspector(){
 const show=state.page==='flow'&&state.inspectorOpen;
 $('#workspace').classList.toggle('with-inspector',show);
 if(!show){$('#inspector').innerHTML='';return}
 const n=state.flowNodes[state.selectedNode];
 $('#inspector').innerHTML=`<div class="inspector-title"><h2>节点属性</h2><button class="icon-btn" data-action="toggle-inspector" aria-label="关闭节点属性">${icon('close')}</button></div>
 <div class="detail-group"><span class="pill accent">${icon(n.icon)}${esc(n.type)}</span><div class="form-grid" style="grid-template-columns:1fr">${field('显示名称','node-name',n.name,'','text')}${field('超时时间','node-timeout',n.timeout??5000,'ms')}${field('失败重试','node-retry',n.retry??0,'次')}</div><button class="btn primary" data-action="save-node" style="width:100%;margin-top:20px">应用属性</button></div>
 <div class="detail-group"><h3>绑定工位</h3><p>${stationNames[state.station]}</p><p class="help">节点使用当前工位的设备与参数。</p></div>`;
}
''')
replace('function renderBottom()', 'function renderThemeChoices()', r'''
function renderBottom(){
 const host=$('#bottom-panel');if(!host)return;
 const records=filteredRecords();const isFlow=state.page==='flow';
 if(isFlow)state.bottom='logs';
 const open=!state.bottomCollapsed;
 host.classList.toggle('collapsed',!open);
 host.innerHTML=`<div class="bottom-tabs">
 ${isFlow?'':`<button data-bottom="records" class="${state.bottom==='records'?'active':''}" aria-expanded="${open&&state.bottom==='records'}">测试记录 <span class="record-count">${state.records.length}</span></button>`}
 <button data-bottom="logs" class="${state.bottom==='logs'?'active':''}" aria-expanded="${open&&state.bottom==='logs'}">${isFlow?'试运行日志':'运行日志'}</button>
 <span class="spacer"></span><button class="text-action" data-action="toggle-bottom" aria-expanded="${open}" aria-label="${open?'收起':'展开'}记录面板">${open?'收起':'展开'}${icon(open?'minus':'plus')}</button></div>
 ${!open?'':state.bottom==='records'?`<div class="record-content"><div class="record-toolbar"><span class="muted">${records.length} 条记录 · 当前筛选结果</span><div class="record-tools"><label class="record-filter-label"><span>判定</span><select id="record-filter" aria-label="筛选判定结果"><option value="all" ${state.recordFilter==='all'?'selected':''}>全部结果</option><option value="ok" ${state.recordFilter==='ok'?'selected':''}>OK</option><option value="ng" ${state.recordFilter==='ng'?'selected':''}>NG</option></select></label><button class="btn" data-action="export-csv" aria-label="导出筛选记录">${icon('download')}导出 CSV</button></div></div><div class="table-wrap"><table><thead><tr><th>时间</th><th>工位</th><th>Bar / Chip</th><th>Po / mW</th><th>Vf / V</th><th>λc / nm</th><th>判定</th></tr></thead><tbody>${records.length?records.map(r=>`<tr><td class="mono muted">${r.time}</td><td>${esc(r.station)}</td><td class="mono">${r.bar} / ${String(r.chip).padStart(2,'0')}</td><td class="mono">${r.power}</td><td class="mono">${r.vf}</td><td class="mono">${r.wave}</td><td class="${r.ok?'good':'bad'}">${r.ok?'✓ OK':'× NG'}</td></tr>`).join(''):'<tr><td colspan="7" class="muted">没有匹配记录，请修改筛选条件。</td></tr>'}</tbody></table></div></div>`:
 `<div class="record-content log-content">${state.logs.map(l=>`<div class="log-line"><span class="mono muted">${l.time}</span><span class="mono ${l.kind==='OK'?'good':l.kind==='WARN'?'warn':'accent'}">${l.kind}</span><span>${esc(l.text)}</span></div>`).join('')}</div>`}`;
}
function render(){
 renderRail();renderExplorer();renderTabs();renderPage();renderInspector();
 $('#status-context').textContent=(state.modeTest==='independent'?'独立测试':'依次测试')+' · '+stationNames[state.station];hydrateIcons();
}
''')
replace('function updateRun()', 'function startRun()', r'''
function updateRun(){
 if(state.page==='operation'){const scroll=$('#page').scrollTop;renderPage();$('#page').scrollTop=scroll}
 renderBottom();$('#status-state').textContent=state.running?'正在模拟测试':state.paused?'模拟测试已暂停':'工作台就绪';
}
''')
s=re.sub(r" 'toggle-explorer'\(\)\{[^\n]+", " 'toggle-explorer'(){const w=$('#workspace');if(innerWidth<=760)w.classList.toggle('nav-expanded');else w.classList.toggle('nav-collapsed')},",s)
s=re.sub(r" 'toggle-inspector'\(\)\{[^\n]+", " 'toggle-inspector'(){state.inspectorOpen=!state.inspectorOpen;renderInspector()},",s)
s=s.replace("const actions={",r'''const actions={
 magazine:openMagazine,
 'devices-detail'(){modal('当前工位 · 测试设备',`<p>${stationNames[state.station]}使用以下设备。</p>${state.devices.slice(0,2).map(d=>`<div class="device-mini">${icon(d.icon)}<div class="grow"><strong>${esc(d.name)}</strong><p>${esc(d.model)}</p></div><span class="pill ${d.connected?'good':''}">${d.connected?'已连接':'未连接'}</span></div>`).join('')}`,540)},''')
s=s.replace("'trial-flow'(){if(flowTimer)return;state.selectedNode=0;state.bottom='logs';", "'trial-flow'(){if(flowTimer)return;state.selectedNode=0;state.bottom='logs';state.bottomCollapsed=false;")
# Context-specific interactions use exactly one parent navigation and one detail surface.
a=s.index('if(d.station!==undefined)');b=s.index('if(d.paramTab)',a)
s=s[:a]+"if(d.station!==undefined){changeStation(+d.station);return}"+s[b:]
s=s.replace("if(['flow','classification','curves'].includes(d.paramTab))navigate(d.paramTab);else{state.paramTab=d.paramTab;renderPage()}","if(['flow','classification','curves','csv'].includes(d.paramTab))navigate(d.paramTab);else{state.paramTab=d.paramTab;if(state.page!=='params')navigate('params');else{renderPage();renderTabs()}}")
s=s.replace("if(d.bottom){state.bottom=d.bottom;state.bottomCollapsed=false;renderBottom();return}","if(d.bottom){state.bottom=d.bottom;state.bottomCollapsed=false;renderBottom();return}")
a=s.index('if(d.node!==undefined)');b=s.index('if(d.chart)',a)
s=s[:a]+r'''if(d.node!==undefined){state.selectedNode=+d.node;state.inspectorOpen=true;renderPage();renderInspector();return}
if(d.bar!==undefined){if(state.running||state.paused){notify('请先停止演示，再切换 Bar。');return}state.selectedBar=+d.bar;state.selectedChip=1;renderPage();openMagazine();return}
if(d.chip){state.selectedChip=+d.chip;renderPage();openMagazine();return}
'''+s[b:]
s=s.replace("document.addEventListener('change',e=>{", "document.addEventListener('change',e=>{if(e.target.id==='station-select'){changeStation(+e.target.value);return}if(e.target.id==='more-conditions'&&e.target.value){state.paramTab=e.target.value;navigate('params');return}")
# Move prototype implementation explanations out of the user's main workflow.
s=s.replace('当前工位 · 浏览器演示保存','当前工位')
s=s.replace('应用于当前工位 · 浏览器演示保存','应用于当前工位')
s=s.replace('曲线用于布局预览；保存后更新参数摘要，不执行真实采样。','根据扫描范围查看采样点数。')
s=s.replace('改动先保存在本页草稿中。验证通过后可保存到当前浏览器；切换页面时草稿会保留。','修改后保存生效。切换页面会保留未保存的草稿。')
s=s.replace('连接状态与参数修改均为本地演示','连接参数')
s=s.replace('<div class="notice">流程仍使用每个工位独立配置的结构。此处为节点选择、属性修改、插入节点与逐步试运行演示，不执行 C# 脚本。</div>','')
s=s.replace('<div class="notice">保留现有 PermissionManagementView 的角色与授权概念。这里演示界面层的角色切换，不修改实际账号或授权数据。</div>','')
s=s.replace('<div class="notice">使用右侧统一展示上下文，减少页面中重复的工位与设备信息。</div>','')
s=s.replace("help(){modal('工作台使用说明',", "help(){modal('工作台使用说明',")
s=s.replace('窗口较窄时，可通过页面左上角与页签右侧按钮展开导航和详情。','左侧为一级模块，页面内为当前模块的子分类。测试记录与日志按需展开；导出固定放在记录筛选区。')
s=s.replace('顶部“外观”提供 4 组 × 深浅两种主题。','顶部主题入口提供 4 组 × 深浅两种主题。')

css=r'''
/* Revision 2: module → task → detail. Navigation and data actions are scoped. */
:root{--font:14px}
.app{grid-template-rows:46px minmax(0,1fr) 27px}
.titlebar{background:var(--rail);gap:10px;padding:0 17px}
.brand{min-width:172px;font-size:14px}.brand .version{display:none}
.title-search{background:transparent;max-width:unset;width:auto;flex:0;margin-left:auto;margin-right:12px;padding:5px;color:var(--muted)}
.title-search>span:not(:first-child),.title-search>.spacer,.title-search kbd{display:none}
.title-actions{gap:8px}.title-actions>.layout-toggle{display:none}.title-actions>.theme-trigger{background:transparent;padding:5px 8px;font-size:12px;color:var(--muted)}
.title-actions>.theme-trigger>.icon:last-child{width:12px}.profile-avatar{background:var(--raised);color:var(--muted);width:28px;height:28px}
#workspace{grid-template-columns:184px minmax(0,1fr);gap:0;padding:0;min-height:0;background:var(--base)}
#workspace.with-inspector{grid-template-columns:184px minmax(0,1fr) 290px}
#workspace.nav-collapsed{grid-template-columns:64px minmax(0,1fr)}
#workspace.nav-collapsed.with-inspector{grid-template-columns:64px minmax(0,1fr) 290px}
#explorer{display:none!important}
#rail{background:var(--rail);padding:20px 12px 16px;align-items:stretch;gap:7px;overflow-y:auto}
.nav-section-label{font-size:11px;color:var(--muted);padding:0 12px 12px;letter-spacing:.5px}
#rail>button,#rail .rail-bottom>button{width:100%;height:44px;min-height:44px;display:flex;flex-direction:row;justify-content:flex-start;gap:12px;padding:0 12px;font-size:13px;border-radius:6px;white-space:nowrap}
#rail .icon{width:18px;height:18px}#rail>button.active{background:var(--selected);color:var(--accent)}
#rail .rail-bottom{gap:12px;margin-top:auto;padding-top:28px}.nav-short{display:none}
.nav-footer{padding:8px 12px 0;display:flex;flex-direction:column;gap:8px;color:var(--muted);font-size:11px}
#workspace.nav-collapsed #rail{padding:20px 5px 12px}
#workspace.nav-collapsed #rail button{flex-direction:column;justify-content:center;height:52px;gap:3px;padding:6px 0;font-size:10px}
#workspace.nav-collapsed .nav-full,#workspace.nav-collapsed .nav-section-label,#workspace.nav-collapsed .nav-footer{display:none}
#workspace.nav-collapsed .nav-short{display:inline}
.workarea{border-radius:0;background:var(--base);overflow:hidden}.work-content{background:var(--base)}
#worktabs{display:none}#breadcrumb{padding:17px 30px 0;min-height:35px;font-size:12px;gap:8px;flex:none}
#breadcrumb .current-location{color:var(--muted)}
.page-scroll{padding:18px 30px 30px;scrollbar-gutter:stable;overflow:auto}
.page-heading{margin-bottom:24px;align-items:center;gap:24px;flex-wrap:nowrap}
.page-heading h1{font-size:27px;line-height:1.25;letter-spacing:0;font-weight:600}
.page-heading p{font-size:13px;margin-top:9px;line-height:1.5;color:var(--muted)}
.page-heading .actions{flex-wrap:nowrap}.heading-separator{margin:0 12px;color:var(--muted)}
.btn{min-height:37px;padding:8px 14px;border-radius:6px;font-size:13px;font-weight:500}
.run-actions .btn.primary{padding:9px 22px;min-height:40px}.run-actions .btn:not(.primary){background:transparent}
.run-overview{display:grid;grid-template-columns:1.15fr 1fr 1fr 1.15fr;align-items:center;gap:28px;padding:23px 26px;background:var(--surface);border-radius:10px;margin-bottom:22px}
.task-state{display:flex;flex-direction:column;gap:8px}.task-state>.eyebrow{font-size:12px;font-weight:400;letter-spacing:0}
.task-state>strong{font-size:23px;font-weight:500;display:flex;align-items:center;gap:10px}.task-state>strong .dot{width:8px;height:8px}
.text-action{font-size:12px;display:inline-flex;align-items:center;gap:6px;color:var(--muted);min-height:28px;text-align:left;border-radius:4px;padding:2px 0}
.text-action .icon{width:14px;height:14px}.text-action:hover{color:var(--text);background:transparent!important}
.overview-metric>span{display:block;color:var(--muted);font-size:12px}.overview-metric>strong{display:block;font-size:29px;font-variant-numeric:tabular-nums;line-height:1.5;font-weight:500}
.overview-metric strong small{font-size:15px;color:var(--muted);font-weight:400}.overview-metric p{font-size:11px;color:var(--muted)}
.scope-select{display:flex;align-items:center;gap:10px;color:var(--muted);font-size:12px;min-width:0}
.scope-select select{width:150px;background:var(--raised);min-height:35px;padding:7px 10px;color:var(--text);font-size:13px}
.overview-config{display:flex;flex-direction:column;align-items:flex-start;gap:14px}.overview-config .scope-select{flex-wrap:wrap;gap:8px}
.overview-config .scope-select select{width:121px}
.testing-workspace{display:grid;grid-template-columns:200px minmax(0,1fr);gap:18px;align-items:stretch}
.station-panel{background:var(--surface);border-radius:10px;padding:18px 10px;display:flex;flex-direction:column;min-width:0}
.station-panel-heading{display:flex;justify-content:space-between;align-items:center;padding:0 8px 18px;font-size:12px}
.station-panel-heading h2{font-size:14px}.station-list{display:grid;gap:8px}
.station-row{display:flex;align-items:center;gap:10px;padding:14px 9px;width:100%;border-radius:7px;text-align:left;background:transparent;color:var(--muted);min-height:72px}
.station-row.active{background:var(--selected);color:var(--accent)}.station-row:disabled{opacity:1;cursor:default}
.station-index{font-size:12px;font-family:Consolas,monospace}.station-row-main{display:flex;flex-direction:column;gap:5px;flex:1;min-width:0}
.station-row-main strong{font-size:14px;font-weight:500;white-space:nowrap}.station-row-main>span{font-size:11px;color:var(--muted)}.station-row>.icon{width:14px;height:14px}
.station-panel-note{margin-top:auto;padding:28px 9px 4px;display:flex;flex-direction:column;gap:8px;font-size:11px;color:var(--muted)}
.station-panel-note>strong{font-size:18px;font-weight:400;color:var(--text)}.station-panel-note small{font-size:11px;color:var(--muted)}
.measurement-panel{background:var(--surface);padding:22px;border-radius:10px;min-width:0}
.measurement-heading{display:flex;align-items:center;justify-content:space-between;gap:16px;margin-bottom:19px}
.measurement-heading h2{font-size:19px;font-weight:600}.measurement-heading p{font-size:12px;color:var(--muted);margin-top:5px}.measurement-heading p span{margin:0 7px}
.readings-strip{display:grid;grid-template-columns:1fr 1fr 1.2fr;gap:22px;padding:0 0 22px}
.readings-strip>div{display:flex;flex-direction:column;gap:7px}.readings-strip span{font-size:12px;color:var(--muted)}
.readings-strip strong{font-size:21px;font-weight:400;color:var(--text)}.readings-strip small{font:12px "Segoe UI",sans-serif;color:var(--muted)}
.chart-grid{grid-template-columns:1.2fr 1fr;gap:16px}.chart-card{background:var(--side);padding:14px 15px;border-radius:7px;min-width:0}
.chart-header{margin-bottom:8px}.chart-header h3{font-size:13px;font-weight:500}.chart{height:clamp(185px,24vh,275px)}
.chart text{font-size:13px}.legend{font-size:11px;gap:12px}.sample-progress{display:flex;align-items:center;gap:15px;margin-top:18px;color:var(--muted);font-size:12px}
.sample-progress .progress{flex:1;height:5px;background:var(--raised)}.sample-progress>strong{font-size:12px;font-weight:400;color:var(--text)}
#bottom-panel{margin-top:18px;background:var(--surface);border-radius:8px;padding:0 17px;max-height:none;overflow:visible}
#bottom-panel.collapsed{max-height:none;overflow:visible}.bottom-tabs{min-height:53px;margin:0;gap:8px}
.bottom-tabs button{font-size:13px;min-height:33px;padding:7px 11px}.bottom-tabs button.active{background:var(--side);color:var(--text)}
.bottom-tabs>.text-action{background:transparent}.record-count{font-size:11px;margin-left:6px;color:var(--muted);background:var(--raised);padding:1px 5px;border-radius:4px}
.record-content{padding:2px 0 15px}.record-toolbar{display:flex;justify-content:space-between;align-items:center;gap:16px;flex-wrap:wrap;padding:10px 0 15px;font-size:12px}
.record-tools{display:flex;align-items:center;gap:12px}.record-filter-label{display:flex;align-items:center;gap:9px;color:var(--muted)}
.record-filter-label select{width:125px;background:var(--raised);font-size:12px;min-height:35px}
#bottom-panel .table-wrap{max-height:290px;overflow:auto}#bottom-panel td{font-size:12px;padding:11px 12px;background:var(--side)}#bottom-panel th{padding:9px 12px;font-size:12px}
.log-content{max-height:280px;overflow:auto}.log-line{font-size:12px;padding:8px 11px;background:var(--side)}
#inspector{display:none;position:static;width:auto;box-shadow:none;border-radius:0;background:var(--surface);padding:24px 20px}
#workspace.with-inspector #inspector{display:block}.inspector-title{margin-bottom:23px}.inspector-title h2{font-size:18px}
.module-scope{display:flex;align-items:center;gap:20px;margin:0 0 18px}.scope-note{font-size:12px;color:var(--muted)}
.module-tabs{display:flex;align-items:center;gap:4px;overflow-x:auto;margin:0 0 23px;padding:5px;background:var(--surface);border-radius:7px;min-height:47px;flex-wrap:wrap}
.module-tabs button{padding:8px 15px;min-height:36px;color:var(--muted);font-size:13px;white-space:nowrap;border-radius:5px}
.module-tabs button.active{color:var(--accent);background:var(--selected)}
.more-conditions{margin-left:auto}.more-conditions select{background:transparent;color:var(--muted);font-size:12px;min-height:34px;padding:6px 10px;width:111px}
.planned-tag{margin-left:7px;font-size:10px;color:var(--muted)}.sr-only{position:absolute;width:1px;height:1px;padding:0;overflow:hidden;clip:rect(0,0,0,0);white-space:nowrap}
.form-layout{grid-template-columns:minmax(0,1.25fr) minmax(300px,.85fr);gap:22px;align-items:start}
.panel{background:var(--surface);padding:26px;border-radius:10px;margin-bottom:20px}.panel h2{font-size:18px}.panel>.muted{font-size:13px;margin-top:7px}
.preview-panel{display:block}.preview-panel .panel h2{font-size:15px}.preview-panel>.notice{background:transparent;padding:0 8px;font-size:12px}
.form-grid{gap:22px 26px;margin-top:23px}.field{font-size:13px}.field>span{margin-bottom:9px}.field input,.field select{min-height:40px;padding:10px 12px;background:var(--raised)}
.unit-input em{top:11px}.form-footer{margin-top:23px}.notice{font-size:12px;background:var(--side);color:var(--muted)}
.device-workspace{display:grid;grid-template-columns:235px minmax(0,1fr);gap:22px;align-items:start}.device-grid{display:grid;grid-template-columns:1fr;gap:8px;background:var(--surface);padding:12px;border-radius:9px;margin:0}
.device-card{padding:16px;background:transparent}.device-card>.icon{width:19px;height:19px;float:left;margin:0 10px 0 0}.device-card h3{margin:0 0 6px;font-size:14px}.device-card p{font-size:12px;margin-left:29px}.device-card .pill{margin:12px 0 0 29px;font-size:11px}
.device-card.active{background:var(--selected)}.device-workspace>.panel{margin:0}.device-workspace .panel h2{font-size:20px}
.flow-canvas{min-height:480px;background-color:var(--surface);padding:35px 30px}.flow-node{background:var(--raised);min-width:285px;padding:17px 20px}.flow-node p{font-size:12px}.flow-path{min-width:330px}
.table-tools{background:var(--surface);padding:15px 18px;margin:0 0 14px;border-radius:8px}.large-table td{background:var(--surface);padding:16px}.large-table th{font-size:12px;padding:10px 16px}
.csv-fields .csv-field,.mini-stat{background:var(--side)}.empty{background:var(--surface)}
.magazine-dialog-layout{display:grid;grid-template-columns:240px 1fr;gap:25px;margin-top:20px}.magazine-dialog-layout .magazine{grid-template-rows:repeat(17,28px);gap:5px}
.magazine-dialog-layout .slot{font-size:12px;background:var(--side)}.magazine-dialog-layout .slot.selected{background:var(--selected)}
.magazine-dialog-layout .slot.done{background:color-mix(in srgb,var(--success) 12%,var(--side))}
.bar-detail{background:var(--side);padding:18px;border-radius:8px}.bar-detail .chip-grid{grid-template-columns:repeat(6,minmax(0,1fr));margin:22px 0}.bar-detail .chip{height:35px;font-size:12px}
.statusbar{background:var(--rail);font-size:11px;color:var(--muted);gap:14px;padding:0 17px}.statusbar .hide-small,.statusbar .mode-status,.statusbar [data-action="themes"]{display:none}
.statusbar>.pill{padding:0;background:transparent;color:var(--muted);font-size:10px}.statusbar>.good{color:var(--muted)}
@media(min-width:1750px){.page-scroll{padding:22px 38px 32px}#breadcrumb{padding-left:38px}.run-overview{padding:26px 30px}.testing-workspace{grid-template-columns:220px minmax(0,1fr);gap:22px}.measurement-panel{padding:26px}.chart{height:290px}.readings-strip strong{font-size:24px}.overview-metric>strong{font-size:32px}}
@media(max-width:1350px){#workspace{grid-template-columns:164px minmax(0,1fr)}#workspace.with-inspector{grid-template-columns:164px minmax(0,1fr)}.page-scroll{padding:15px 22px 24px}#breadcrumb{padding-left:22px}.testing-workspace{grid-template-columns:174px minmax(0,1fr);gap:14px}.measurement-panel{padding:18px}.run-overview{gap:20px;padding:19px 22px}.task-state>strong{font-size:21px}.overview-metric>strong{font-size:26px}.chart{height:180px}.chart-grid{gap:12px}.chart-card{padding:10px 12px}.page-heading{margin-bottom:18px}.page-heading h1{font-size:25px}.readings-strip{gap:12px;padding-bottom:18px}.readings-strip strong{font-size:18px}.station-row{padding:12px 7px;min-height:65px;gap:7px}.station-row-main strong{font-size:13px}.form-layout{grid-template-columns:1.2fr .85fr;gap:16px}.panel{padding:22px}.form-grid{gap:20px 16px}.device-workspace{grid-template-columns:205px minmax(0,1fr);gap:16px}#workspace.with-inspector #inspector{position:fixed;right:14px;top:58px;bottom:40px;width:300px;z-index:40;box-shadow:var(--shadow);border-radius:10px}}
@media(max-height:820px) and (min-width:1001px){#breadcrumb{padding-top:12px;min-height:29px}.page-scroll{padding-top:12px}.page-heading{margin-bottom:17px}.run-overview{padding:15px 22px;margin-bottom:16px}.task-state{gap:4px}.overview-metric>strong{font-size:25px}.measurement-panel{padding:17px}.measurement-heading{margin-bottom:14px}.readings-strip{padding-bottom:15px}.readings-strip strong{font-size:19px}.chart{height:170px}.station-row{min-height:62px;padding:10px 8px}.sample-progress{margin-top:14px}.bottom-tabs{min-height:48px}}
@media(max-width:1000px){#workspace,#workspace.with-inspector{grid-template-columns:145px minmax(0,1fr)}#rail{padding:20px 8px}#rail>button,#rail .rail-bottom>button{padding:0 10px;gap:9px;font-size:12px}.run-overview{grid-template-columns:1fr 1fr;gap:22px}.testing-workspace{grid-template-columns:1fr}.station-panel{padding:14px}.station-panel-heading{padding-bottom:12px}.station-list{grid-template-columns:repeat(4,minmax(0,1fr));gap:7px}.station-row{padding:10px;gap:0;justify-content:center;min-height:62px}.station-index,.station-row>.icon,.station-row>.dot,.station-panel-note{display:none}.station-row-main{align-items:center}.form-layout{grid-template-columns:1fr}.preview-panel{display:none}.device-workspace{grid-template-columns:1fr}.device-grid{grid-template-columns:repeat(3,minmax(0,1fr));padding:7px}.device-card{padding:12px 10px}.device-card p{margin-left:0}.device-card .pill{margin-left:0}.module-tabs{gap:2px}.module-tabs button{padding:8px 12px}}
@media(max-width:760px){#workspace,#workspace.with-inspector,#workspace.nav-collapsed,#workspace.nav-collapsed.with-inspector{grid-template-columns:58px minmax(0,1fr)}#rail{padding:16px 5px 12px}#rail>button,#rail .rail-bottom>button{flex-direction:column;justify-content:center;min-height:51px;height:51px;padding:6px 0;gap:4px;font-size:10px}.nav-full,.nav-section-label,.nav-footer{display:none}.nav-short{display:inline}.titlebar{padding:0 10px}.brand{min-width:unset}.title-actions{gap:3px}.title-search{margin-right:3px}.title-actions .theme-trigger{padding:5px}.theme-label{display:none}.title-actions .profile-avatar{display:none}.title-actions>.layout-toggle{display:inline-flex}.page-scroll{padding:15px 15px 22px}#breadcrumb{padding:13px 15px 0;font-size:11px}.page-heading{gap:12px;flex-wrap:wrap}.page-heading h1{font-size:24px}.page-heading p{font-size:12px}.page-heading .actions{gap:5px}.run-actions .btn.primary{padding:8px 15px;min-height:36px}.run-actions .btn{min-height:36px;padding:6px 10px;font-size:12px}.run-overview{gap:20px;padding:18px}.task-state>strong{font-size:22px}.overview-metric>strong{font-size:25px}.chart-grid{grid-template-columns:1fr}.chart{height:210px}.station-list{grid-template-columns:1fr 1fr}.station-row{min-height:55px}.readings-strip{grid-template-columns:1fr 1fr;gap:18px}.readings-strip>div:last-child{grid-column:1/-1}.measurement-heading h2{font-size:18px}.measurement-panel{padding:16px}.sample-progress{flex-wrap:wrap;gap:10px}.sample-progress>.text-action{margin-left:auto}.sample-progress .progress{min-width:70px}.record-toolbar{align-items:flex-start;gap:12px}.record-tools{flex-wrap:wrap;gap:8px;width:100%;justify-content:space-between}.record-filter-label{font-size:12px}.record-filter-label select{width:110px}.record-tools .btn{font-size:12px;min-height:35px;padding:7px 10px}.bottom-tabs{gap:3px}.bottom-tabs button{font-size:12px;padding:7px 8px}.record-count{display:inline!important}#bottom-panel{padding:0 10px}.module-scope{flex-wrap:wrap;gap:8px}.scope-note{display:none}.scope-select select{width:150px}.module-tabs{gap:3px;padding:4px;margin-bottom:18px}.module-tabs button{font-size:12px;padding:7px 10px;min-height:33px}.more-conditions{margin-left:0}.more-conditions select{width:100px;font-size:11px}.panel{padding:18px}.form-grid{grid-template-columns:1fr;gap:18px}.panel h2{font-size:17px}.form-footer{flex-wrap:wrap}.device-grid{grid-template-columns:1fr}.device-card p,.device-card .pill{margin-left:29px}.device-workspace{gap:15px}.device-card{padding:14px}.statusbar{padding:0 10px;gap:5px;font-size:10px}.statusbar>.pill{font-size:9px}.flow-canvas{padding:25px 12px}.flow-path{min-width:220px}.flow-node{min-width:220px;padding:13px 14px;gap:10px}.magazine-dialog-layout{grid-template-columns:1fr}.bar-detail{order:-1}.magazine-dialog-layout .magazine{grid-template-rows:repeat(17,29px)}#workspace.nav-expanded #rail{position:fixed;left:0;top:46px;bottom:27px;width:190px;z-index:35;box-shadow:var(--shadow);padding:20px 12px}#workspace.nav-expanded #rail button{flex-direction:row;justify-content:flex-start;height:44px;padding:0 12px;gap:10px;font-size:13px}#workspace.nav-expanded .nav-full,#workspace.nav-expanded .nav-section-label,#workspace.nav-expanded .nav-footer{display:initial}#workspace.nav-expanded .nav-short{display:none}}
'''
s=s.replace('</style>',css+'\n</style>')
p.write_text(s,encoding='utf-8')
print('Rebuilt module and task hierarchy.')
