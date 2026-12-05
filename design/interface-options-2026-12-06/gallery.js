'use strict';

const designs = [
  {id:1,name:'Тихий графит',tag:'dark',layout:'classic',description:'Спокойный чат, мягкие поверхности и компактная история. Всё внимание — разговору.',colors:['#15191f','#1b2028','#222a34','#eff3f7','#a0acba','#b9a2ff'],radius:20,side:224},
  {id:2,name:'Светлый графит',tag:'light',layout:'light',description:'Светлая рабочая среда с широким полем и холодным зелёным акцентом.',colors:['#f3f6f7','#ffffff','#e9eff1','#1c2930','#65767e','#176d63'],radius:17,side:246},
  {id:3,name:'Хвоя',tag:'dark',layout:'forest',description:'Развитие нынешнего Dikri: глубокий зелёный, мятный акцент и мягкая рамка чата.',colors:['#031b13','#0c261d','#18392d','#e2f1e8','#93b3a2','#badfc5'],radius:26,side:232},
  {id:4,name:'Север',tag:'dark',layout:'rail',description:'Синий вечерний интерфейс с узкой навигацией и открытым пространством диалога.',colors:['#0d1828','#15243a','#20334c','#e7effa','#9aafca','#a8ccf5'],radius:22,side:74},
  {id:5,name:'Дымчатая лаванда',tag:'dark',layout:'lavender',description:'Мягкий фиолетовый без ярких заливок. История как отдельная аккуратная лента.',colors:['#1b1924','#25212f','#322c3e','#f0eaf8','#b2a5c2','#c6afe8'],radius:28,side:246},
  {id:6,name:'Открытый стол',tag:'light',layout:'desk',workspace:true,description:'Чат слева, готовый результат справа. Файл виден сразу, без лишних окон.',colors:['#edf1ee','#f9fbf9','#e4ece7','#1b3429','#708578','#2a7556'],radius:22,side:190},
  {id:7,name:'Мастерская',tag:'dark',layout:'workshop',workspace:true,description:'История, диалог и результаты в трёх рабочих зонах. Для длинных задач и нескольких файлов.',colors:['#161b20','#1e252c','#2b353d','#e9eff0','#9eafb5','#9fd2ce'],radius:16,side:188},
  {id:8,name:'Фокус',tag:'dark',layout:'focus',description:'Одна просторная колонка разговора и небольшая плавающая панель. Минимум визуального шума.',colors:['#191c1e','#222729','#2e3537','#eff2ed','#a3afaa','#d1e4b7'],radius:30,side:0},
  {id:9,name:'Журнал',tag:'light',layout:'journal',description:'Разговор как рабочая запись. История справа, большие отступы и ясная типографика.',colors:['#f0f2f0','#fafbf9','#e7ece7','#20302a','#718078','#597568'],radius:18,side:224},
  {id:10,name:'Вкладки',tag:'dark',layout:'tabs',description:'Задачи живут во вкладках наверху, а не занимают всю боковую колонку.',colors:['#172029','#202d38','#2b3c49','#e8f2f7','#9cb0be','#9cc9df'],radius:20,side:64},
  {id:11,name:'Сплит',tag:'dark',layout:'split',workspace:true,description:'Равноправные чат и предпросмотр. Хорошо подходит для документов, сайтов и правок.',colors:['#15191e','#1c232b','#28323e','#e7edf5','#a0afc1','#b6c4ee'],radius:18,side:176},
  {id:12,name:'Острова',tag:'light',layout:'islands',description:'История и диалог как две самостоятельные поверхности на спокойном сером фоне.',colors:['#dfe5e7','#f7f9fa','#e8eef1','#213039','#6c808b','#547e91'],radius:28,side:236},
  {id:13,name:'Контур',tag:'light',layout:'outline',description:'Много воздуха, тонкие границы и лёгкое поле ввода. Чёткий интерфейс без тяжёлых панелей.',colors:['#fafcfb','#f2f6f3','#e9efeb','#193029','#74877b','#337d61'],radius:22,side:230},
  {id:14,name:'Точный инструмент',tag:'dark',layout:'technical',workspace:true,description:'Сдержанная среда для работы: виден ход выполнения, а результат не теряется в тексте.',colors:['#191d22','#222830','#303945','#ecf0f5','#9eacbd','#8bb7e3'],radius:14,side:196},
  {id:15,name:'Галерея результатов',tag:'light',layout:'gallery',workspace:true,description:'Созданные файлы вынесены наверх. Ниже — короткий диалог и следующая задача.',colors:['#f1f0f5','#faf9fc','#e8e5f0','#292637','#867c99','#76638e'],radius:24,side:206},
  {id:16,name:'Моно',tag:'dark',layout:'mono',description:'Почти монохромный интерфейс с горизонтальной навигацией. Контраст задаёт иерархию.',colors:['#181818','#242424','#333333','#f0f0ec','#aaa9a4','#deded3'],radius:18,side:0},
  {id:17,name:'Тёплый металл',tag:'dark',layout:'warm',description:'Тёмный тёплый фон, бронзовый акцент и собранная рабочая поверхность.',colors:['#211c19','#2b2521','#3a302a','#f0e6db','#baa896','#d3b18a'],radius:24,side:76},
  {id:18,name:'Воздух',tag:'light',layout:'airy',description:'Белый фон, свободная типографика и почти незаметные разделители. Лёгкий ежедневный помощник.',colors:['#ffffff','#f5f8fa','#eaf1f5','#203440','#7c929e','#397895'],radius:24,side:240},
  {id:19,name:'Ателье',tag:'light',layout:'atelier',workspace:true,description:'Большой холст результата слева и разговор справа. Визуальный рабочий стол для создания.',colors:['#e9e9e5','#f8f8f4','#dedfd7','#30352a','#848a77','#6b7b52'],radius:26,side:0},
  {id:20,name:'Dikri Studio',tag:'dark',layout:'studio',workspace:true,description:'Фирменная студия: маленькая навигация, большой результат и отдельная колонка агента.',colors:['#051e18','#102e25','#1c4435','#e7f2e9','#98b6a4','#c5dfb6'],radius:24,side:72}
];

const paths = {
 plus:'M12 4v16M4 12h16',search:'m16 16 5 5M18 10a8 8 0 1 1-16 0 8 8 0 0 1 16 0',
 folder:'M3 6h7l2 3h9v11H3z',file:'M5 3h10l4 5v13H5zm9 1v5h5',
 settings:'M3 7h18M3 17h18M8 4v6m8 4v6',more:'M4 12h1m6 0h1m6 0h1',
 panel:'M3 4h18v16H3zM9 4v16',check:'m5 12 4 4L19 6',send:'M12 20V4m-6 6 6-6 6 6',
 copy:'M8 8h13v13H8zM3 16V3h13',archive:'M4 8h16v13H4zM3 3h18v5H3zm6 9h6',
 mic:'M9 4a3 3 0 0 1 6 0v8a3 3 0 0 1-6 0zm-3 7v1a6 6 0 0 0 12 0v-1m-6 7v4m-3 0h6',
 terminal:'M3 4h18v16H3zM6 9l3 3-3 3m6 1h5',grid:'M4 4h6v6H4zm10 0h6v6h-6zM4 14h6v6H4zm10 0h6v6h-6z',
 shield:'m12 3 8 3v6c0 5-8 9-8 9s-8-4-8-9V6zm-4 9 3 3 5-5',
 chevron:'m7 10 5 5 5-5',close:'m6 6 12 12M6 18 18 6',download:'M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5'
};
const svg = key => `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${paths[key] || paths.file}"/></svg>`;
const logo = '<svg class="d-logo" viewBox="224 226 800 800" fill="none" aria-hidden="true"><g stroke="currentColor" stroke-linecap="round" stroke-linejoin="round"><path d="M425 420H671A203 206 0 0 1 671 832H425Z" stroke-width="92"/><path d="M370 618H641M553 542V694" stroke-width="84"/></g></svg>';
const action = (key,label,extra='') => `<button type="button" class="icon-action ${extra}" data-demo="${key}" aria-label="${label}" title="${label}">${svg(key)}</button>`;
const e = text => String(text).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));

function drone() {return '<svg class="drone" viewBox="0 0 320 210" fill="none" aria-hidden="true"><g stroke="currentColor" stroke-width="2"><path d="m94 59 132 92M226 59 94 151M131 87h58l12 29-20 22h-42l-20-22z"/><ellipse cx="89" cy="55" rx="54" ry="17"/><ellipse cx="231" cy="55" rx="54" ry="17"/><ellipse cx="89" cy="155" rx="54" ry="17"/><ellipse cx="231" cy="155" rx="54" ry="17"/><path d="M89 38v35m142-35v35M89 138v35m142-35v35M153 138v19h20v-19"/><circle cx="163" cy="103" r="9"/><path d="m130 77-11-8m81 8 11-8"/></g></svg>';}

function prototype(d) {
 const root=document.createElement('section');root.className=`proto layout-${d.layout} ${d.tag}`;root.dataset.design=d.id;
 ['bg','panel','surface','text','muted','accent'].forEach((name,i)=>root.style.setProperty('--'+name,d.colors[i]));
 root.style.setProperty('--radius',d.radius+'px');root.style.setProperty('--side',d.side+'px');
 root.innerHTML=`
 <header class="chrome"><span class="chrome-mark">${logo}<b>Dikri</b></span><span class="chrome-menu">Файл <span>Правка</span><span>Вид</span></span><span class="chrome-title">Презентация о БПЛА</span><span class="window-actions"><i>−</i><i>▢</i><i>×</i></span></header>
 <nav class="quick-rail">${logo}${action('plus','Новая задача')}${action('search','Найти чат')}${action('grid','Результаты')}${action('folder','Проекты')}<span></span>${action('settings','Настройки')}<b class="avatar">Д</b></nav>
 <aside class="side">
  <div class="side-brand">${logo}<strong>Dikri</strong>${action('panel','Свернуть историю')}</div>
  <button class="new-task" data-demo="new">${svg('plus')}<span>Новая задача</span></button>
  <button class="side-search" data-demo="search">${svg('search')}<span>Поиск</span><small>Ctrl K</small></button>
  <div class="side-links"><button data-demo="folder">${svg('folder')}<span>Мои проекты</span></button><button data-demo="grid">${svg('grid')}<span>Результаты</span></button></div>
  <div class="history-title">Недавние${svg('more')}</div>
  <div class="chat-list"><button class="chat active" data-demo="chat">${svg('file')}<span>Презентация о БПЛА</span></button><button class="chat" data-demo="chat">${svg('file')}<span>Лендинг для студии</span></button><button class="chat" data-demo="chat">${svg('file')}<span>План на неделю</span></button><button class="chat" data-demo="chat">${svg('file')}<span>Идеи для проекта</span></button></div>
  <div class="side-bottom"><button class="profile" data-demo="profile"><b class="avatar">Д</b><span>Мой профиль<small>Настройки и использование</small></span>${svg('more')}</button></div>
 </aside>
 <section class="work">
  <header class="work-head"><div class="task-title">${svg('file')}<strong>Презентация о БПЛА</strong></div><nav class="task-tabs"><button class="selected">БПЛА</button><button>Лендинг</button>${action('plus','Новая задача')}</nav><div class="work-actions"><span class="ready-dot"></span><span class="ready-label">Готово</span>${action('folder','Папка задачи')}${action('panel','Рабочая область')}${action('more','Действия чата')}</div></header>
  <div class="project-strip">${svg('folder')}<b>Личное пространство</b><span>/</span><span>Презентация о БПЛА</span><button>Чат</button><button class="selected">Результат</button></div>
  <section class="stage">
   <div class="conversation">
    <div class="conversation-label">Диалог с Dikri${svg('more')}</div>
    <div class="messages">
     <div class="user-message">Сделай презентацию про гражданские БПЛА</div>
     <div class="assistant-message"><div class="assistant-name">${logo}<strong>Dikri</strong><small>Qwen 1.7B</small></div>
      <button class="activity" data-demo="activity">${svg('check')}<span>3 действия</span><span class="activity-time">12 с</span></button>
      <div class="activity-details" hidden><span>${svg('check')}Подготовлены 6 слайдов</span><span>${svg('check')}Собран файл презентации</span><span>${svg('check')}Результат прикреплён</span></div>
      <h2 class="reply-title">Презентация готова</h2><p>Собрал 6 слайдов: типы беспилотников, применение, преимущества и ограничения.</p><p class="secondary-copy">Файл можно открыть, сохранить или доработать вместе.</p>
      <article class="file-card"><span class="file-symbol">${svg('file')}<i>P</i></span><div><strong>Гражданские БПЛА.pptx</strong><small>6 слайдов · PowerPoint</small></div><button data-demo="open">Открыть</button><button class="save-file" data-demo="download">${svg('download')}</button></article>
      <div class="message-actions">${action('copy','Копировать ответ')}${action('more','Другие действия')}</div>
     </div>
     <div class="suggestions"><button data-demo="suggest">Добавить иллюстрации</button><button data-demo="suggest">Изменить оформление</button></div>
    </div>
    <div class="composer-area"><div class="composer"><textarea aria-label="Задача для Dikri" placeholder="Что сделаем дальше?" rows="2"></textarea><div class="composer-bottom">${action('plus','Прикрепить файл')}<button class="permission" data-demo="shield">${svg('shield')}<span>С подтверждением</span></button><span class="grow"></span><button class="model-picker" data-demo="model">Qwen 1.7B${svg('chevron')}</button>${action('mic','Голосовой ввод')}<button class="send" data-demo="send" aria-label="Отправить">${svg('send')}</button></div></div><div class="composer-hint">Enter — отправить<span>Shift Enter — новая строка</span></div></div>
   </div>
   <aside class="output"><div class="output-head"><strong>Результат</strong><span>1 файл</span>${action('more','Действия с файлом')}</div><div class="preview-wrap"><div class="deck"><span class="deck-top">Гражданские технологии</span><h2>Беспилотные<br>летательные<br>аппараты</h2><p>Возможности. Применение. Будущее.</p>${drone()}<footer><span>Dikri</span><span>01 / 06</span></footer></div><div class="page-switch"><button data-demo="slide-prev">←</button><span>Слайд <b class="slide-index">1</b> из 6</span><button data-demo="slide-next">→</button></div></div>
    <div class="output-tools"><button data-demo="open">${svg('file')}Открыть презентацию</button><button data-demo="download">${svg('download')}Сохранить</button></div>
    <div class="result-gallery"><div><span class="doc-thumb">${svg('file')}<b>Презентация</b><small>6 слайдов</small></span><strong>Гражданские БПЛА</strong><small>PPTX</small></div><div><span class="doc-thumb document">${svg('file')}<b>Краткий обзор</b><small>Основные тезисы</small></span><strong>Материал для выступления</strong><small>DOCX</small></div><div><span class="doc-thumb notes">${svg('file')}<b>Источники</b><small>Ссылки и заметки</small></span><strong>Полезные материалы</strong><small>Заметка</small></div></div>
    <div class="task-timeline"><strong>Ход работы</strong><div>${svg('check')}Подготовлен материал</div><div>${svg('check')}Собраны слайды</div><div>${svg('check')}Файл готов к сохранению</div><div class="terminal-note">${svg('terminal')}Задача завершена</div></div>
   </aside>
  </section>
 </section>
 <nav class="bottom-dock">${logo}${action('plus','Новая задача')}${action('search','Найти чат')}${action('folder','Проекты')}${action('grid','Результаты')}${action('settings','Настройки')}</nav><div class="demo-popover" hidden></div><div class="demo-toast" hidden></div>`;
 if(d.layout==='gallery'){root.querySelector('.output-head strong').textContent='Последние результаты';root.querySelector('.output-head>span').textContent='3 файла';root.querySelector('.doc-thumb.notes+strong').textContent='Полезные источники';root.querySelector('.result-gallery>div:last-child>small').textContent='PDF';}
 root.addEventListener('click',event=>demoClick(root,event));return root;
}

function demoClick(root,event) {
 const button=event.target.closest('button');if(!button)return;
 const type=button.dataset.demo;
 const popup=root.querySelector('.demo-popover');
 if(type==='model') {
  popup.innerHTML='<strong>Выбрать модель</strong><small>На ноутбуке</small><button>Qwen 1.7B</button><button>Parable 4B</button><button>Qwen3.5 4B</button><small>Облачные модели</small><button>GigaChat 3 Ultra</button>';popup.hidden=!popup.hidden;
  popup.querySelectorAll('button').forEach(item=>item.onclick=()=>{root.querySelector('.model-picker').innerHTML=e(item.textContent)+svg('chevron');popup.hidden=true;});return;
 }
 popup.hidden=true;
 if(type==='panel'){
  if(button.closest('.side-brand'))root.classList.toggle('collapsed');
  else if(root.classList.contains('hide-output')||getComputedStyle(root.querySelector('.output')).display!=='none')root.classList.toggle('hide-output');
  else toast(root,'В этом варианте основной экран отведён разговору.');
  return;
 }
 if(type==='activity'){const detail=root.querySelector('.activity-details');detail.hidden=!detail.hidden;return;}
 if(type==='slide-prev'||type==='slide-next'){
  const index=root.querySelector('.slide-index');let page=Number(index.textContent);page=Math.max(1,Math.min(6,page+(type==='slide-next'?1:-1)));index.textContent=page;
  root.querySelector('.deck h2').innerHTML=page===1?'Беспилотные<br>летательные<br>аппараты':['','', 'Где работают<br>беспилотники','Новые задачи<br>и технологии','Преимущества<br>и ограничения','Безопасность<br>и ответственность','Что дальше?'][page];return;
 }
 if(type==='suggest'){root.querySelector('textarea').value=button.textContent;return;}
 if(type==='send') {
  const input=root.querySelector('textarea');if(!input.value.trim())return;
  const message=document.createElement('div');message.className='user-message';message.textContent=input.value.trim();root.querySelector('.messages').append(message);input.value='';message.scrollIntoView({block:'nearest'});
  toast(root,'В рабочем приложении задача отправится выбранной модели.');return;
 }
 if(type==='chat'){root.querySelectorAll('.chat').forEach(item=>item.classList.remove('active'));button.classList.add('active');return;}
 if(type==='profile'||type==='settings'){popup.innerHTML='<strong>Мой профиль</strong><label>Имя<input value="Пользователь"></label><small>Использование и подключение находятся в настройках.</small><button>Готово</button>';popup.hidden=false;popup.querySelector('button').onclick=()=>popup.hidden=true;return;}
 if(type==='new'){root.querySelector('textarea').focus();toast(root,'Новая задача начинается с поля ввода.');return;}
 toast(root,({download:'В рабочем Dikri здесь сохраняется настоящий файл.',open:'Предпросмотр результата расположен в рабочей области.',copy:'Кнопка копирования ответа.',shield:'В этом режиме изменения файлов требуют подтверждения.',folder:'Папка и файлы текущей задачи.',grid:'Здесь собраны результаты работы агента.',search:'Поиск по истории задач.',mic:'Голосовой ввод.',more:'Меню текущей задачи.'})[type]||'Демонстрационный элемент интерфейса.');
}
function toast(root,text){const node=root.querySelector('.demo-toast');node.textContent=text;node.hidden=false;clearTimeout(node.timer);node.timer=setTimeout(()=>node.hidden=true,2400);}

let favorites=new Set();try{favorites=new Set(JSON.parse(localStorage.getItem('dikri.design.favorites')||'[]'));}catch{}
let filter='all',current=1;
function selected(id){return favorites.has(id);}
function saveFavorites(){try{localStorage.setItem('dikri.design.favorites',JSON.stringify([...favorites]));}catch{}document.querySelector('#favorite-count').textContent=favorites.size;}
function toggleFavorite(id){
 favorites.has(id)?favorites.delete(id):favorites.add(id);saveFavorites();renderGallery();
 document.querySelectorAll(`.option[data-design="${id}"] .favorite-toggle`).forEach(button=>{button.classList.toggle('is-selected',selected(id));button.setAttribute('aria-pressed',String(selected(id)));button.textContent=selected(id)?'✓':'+';});
 document.querySelector('#favorite').textContent=selected(current)?'Отмечен':'Отметить';
}
function card(d,thumbnailWidth=400){
 const node=document.createElement('article');node.className='option';node.dataset.design=d.id;
 const thumbnail=document.createElement('div');thumbnail.className='thumbnail';thumbnail.style.setProperty('--preview-width',thumbnailWidth+'px');
 const app=prototype(d);app.inert=true;thumbnail.append(app);
 const open=document.createElement('button');open.className='open-variant';open.setAttribute('aria-label','Открыть '+String(d.id).padStart(2,'0')+' '+d.name);open.onclick=()=>openViewer(d.id);thumbnail.append(open);
 const meta=document.createElement('div');meta.className='option-meta';meta.innerHTML=`<span class="option-number">${String(d.id).padStart(2,'0')}</span><div><h2>${d.name}</h2><p>${d.description}</p></div><button class="favorite-toggle ${selected(d.id)?'is-selected':''}" aria-label="Отметить вариант ${d.id}" aria-pressed="${selected(d.id)}">${selected(d.id)?'✓':'+'}</button>`;
 meta.querySelector('button').onclick=()=>toggleFavorite(d.id);node.append(thumbnail,meta);return node;
}
function renderGallery(){
 const items=designs.filter(d=>filter==='all'||filter===d.tag||filter==='workspace'&&d.workspace||filter==='favorite'&&selected(d.id));
 const node=document.querySelector('#gallery');node.replaceChildren(...items.map(d=>card(d)));
 if(!items.length){const empty=document.createElement('p');empty.className='empty-selection';empty.textContent='Отметь понравившиеся варианты кнопкой «+».';node.append(empty);}
 fitThumbnails();
}
function fitThumbnails(){document.querySelectorAll('.thumbnail').forEach(node=>{const width=node.clientWidth;node.style.height=width*800/1280+'px';node.querySelector('.proto').style.transform=`scale(${width/1280})`;});}
function openViewer(id){
 current=id;const d=designs.find(d=>d.id===id);document.querySelector('#viewer-title').textContent=String(id).padStart(2,'0')+' / '+d.name;document.querySelector('#viewer-description').textContent=d.description;
 document.querySelector('#viewer-content').replaceChildren(prototype(d));document.querySelector('#favorite').textContent=selected(id)?'Отмечен':'Отметить';
 const viewer=document.querySelector('#viewer');viewer.classList.remove('comparison');if(!viewer.open)viewer.showModal();fitViewer();
}
function fitViewer(){const frame=document.querySelector('#viewer-content');if(!frame||document.querySelector('#viewer').classList.contains('comparison'))return;const app=frame.querySelector('.proto');if(!app)return;const width=Math.min(1280,frame.clientWidth);frame.style.height=width*800/1280+'px';app.style.transform=`scale(${width/1280})`;}
function compare(){
 if(favorites.size<2){showToast('Отметь хотя бы два варианта для сравнения.');return;}
 const viewer=document.querySelector('#viewer');viewer.classList.add('comparison');document.querySelector('#viewer-title').textContent='Выбранные варианты';document.querySelector('#viewer-description').textContent=[...favorites].sort((a,b)=>a-b).map(id=>String(id).padStart(2,'0')).join(', ');
 const target=document.querySelector('#viewer-content');target.style.height='auto';target.replaceChildren(...designs.filter(d=>selected(d.id)).map(d=>card(d,580)));if(!viewer.open)viewer.showModal();fitThumbnails();
}
function showToast(text){const node=document.querySelector('#toast');node.textContent=text;node.hidden=false;clearTimeout(node.timer);node.timer=setTimeout(()=>node.hidden=true,2800);}
function capture(params){
 document.body.className='capture-mode';
 const mode=params.get('sheet');const ids=mode==='overview'?designs:mode==='group'?designs.slice(Number(params.get('group'))*5,Number(params.get('group'))*5+5):designs.filter(d=>d.id===Number(params.get('variant')));
 document.body.replaceChildren();
 if(mode){
  document.body.classList.add('sheet-mode',mode==='overview'?'overview':'group-sheet');
  const heading=document.createElement('header');heading.className='sheet-header';heading.innerHTML=`${logo}<strong>Dikri</strong><span>${mode==='overview'?'20 вариантов интерфейса':String(ids[0].id).padStart(2,'0')+'–'+String(ids.at(-1).id).padStart(2,'0')}</span><small>Выбери компоновку и настроение</small>`;document.body.append(heading);
  const grid=document.createElement('div');grid.className='sheet-grid';grid.append(...ids.map(d=>card(d,mode==='overview'?400:640)));document.body.append(grid);fitThumbnails();
 }else{
  const d=ids[0];const heading=document.createElement('header');heading.className='capture-label';heading.innerHTML=`<b>${String(d.id).padStart(2,'0')}</b><strong>${d.name}</strong><span>${d.description}</span>`;document.body.append(heading,prototype(d));
 }
 window.galleryReady=document.fonts.ready.then(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
}

const params=new URLSearchParams(location.search);
if(params.has('capture')||params.has('sheet'))capture(params);
else{
 document.querySelectorAll('[data-filter]').forEach(button=>button.onclick=()=>{filter=button.dataset.filter;document.querySelectorAll('[data-filter]').forEach(item=>item.classList.toggle('active',item===button));renderGallery();});
 document.querySelector('#close-viewer').onclick=()=>document.querySelector('#viewer').close();
 document.querySelector('#previous').onclick=()=>openViewer(current===1?20:current-1);document.querySelector('#next').onclick=()=>openViewer(current===20?1:current+1);document.querySelector('#favorite').onclick=()=>toggleFavorite(current);document.querySelector('#compare').onclick=compare;
 document.addEventListener('keydown',event=>{if(!document.querySelector('#viewer').open||event.target.matches('input,textarea'))return;if(event.key==='ArrowRight')openViewer(current===20?1:current+1);if(event.key==='ArrowLeft')openViewer(current===1?20:current-1);});
 window.addEventListener('resize',()=>{fitThumbnails();fitViewer();});renderGallery();saveFavorites();
 window.galleryReady=document.fonts.ready;
}
