'use strict';
let editor,ready,activePath='',epoch=0,expanded=new Set(),docs=new Map(),modified=new Set(),dirtyTimers=new Map(),watchTimers=new Map(),auto=false,ideSave,branch='',view='term',terminalId='',terminals=new Map(),pendingTerm=new Map(),out='',errors='',treeVersion=0,treeSelection='',ideVisible=false;
function monacoReady(){if(!ready){ready=new Promise((ok,no)=>{require.config({paths:{vs:'vendor/vs'}});require(['vs/editor/editor.main'],()=>{syncEditorTheme();editor=monaco.editor.create($('#editor'),{model:null,automaticLayout:true,fontSize:13,fontFamily:'Consolas, monospace',minimap:{enabled:false},scrollBeyondLastLine:false,tabSize:4,accessibilitySupport:'auto'});editor.onDidChangeCursorPosition(()=>{status();editorActions()});editor.onDidChangeCursorSelection(editorActions);editor.addCommand(monaco.KeyMod.CtrlCmd|monaco.KeyCode.KeyS,()=>run(actions.save));ok()},no)})}return ready}
function lang(path){let ext=path.split('.').pop().toLowerCase();return ({js:'javascript',jsx:'javascript',ts:'typescript',tsx:'typescript',py:'python',cs:'csharp',json:'json',html:'html',css:'css',md:'markdown',ps1:'powershell',sql:'sql',xml:'xml',xaml:'xml',csproj:'xml',yaml:'yaml',yml:'yaml',sh:'shell',cpp:'cpp',rs:'rust',go:'go'})[ext]||'plaintext'}
function showIde(on){ideVisible=on;$('#ideToggle').setAttribute('aria-expanded',String(on));$('#splitter').hidden=!on;showAnimated($('#ide'),on,{x:14,y:0});queueState();if(on){run(refreshTree);requestAnimationFrame(()=>editor?.layout())}}
function hasDirty(p){return !!docs.get(p)?.dirty}
function status(){const d=docs.get(activePath),p=editor?.getPosition();$('#status').textContent=[branch,d&&lang(activePath),p&&d?'Стр '+p.lineNumber+' · Стл '+p.column:'',d?.encoding,d?.eol].filter(Boolean).join('     ·     ')}
function saveState(){clearTimeout(ideSave);if(!S.project)return;return rpc('ideState',{state:{tabs:[...docs].filter(([,d])=>!d.preview).map(([p,d])=>({path:p,pin:d.pin})),active:activePath,expanded:[...expanded],width:getComputedStyle(document.documentElement).getPropertyValue('--editor'),lower:getComputedStyle(document.documentElement).getPropertyValue('--low'),visible:ideVisible,auto}})}
function queueState(){clearTimeout(ideSave);ideSave=setTimeout(()=>run(saveState),350)}
async function safeSwitch(){if(busy)return false;let dirty=[...docs.values()].filter(d=>d.dirty);if(!dirty.length)return true;if(!confirm('Сохранить изменённые вкладки перед переходом? Отмена оставит проект открытым.'))return false;for(const d of dirty)await saveDoc(d);return true}
async function resetIde(){epoch++;clearTimeout(ideSave);for(let t of watchTimers.values())clearTimeout(t);watchTimers.clear();for(let t of dirtyTimers.values())clearTimeout(t);dirtyTimers.clear();for(let t of terminals.values()){t.ro.disconnect();t.term.dispose()}terminals.clear();pendingTerm.clear();terminalId='';$('#tty').replaceChildren();$('#sessions').replaceChildren();$('#lower').hidden=true;out=errors='';branch='';editor?.setModel(null);for(const d of docs.values())d.m.dispose();docs.clear();expanded.clear();modified.clear();activePath='';$('#tree').replaceChildren();drawTabs();status()}
async function restoreIde(st){st=st||{};auto=!!st.auto;$('#autosave').setAttribute('aria-pressed',String(auto));if(st.width)document.documentElement.style.setProperty('--editor',st.width);if(st.lower)document.documentElement.style.setProperty('--low',st.lower);expanded=new Set(st.expanded||[]);showIde(!!S.project && st.visible===true);for(const t of (st.tabs||[]).slice(0,20)){try{await openFile(t.path);docs.get(t.path).pin=t.pin}catch{}}if(st.active&&docs.has(st.active))activate(st.active);showIde(!!S.project&&st.visible===true);if(S.project)try{const info=await rpc('git',{op:'status'});branch=info.split('\n')[0].replace(/^## /,'').split('...')[0];status()}catch{}}
async function refreshTree(){if(!S.project||!ideVisible)return;let n=++treeVersion,frag=document.createDocumentFragment(),filter=$('#filefilter').value.toLowerCase();async function sub(p,depth){if(depth>14)return;for(const f of await rpc('list',{path:p})){if(n!==treeVersion)return;if(filter&&!f.directory&&!f.name.toLowerCase().includes(filter))continue;const b=btn((f.directory?(expanded.has(f.path)?'⌄  ':'›  '):'')+f.name,async()=>{treeSelection=f.path;if(f.directory){expanded.has(f.path)?expanded.delete(f.path):expanded.add(f.path);await refreshTree();queueState()}else await openFile(f.path)},modified.has(f.path)?'filemod':'');b.prepend(icon(f.directory?'folder':'file'));b.style.paddingLeft=(6+depth*12)+'px';b.draggable=true;b.title=f.path;b.ondragstart=e=>e.dataTransfer.setData('application/list-path',JSON.stringify(f));b.oncontextmenu=e=>{e.preventDefault();menu(b,[choice('Создать файл',()=>createFile(f.directory?f.path:f.path.split('/').slice(0,-1).join('/'))),choice('Создать папку',async()=>{let p=await ask('Новая папка',f.directory?f.path+'/':'');if(p){await rpc('mkdir',{path:p});await refreshTree()}}),choice('Копировать путь',()=>navigator.clipboard.writeText(f.path)),choice('Показать в проводнике',()=>rpc('reveal',{path:f.path})),...(!f.directory?[choice('Переименовать',()=>moveFile(f.path)),choice('В корзину',async()=>{if(confirm('Перенести '+f.path+' в корзину?')){await rpc('delete',{path:f.path});closeDoc(f.path,true);await refreshTree()}})]:[])])};if(f.directory){b.ondragover=e=>e.preventDefault();b.ondrop=e=>run(async()=>{let src=JSON.parse(e.dataTransfer.getData('application/list-path'));if(!src.directory)await moveFile(src.path,f.path+'/'+src.name)})}frag.append(b);if(f.directory&&expanded.has(f.path))await sub(f.path,depth+1)}}await sub('',0);if(n===treeVersion)$('#tree').replaceChildren(frag)}
async function moveFile(p,to){if(hasDirty(p))throw Error('Сначала сохрани файл.');to=to||await ask('Новое имя или путь',p);if(!to||to===p)return;await rpc('rename',{path:p,to});if(docs.has(p)){closeDoc(p,true);await openFile(to)}await refreshTree()}
async function createFile(dir=''){if(!S.project)return actions.project();let path=await ask('Создать файл',dir?dir+'/':'');if(path){await rpc('save',{path,text:'',hash:null});await openFile(path);await refreshTree()}}

let lastDirtySent = null;
function editorActions() {
    const dirty = [...docs.values()].some(doc => doc.dirty);
    if (dirty !== lastDirtySent) { lastDirtySent = dirty; rpc('editorDirty', { dirty }).catch(report); }
    const current = docs.get(activePath);
    $('#saveFile').disabled = !current || !current.dirty || current.truncated;
    $('#attachSelection').disabled = !current || !editor || editor.getSelection().isEmpty();
    $('#autosave').setAttribute('aria-pressed', String(auto));
}
function drawTabs() {
    const box = $('#tabs');
    box.replaceChildren();
    for (const [path, doc] of docs) {
        const tab = el('div', '', 'tab' + (activePath === path ? ' active' : ''));
        const select = btn((doc.pin ? '◆ ' : '') + path.split('/').pop() + (doc.dirty ? ' •' : ''), () => activate(path));
        select.title = path + (doc.dirty ? ' · Не сохранён' : '');
        select.setAttribute('aria-pressed', String(activePath === path));
        select.ondblclick = () => { doc.pin = !doc.pin; doc.preview = false; drawTabs(); queueState(); };
        tab.onauxclick = event => { if (event.button === 1) closeDoc(path); };
        select.oncontextmenu = event => {
            event.preventDefault();
            menu(select, [
                choice(doc.pin ? 'Открепить вкладку' : 'Закрепить вкладку', () => { doc.pin = !doc.pin; doc.preview = false; drawTabs(); queueState(); }),
                choice('Закрыть файл', () => closeDoc(path))
            ]);
        };
        const close = btn('', () => closeDoc(path), 'tab-close');
        close.append(icon('close'));
        close.setAttribute('aria-label', 'Закрыть ' + path);
        close.title = 'Закрыть файл';
        tab.append(select, close);
        box.append(tab);
    }
    $('#editEmpty').hidden = !!activePath;
    editorActions();
}
function closeDoc(p,force=false){let d=docs.get(p);if(!d||(!force&&d.dirty&&!confirm('Закрыть '+p+' без сохранения?')))return;if(activePath===p){editor.setModel(null);activePath=''}clearTimeout(dirtyTimers.get(p));docs.delete(p);d.m.dispose();if(!activePath&&docs.size)activate([...docs.keys()].at(-1));drawTabs();status();queueState()}
function activate(p,line=0){let d=docs.get(p);if(!d)return;activePath=p;editor.setModel(d.m);editor.updateOptions({readOnly:d.truncated});if(line){editor.setPosition({lineNumber:line,column:1});editor.revealLineInCenter(line)}drawTabs();status();queueState()}
async function openFile(p,line=0,preview=false){if(!S.project)return;const gen=epoch;showIde(true);await monacoReady();if(gen!==epoch)return;if(!docs.has(p)){const v=await rpc('read',{path:p});if(gen!==epoch)return;if(docs.has(p)){activate(p,line);return;}for(const [q,old] of docs)if(preview&&old.preview&&!old.dirty&&!old.pin)closeDoc(q,true);let m=monaco.editor.createModel(v.text,lang(p),monaco.Uri.parse('inmemory://project/'+p.split('/').map(encodeURIComponent).join('/')));let d={...v,m,dirty:false,pin:false,preview,loading:false};docs.set(p,d);m.onDidChangeContent(()=>{if(d.loading)return;d.dirty=true;d.preview=false;drawTabs();if(auto){clearTimeout(dirtyTimers.get(p));dirtyTimers.set(p,setTimeout(()=>run(()=>saveDoc(d)),800))}});if(v.truncated)notice('Открыт первый 1 МиБ в режиме чтения.')}else if(!preview)docs.get(p).preview=false;activate(p,line)}
async function saveDoc(d){if(!d||!d.dirty||d.truncated)return;const text=d.m.getValue();let v=await rpc('save',{path:d.path,text,hash:d.hash});d.hash=v.hash;d.dirty=d.m.getValue()!==text;drawTabs();status()}
async function external(p){const d=docs.get(p);if(!d)return;let v;try{v=await rpc('read',{path:p})}catch{if(!d.dirty)closeDoc(p,true);else notice('Файл недоступен на диске: '+p);return}if(v.hash===d.hash||!docs.has(p))return;if(d.dirty&&!confirm(p+' изменился на диске. Перезагрузить? Отмена сохранит твой черновик.'))return;d.loading=true;d.m.setValue(v.text);d.hash=v.hash;d.dirty=false;d.loading=false;drawTabs()}
function watchPath(p){clearTimeout(watchTimers.get(p));watchTimers.set(p,setTimeout(()=>run(async()=>{watchTimers.delete(p);await refreshTree();await external(p)}),350))}
async function showDiff(p){await monacoReady();const box=el('div');box.style.cssText='width:100%;height:46vh';const side=btn('Рядом / построчно',()=>{beside=!beside;diff.updateOptions({renderSideBySide:beside})});let beside=true;modal('Изменения · '+p.path,side,box);$('#modal').classList.add('wide');const diff=monaco.editor.createDiffEditor(box,{readOnly:true,renderSideBySide:true,automaticLayout:true,minimap:{enabled:false}}),orig=monaco.editor.createModel(p.before,lang(p.path)),mod=monaco.editor.createModel(p.after,lang(p.path));diff.setModel({original:orig,modified:mod});const dispose=()=>{setTimeout(()=>{diff.setModel(null);diff.dispose();orig.dispose();mod.dispose();},0);$('#modal').removeEventListener('close',dispose);$('#modal').removeEventListener('replacecontent',dispose)};
$('#modal').addEventListener('close',dispose,{once:true});$('#modal').addEventListener('replacecontent',dispose,{once:true})}
function attach(p,text,range){attached.push({path:p,text,range});chips();$('#prompt').focus()}
async function searchDialog(attachment){if(!S.project)return actions.project();let i=el('input');i.placeholder='Имя файла или фрагмент кода…';i.setAttribute('aria-label','Поиск по проекту');let res=el('div');modal(attachment?'Прикрепить файл':'Поиск по проекту',i,res);let version=0,timer;async function find(){let n=++version;let hits=i.value.trim()?await rpc('search',{query:i.value.trim()}):(await rpc('list',{path:''})).filter(f=>!f.directory).map(f=>({path:f.path,line:1,text:''}));if(n!==version)return;res.replaceChildren(...hits.map(h=>{let b=btn(h.path+' · '+h.line,async()=>{closeModal();if(attachment)attach(h.path);else await openFile(h.path,h.line)},'result');b.append(el('small',h.text));return b}));if(!hits.length)res.append(el('p',i.value.trim()?'Совпадений нет':'В корне нет файлов. Введи имя или часть текста для поиска во вложенных папках.'))}i.oninput=()=>{clearTimeout(timer);timer=setTimeout(()=>run(find),250)};i.focus();await find()}
let atTimer;function atSuggest(){clearTimeout(atTimer);const box=$('#suggest');box.hidden=true;let m=$('#prompt').value.match(/(?:^|\s)@([^\s@]+)$/);if(!m||!S.project)return;atTimer=setTimeout(()=>run(async()=>{let hits=await rpc('search',{query:m[1]});if(!$('#prompt').value.endsWith('@'+m[1]))return;box.replaceChildren(...[...new Set(hits.map(h=>h.path))].slice(0,5).map(p=>btn(p,()=>{fill($('#prompt').value.slice(0,-m[1].length-1));attach(p);box.hidden=true})));box.hidden=false}),250)}
$('#composer').ondragover=e=>e.preventDefault();$('#composer').ondrop=e=>run(async()=>{e.preventDefault();let data=e.dataTransfer.getData('application/list-path');if(!data)return;const f=JSON.parse(data);if(f.directory){let names=await rpc('list',{path:f.path});attach(f.path,names.map(x=>x.path).join('\n'),'содержимое папки')}else attach(f.path)});
function appendLog(s){out=(out+s).slice(-180000);if(view==='output')$('#log').textContent=out}
function termData(v){const t=terminals.get(v.id);if(t)t.term.write(v.data);else pendingTerm.set(v.id,(pendingTerm.get(v.id)||'')+v.data)}
async function showAgentTerminal(request) {
  try {
    showIde(true); $('#lower').hidden = false;
    const id = await newTerminal(request.shell === 'cmd' ? 'cmd' : 'PowerShell');
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
    const visible = !$('#ide').hidden && !$('#lower').hidden && $('#tty').getBoundingClientRect().height > 0 && !!terminals.get(id);
    await rpc('terminalVisible', { ticket: request.ticket, id, visible });
  } catch (error) { await rpc('terminalVisible', { ticket: request.ticket, id: '', visible: false }); throw error; }
}
async function newTerminal(shell='PowerShell'){if(!S.project)return actions.project();const id=await rpc('termOpen',{shell});terminalId=id;const host=el('div');$('#tty').append(host);const term=new Terminal({fontSize:12,fontFamily:'Consolas,monospace',theme:terminalTheme(),scrollback:2000}),fit=new FitAddon.FitAddon();term.loadAddon(fit);term.open(host);term.onData(text=>run(()=>rpc('termInput',{id,text})));term.onResize(s=>run(()=>rpc('termSize',{id,...s})));const ro=new ResizeObserver(()=>{if(host.clientWidth>0&&host.clientHeight>0)fit.fit()});ro.observe(host);terminals.set(id,{term,host,fit,shell,ro});term.write(pendingTerm.get(id)||'');pendingTerm.delete(id);consoleView('term');term.focus();return id;}
function consoleView(which){view=which;document.querySelectorAll('[data-console]').forEach(b=>b.classList.toggle('selected',b.dataset.console===which));$('#tty').hidden=which!=='term';$('#sessions').hidden=which!=='term';$('#log').hidden=which==='term';$('#log').textContent=which==='errors'?errors:out;const box=$('#sessions');box.replaceChildren();for(const [id,t] of terminals){t.host.hidden=id!==terminalId;box.append(btn(t.shell,()=>{terminalId=id;consoleView('term');t.term.focus()},id===terminalId?'selected':''))}box.append(btn('+ PS',()=>newTerminal()),btn('+ CMD',()=>newTerminal('cmd')),btn('×',async()=>{const t=terminals.get(terminalId);if(!t)return;await rpc('termClose',{id:terminalId});t.ro.disconnect();t.term.dispose();t.host.remove();terminals.delete(terminalId);terminalId=[...terminals.keys()].at(-1)||'';consoleView('term')}))}
document.querySelectorAll('[data-console]').forEach(b=>b.onclick=()=>consoleView(b.dataset.console));
async function gitView(){if(!S.project)return actions.project();let raw=await rpc('git',{op:'status'});const body=el('div'),msg=el('input');msg.placeholder='Сообщение коммита…';msg.setAttribute('aria-label','Сообщение коммита');body.append(el('pre',raw));const path=el('input');path.placeholder='Путь файла из списка…';path.setAttribute('aria-label','Путь файла для операции Git');body.append(path);for(const [label,op] of [['Diff','diff'],['В индексе','cached'],['Stage','stage'],['Unstage','unstage']])body.append(btn(label,async()=>{let r=await rpc('git',{op,path:path.value});if(op==='diff'||op==='cached')body.append(el('pre',r||'Изменений нет'));else await gitView()}));body.append(msg,btn('Commit',async()=>{await rpc('git',{op:'commit',message:msg.value});await gitView()}));modal('Изменения Git',body)}
Object.assign(actions,{ide:()=>S.project?showIde(!ideVisible):actions.project(),files:()=>$('#explorer').hidden=!$('#explorer').hidden,create:()=>createFile(),search:()=>searchDialog(false),attach:()=>menu($('[data-do=attach]'),[
choice('Файл с компьютера…',async()=>{const files=await rpc('importContext');for(const file of files)attach(file.path,file.text,file.range)}),
...(S.experience==='chat'?[]:[choice('Файл из проекта…',()=>searchDialog(true)),
choice('Выделение из редактора',()=>{if(!docs.get(activePath)||editor.getSelection().isEmpty()){notice('Выдели текст в редакторе, затем прикрепи его.');return}actions.selection()})])
]),selection:()=>{const d=docs.get(activePath);if(!d)return;const s=editor.getSelection();if(s.isEmpty()){notice('Сначала выдели текст в редакторе.');return}attach(activePath,d.m.getValueInRange(s),'строки '+s.startLineNumber+'–'+s.endLineNumber)},save:async()=>{const doc=docs.get(activePath);if(!doc){notice('Открой файл в редакторе.');return}if(!doc.dirty){notice('Файл уже сохранён.');return}await saveDoc(doc);notice('Файл сохранён.')},auto:()=>{auto=!auto;$('#autosave').setAttribute('aria-pressed',String(auto));queueState()},terminal:async()=>{if(!S.project)return actions.project();showIde(true);$('#lower').hidden=!$('#lower').hidden;if(!$('#lower').hidden&&!terminals.size)await newTerminal()},git:gitView});
$('#filefilter').oninput=()=>run(refreshTree);
function splitter(id,resize){const node=$(id);node.onpointerdown=e=>{node.setPointerCapture(e.pointerId);node.onpointermove=resize;node.onpointerup=()=>{node.onpointermove=null;queueState()}}}
$('#splitter').onkeydown=event=>{if(event.key==='ArrowLeft'||event.key==='ArrowRight'){event.preventDefault();const current=$('#ide').getBoundingClientRect().width;document.documentElement.style.setProperty('--editor',Math.max(280,Math.min(innerWidth*.65,current+(event.key==='ArrowLeft'?30:-30)))+'px');queueState()}};
$('#ysplit').onkeydown=event=>{if(event.key==='ArrowUp'||event.key==='ArrowDown'){event.preventDefault();const current=$('#lower').getBoundingClientRect().height;document.documentElement.style.setProperty('--low',Math.max(100,current+(event.key==='ArrowUp'?20:-20))+'px');queueState()}};
splitter('#splitter',e=>document.documentElement.style.setProperty('--editor',Math.max(260,Math.min(innerWidth*.67,innerWidth-e.clientX))+'px'));splitter('#ysplit',e=>document.documentElement.style.setProperty('--low',Math.max(100,innerHeight-e.clientY-22)+'px'));


function editorColors() {
  const style = getComputedStyle(document.documentElement);
  const color = key => style.getPropertyValue('--' + key).trim();
  return { background: color('bg'), foreground: color('text'), surface: color('surface'), accent: color('accent'), muted: color('muted') };
}
function terminalTheme() {
  const c = editorColors();
  return { background: c.background, foreground: c.foreground, cursor: c.accent, selectionBackground: c.surface };
}
function syncEditorTheme() {
  const c = editorColors();
  if (typeof monaco !== 'undefined' && monaco.editor) {
    monaco.editor.defineTheme('dikri', { base: document.documentElement.dataset.theme === 'light' ? 'vs' : 'vs-dark', inherit: true, rules: [],
      colors: { 'editor.background': c.background, 'editor.foreground': c.foreground, 'editor.selectionBackground': c.surface,
        'editorLineNumber.foreground': c.muted, 'editor.lineHighlightBackground': c.surface, 'editorCursor.foreground': c.accent } });
    monaco.editor.setTheme('dikri');
  }
  for (const {term} of terminals.values()) term.options.theme = terminalTheme();
}
