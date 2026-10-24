from pathlib import Path

p = Path('docs/prototypes/cursor-workbench.html')
s = p.read_text(encoding='utf-8')
replacements = {
    'gap:28px;padding:23px 26px;background:var(--surface);border-radius:10px;margin-bottom:22px': 'gap:28px;padding:18px 26px;background:var(--surface);border-radius:10px;margin-bottom:20px',
    '.measurement-panel{background:var(--surface);padding:22px;': '.measurement-panel{background:var(--surface);padding:20px;',
    'gap:16px;margin-bottom:19px}': 'gap:16px;margin-bottom:14px}',
    'gap:22px;padding:0 0 22px}': 'gap:22px;padding:0 0 18px}',
    '.chart-card{background:var(--side);padding:14px 15px;': '.chart-card{background:var(--side);padding:12px 15px;',
    '.chart{height:clamp(185px,24vh,275px)}': '.chart{height:clamp(170px,22vh,245px)}',
    'gap:15px;margin-top:18px;color:var(--muted);font-size:12px}': 'gap:15px;margin-top:14px;color:var(--muted);font-size:12px}',
    "'toggle-bottom'(){state.bottomCollapsed=!state.bottomCollapsed;renderBottom()}": "'toggle-bottom'(){state.bottomCollapsed=!state.bottomCollapsed;renderBottom();revealTaskDetails()}",
    'state.bottom=d.bottom;state.bottomCollapsed=false;renderBottom();return': 'state.bottom=d.bottom;state.bottomCollapsed=false;renderBottom();revealTaskDetails();return',
    '调整显示名称后导出当前筛选记录。字段顺序对应下方列表。': '设置导出文件的列名与顺序。保存后，在“测试操作 → 测试记录”中筛选并导出。',
    '公共参数 / 导出配置 · ${list.length} 个字段': '导出文件设置 · ${list.length} 个字段',
}
for old, new in replacements.items():
    assert old in s, old
    s = s.replace(old, new)
start = s.index('@media(max-height:820px) and (min-width:1001px){', s.index('/* Revision 2'))
end = s.index('\n@media(max-width:1000px)', start)
s = s[:start] + '''@media(max-height:820px) and (min-width:1001px){
 #breadcrumb{padding-top:10px;min-height:27px}.page-scroll{padding-top:10px;padding-bottom:16px}
 .operation-heading{margin-bottom:14px}.operation-heading h1{font-size:24px}.operation-heading p{margin-top:5px}
 .run-overview{padding:12px 20px;margin-bottom:14px}.task-state{gap:4px}.task-state>.eyebrow{display:none}.overview-metric>strong{font-size:25px}.overview-config{gap:8px}
 .measurement-panel{padding:14px}.measurement-heading{margin-bottom:10px}.measurement-heading h2{font-size:18px}.readings-strip{padding-bottom:10px}.readings-strip>div{gap:3px}.readings-strip strong{font-size:19px}
 .chart-card{padding:10px 12px}.chart-header{margin-bottom:2px}.chart-header .icon-btn{height:26px}.chart{height:clamp(130px,calc(100dvh - 605px),170px)}
 .station-panel{padding:14px 10px}.station-panel-heading{padding-bottom:12px}.station-row{min-height:52px;padding:8px}.station-list{gap:6px}.station-panel-note{padding:12px 9px 0;gap:4px}.station-panel-note>strong{font-size:16px}
 .sample-progress{margin-top:10px}#bottom-panel{margin-top:12px}.bottom-tabs{min-height:44px}
}''' + s[end:]
s = s.replace('function renderBottom(){', '''function revealTaskDetails(){
 if(state.bottomCollapsed)return;
 const panel=$('#bottom-panel'),scroll=$('#page');
 if(panel&&scroll)scroll.scrollTop+=panel.getBoundingClientRect().top-scroll.getBoundingClientRect().top-12;
}
function renderBottom(){''')
p.write_text(s, encoding='utf-8')
