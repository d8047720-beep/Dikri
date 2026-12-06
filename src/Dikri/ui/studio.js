'use strict';

const $ = selector => document.querySelector(selector);
const el = (tag, text = '', className = '') =>
  Object.assign(document.createElement(tag), { textContent: text, className });
const pathways = {
  dikri: 'M5 4h7c6 0 9 3 9 8s-3 8-9 8H5V4m5 5v6m-7-3h10',
  panel: 'M3 4h18v16H3zM9 4v16', split: 'M3 4h18v16H3zM15 4v16',
  folder: 'M3 6h7l2 3h9v11H3z', search: 'm16 16 5 5M18 10a8 8 0 1 1-16 0 8 8 0 0 1 16 0',
  plus: 'M12 4v16M4 12h16', terminal: 'M3 4h18v16H3zM6 9l3 3-3 3m6 1h5',
  branch: 'M6 5v14m0-6c9 0 12-3 12-8M4 3h4v3H4zm12 0h4v3h-4z',
  settings: 'M3 7h18M3 17h18M8 4v6m8 4v6',
  file: 'M5 3h10l4 5v13H5zm9 1v5h5',
  close: 'm6 6 12 12M6 18 18 6', up: 'M12 20V4m-6 6 6-6 6 6',
  down: 'M12 4v16m-6-6 6 6 6-6', stop: 'M7 7h10v10H7z',
  more: 'M4 12h1m6 0h1m6 0h1', shield: 'm12 3 8 3v6c0 5-8 9-8 9s-8-4-8-9V6zm-4 9 3 3 5-5',
  save: 'M4 3h13l3 3v15H4zm4 0v6h8V3m-8 18v-8h8v8',
  check: 'm5 12 4 4L19 6', copy: 'M8 8h13v13H8zM3 16V3h13',
  back: 'm14 6-6 6 6 6', forward: 'm10 6 6 6-6 6', minus: 'M5 12h14',
  square: 'M5 5h14v14H5z', restore: 'M4 8h12v12H4zM8 8V4h12v12h-4', archive: 'M4 8h16v13H4zM3 3h18v5H3zm6 9h6',
  filter: 'M4 6h16M7 12h10M10 18h4', pin: 'm9 3 6 0-1 6 4 4H6l4-4zm3 10v8',
  review: 'M5 3h14v18H5zm3 5h8m-8 4h3m-3 4h8m-1-6v4m-2-2h4',
  plugin: 'M8 3v5m8-5v5M5 8h14v4a7 7 0 0 1-14 0zm7 11v3',
  refresh: 'M20 7v5h-5M4 17v-5h5m-4-3a7 7 0 0 1 12-4l3 3M4 16l3 3a7 7 0 0 0 12-4'
  ,person: 'M16 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0M4 21v-2a8 8 0 0 1 16 0v2',
  chart: 'M4 3v18h17M8 16v-5m5 5V6m5 10v-8', type: 'M4 5h16M12 5v15M8 20h8'
};
function icon(name) {
  if (name === 'dikri') {
    const mark = el('span', '', 'brand-symbol');
    mark.setAttribute('aria-hidden', 'true');
    return mark;
  }
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  svg.setAttribute('viewBox', '0 0 24 24');
  svg.setAttribute('aria-hidden', 'true');
  svg.innerHTML = '<path fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" d="' +
    (pathways[name] || pathways.file) + '"/>';
  return svg;
}
document.querySelectorAll('[data-icon]').forEach(node => node.prepend(icon(node.dataset.icon)));
document.querySelectorAll('button[title]').forEach(node => {
  if (!node.hasAttribute('aria-label')) node.setAttribute('aria-label', node.title);
});

let seq = 0, S = {}, busy = false, live = null, mode = false;
let attached = [], drafts = new Map(), catalog = [], sticky = true;
let streamText = '', streamFrame = 0;
let historyView = 'recent', navigation = [], navigationAt = -1;
let modalVersion = 0, sidebarVersion = 0, sidebarTarget = null;
let queueItems = [], queuePaused = false, liveSteps = [];
let optionsTask = Promise.resolve();
function updateAgentOptions(patch) {
  const task = optionsTask.catch(() => {}).then(async () => {
    S.options = await rpc('options', { ...(S.options || { mode: 'approval' }), ...patch });
    updateControls(); return S.options;
  });
  optionsTask = task; return task;
}
const waiting = new Map(), actions = {}, stream = window.chrome.webview;

function rpc(method, args = {}) {
  return new Promise((resolve, reject) => {
    const id = ++seq;
    waiting.set(id, { resolve, reject });
    stream.postMessage({ id, method, args });
  });
}
function report(error) {
  const message = error.message || String(error);
  errors = (errors + message + '\n').slice(-40000);
  if ($('#modal').open) {
    $('#dialogError').textContent = message;
    $('#dialogError').hidden = false;
  } else notice(message);
}
function run(fn) { return Promise.resolve().then(fn).catch(report); }
function btn(label, action, className = '') {
  const button = el('button', label, className);
  button.type = 'button';
  button.onclick = async () => {
    if (button.disabled) return;
    button.disabled = true;
    button.setAttribute('aria-busy', 'true');
    try { await action(); } catch (error) { report(error); }
    finally { button.disabled = false; button.removeAttribute('aria-busy'); }
  };
  return button;
}
function notice(text) {
  $('#toast').textContent = text;
  showAnimated($('#toast'), true, { y: 8 });
  clearTimeout(notice.timer);
  notice.timer = setTimeout(() => showAnimated($('#toast'), false, { y: 5 }), 5500);
}
function modal(title, ...nodes) {
  const dialog = $('#modal');
  modalVersion++;
  const entering = !dialog.open || dialog.inert;
  dialog.dispatchEvent(new Event('replacecontent'));
  dialog.classList.remove('wide');
  closePopup();
  $('#dialogError').hidden = true;
  $('#dialogTitle').textContent = title;
  $('#dialogBody').replaceChildren(...nodes);
  dialog.hidden = false; dialog.inert = false; dialog.classList.remove('closing');
  if (!dialog.open) dialog.showModal();
  if (entering) showAnimated(dialog, true, { y: 10 });
  else softMotion($('#dialogBody'), [{ opacity: .35 }, { opacity: 1 }], { duration: 170 });
}
async function closeModal() {
  const version = ++modalVersion;
  const dialog = $('#modal');
  if (!dialog.open) return;
  document.activeElement?.blur();
  dialog.classList.add('closing');
  await showAnimated(dialog, false, { y: 6 });
  if (version !== modalVersion) return;
  dialog.close(); dialog.hidden = false; dialog.classList.remove('closing');
  $('#prompt').focus();
}
$('#dismiss').onclick = closeModal;
$('#modal').addEventListener('cancel', event => { event.preventDefault(); closeModal(); });
$('#modal').addEventListener('click', event => {
  if (event.target !== $('#modal')) return;
  const box = $('#modal').getBoundingClientRect();
  if (event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom) closeModal();
});
function ask(title, value = '') {
  return new Promise(resolve => {
    let settled = false;
    const input = el('input');
    input.value = value;
    input.setAttribute('aria-label', title);
    input.autocomplete = 'off';
    input.spellcheck = false;
    modal(title, input, el('div', '', 'dialog-actions'));
    const finish = result => {
      if (settled) return;
      settled = true;
      $('#modal').removeEventListener('close', cancel);
      $('#modal').removeEventListener('replacecontent', cancel);
      resolve(result);
    };
    const cancel = () => finish(null);
    $('#modal').addEventListener('close', cancel, { once: true });
    $('#modal').addEventListener('replacecontent', cancel, { once: true });
    const accept = () => { finish(input.value.trim()); closeModal(); };
    $('#dialogBody .dialog-actions').append(btn('Сохранить', accept, 'primary'), btn('Отмена', closeModal, 'secondary'));
    input.onkeydown = event => {
      if (event.key === 'Enter' && !event.isComposing) { event.preventDefault(); accept(); }
    };
    input.focus(); input.select();
  });
}
function closePopup(restoreFocus = false) {
  const popup = $('#popup'); showAnimated(popup, false, { y: 4 });
  popup.anchor?.setAttribute('aria-expanded', 'false');
  if (restoreFocus) popup.anchor?.focus();
}
function menu(anchor, items, options = {}) {
  const popup = $('#popup');
  if (!popup.hidden && !popup.inert && popup.anchor === anchor) { closePopup(true); return; }
  popup.anchor?.setAttribute('aria-expanded', 'false');
  popup.replaceChildren(...items);
  popup.className = options.className || '';
  popup.setAttribute('role', 'menu');
  popup.setAttribute('aria-label', options.label || 'Действия');
  popup.anchor = anchor;
  anchor.setAttribute('aria-expanded', 'true');
  popup.hidden = false;
  popup.inert = false;
  popup.scrollTop = 0;
  const box = anchor.getBoundingClientRect();
  const left = options.alignEnd ? box.right - popup.offsetWidth : box.left;
  popup.style.left = Math.max(8, Math.min(left, innerWidth - popup.offsetWidth - 8)) + 'px';
  popup.style.top = (box.bottom + popup.offsetHeight + 8 < innerHeight ?
    box.bottom + 5 : Math.max(8, box.top - popup.offsetHeight - 5)) + 'px';
  showAnimated(popup, true, { y: box.bottom + popup.offsetHeight + 8 < innerHeight ? -6 : 6 });
  (popup.querySelector('[aria-checked=true]') || popup.querySelector('button:not(:disabled),input'))?.focus();
}
document.addEventListener('pointerdown', event => {
  if (!event.target.closest('#popup') && event.target.closest('button') !== $('#popup').anchor) closePopup();
});
$('#popup').onkeydown = event => {
  const nodes = [...$('#popup').querySelectorAll('button:not(:disabled)')];
  const index = nodes.indexOf(document.activeElement);
  if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
    event.preventDefault();
    nodes[(index + (event.key === 'ArrowDown' ? 1 : -1) + nodes.length) % nodes.length]?.focus();
  }
  if (event.key === 'Home' || event.key === 'End') { event.preventDefault(); nodes[event.key === 'Home' ? 0 : nodes.length - 1]?.focus(); }
  if (event.key === 'Escape') { event.preventDefault(); closePopup(true); }
  if (event.key === 'Tab') closePopup();
};
window.addEventListener('resize', () => closePopup());
function choice(text, action) { const button = btn(text, () => { closePopup(); return action(); }); button.setAttribute('role', 'menuitem'); return button; }
function buttonLabel(node, text) {
  node.replaceChildren(el('span', text));
}
const names = {
  create_document: 'Создание документа', create_spreadsheet: 'Создание таблицы Excel', attach_binary_file: 'Готовый двоичный файл', save_attachment: 'Сохранение вложения',
  open_terminal: 'Показ терминала', find_applications: 'Поиск программ', open_application: 'Запуск программы', create_presentation: 'Создание презентации PPTX',
  git_status: 'Состояние Git', git_diff: 'Изменения файла', attach_project_file: 'Файл проекта', attach_archive: 'Сборка ZIP',
  read_url: 'Чтение веб-страницы',
  get_system_folders: 'Папки Windows', find_folder: 'Поиск папки', read_directory: 'Просмотр папки',
  delete_directory: 'Удаление папки', generate_image: 'Генерация изображения',
  open_directory: 'Открыта папка', create_directory: 'Создание папки', attach_file: 'Готовый файл',
  open_file: 'Просмотр файла', read_file: 'Чтение файла', edit_file: 'Правка файла',
  create_file: 'Создание файла', write_file: 'Запись файла', delete_file: 'Удаление файла',
  rename_file: 'Перемещение файла', run_command: 'Команда PowerShell', search_files: 'Поиск текста в проекте', find_project_files: 'Поиск по именам файлов',
  list_files: 'Содержимое папки', get_project_info: 'Рабочая папка'
};
function stepsBlock(steps, seconds, checkpoint) {
  const details = el('details', '', 'work-steps');
  const elapsed = seconds ? Math.max(1, Math.round(seconds)) + ' с' : '';
  details.append(el('summary', [elapsed, steps.length + ' ' + plural(steps.length, ['действие', 'действия', 'действий'])].filter(Boolean).join(' · ')));
  for (const step of steps) {
    const child = el('details');
    child.append(el('summary', (step.success === false ? 'Ошибка · ' : '') + (names[step.tool] || step.tool) + (step.path ? ' · ' + step.path : '')));
    if (step.success === false) child.classList.add('step-error');
    if (step.path && step.success !== false) child.append(btn(step.path, () =>
      step.tool === 'read_url' ? rpc('external', { url: step.path }) :
      ['create_directory', 'open_directory', 'list_files'].includes(step.tool) ?
        rpc('openDirectory', { path: step.path }) : openFile(step.path), 'action'));
    child.append(el('pre', step.detail));
    details.append(child);
  }
  if (checkpoint) details.append(btn('Откатить ход', async () => {
    if (confirm('Вернуть файлы к состоянию до этого хода?')) {
      await rpc('undo', { id: checkpoint }); notice('Файлы восстановлены'); await refreshTree();
    }
  }, 'action'));
  return details;
}
function plural(count, words) {
  const number = count % 100;
  if (number >= 11 && number <= 14) return words[2];
  return count % 10 === 1 ? words[0] : count % 10 >= 2 && count % 10 <= 4 ? words[1] : words[2];
}
function markdown(target, text, withActions = true, preserve = false) {
  const content = el('div');
  content.innerHTML = DOMPurify.sanitize(marked.parse(text || ''), {
    ALLOW_DATA_ATTR: false, FORBID_TAGS: ['button', 'img', 'input', 'form', 'video', 'audio', 'style'],
    FORBID_ATTR: ['style', 'id', 'class']
  });
  const previous = new Set(target.children);
  if (preserve) reconcileChildren(target, content);
  else target.replaceChildren(...content.childNodes);
  if (preserve && !withActions) for (const child of target.children)
    if (!previous.has(child)) revealChat(child);
  if (withActions) for (const pre of target.querySelectorAll('pre')) {
    const value = pre.textContent;
    pre.before(btn('Копировать код', async () => { await navigator.clipboard.writeText(value); notice('Код скопирован'); }, 'action'));
  }
  for (const link of target.querySelectorAll('a')) link.onclick = event => {
    event.preventDefault();
    const path = link.getAttribute('href');
    if (!path) return;
    run(() => /^https?:\/\//i.test(path) ? rpc('external', { url: path }) : openFile(path));
  };
}
function history() {
  const box = $('#history');
  const query = $('#chatfilter').value.toLocaleLowerCase();
  const chats = (S.chats || []).filter(chat => (chat.experience || 'code') === (S.experience || 'code')).filter(chat => !!chat.archived === (historyView === 'archive'))
    .filter(chat => (chat.title + ' ' + (chat.project || '')).toLocaleLowerCase().includes(query));
  box.replaceChildren();
  $('#historyLabel').textContent = historyView === 'archive' ? 'Архив' : 'Последние';
  function row(chat, parent) {
    const title = chat.title === 'Новый чат' ? 'Новая задача' : chat.title;
    const item = el('div', '', 'history-row' + (S.id === chat.id ? ' selected' : ''));
    const button = btn(title, () => switchChat(chat.id), 'history-item');
    button.title = chat.title;
    button.setAttribute('aria-current', String(S.id === chat.id));
    button.disabled = busy;
    const options = btn('', () => chatMenu(options, chat), 'chat-options');
    options.append(icon('more')); options.title = 'Действия с чатом';
    options.setAttribute('aria-label', 'Действия с чатом ' + title);
    item.oncontextmenu = event => { event.preventDefault(); chatMenu(options, chat); };
    item.append(button, options); parent.append(item);
  }
  const pinned = chats.filter(chat => chat.pinned);
  if (pinned.length) {
    box.append(el('div', 'Закреплённые', 'history-heading'));
    pinned.forEach(chat => row(chat, box));
  }
  const projects = new Map();
  for (const chat of chats.filter(chat => !chat.pinned && chat.project)) {
    if (!projects.has(chat.project)) projects.set(chat.project, []);
    projects.get(chat.project).push(chat);
  }
  for (const [path, items] of projects) {
    const group = el('details', '', 'project-group');
    group.open = items.some(chat => chat.id === S.id) || localStorage.getItem('dikri.group.' + path) !== 'closed';
    const summary = el('summary'); summary.append(icon('folder'), el('span', path.split(/[\\/]/).pop()));
    summary.title = path; group.append(summary);
    const list = el('div', '', 'project-chats'); items.forEach(chat => row(chat, list)); group.append(list);
    group.ontoggle = () => localStorage.setItem('dikri.group.' + path, group.open ? 'open' : 'closed');
    box.append(group);
  }
  const recent = chats.filter(chat => !chat.pinned && !chat.project);
  if (recent.length && (projects.size || pinned.length)) box.append(el('div', 'Чаты', 'history-heading'));
  recent.forEach(chat => row(chat, box));
  if (!chats.length) box.append(el('p', query ? 'Ничего не найдено' : S.experience === 'chat' ? 'Здесь появятся твои чаты' : 'Здесь появятся твои задачи', 'empty-note'));
}
async function changeChat(chat, properties) {
  const next = await rpc('chatMeta', { id: chat.id, ...properties });
  S.chats = next.chats; S.title = next.title;
  $('#caption').textContent = S.title; history();
}
function deleteChatChoice(chat) {
  const button = choice('Удалить чат…', () => requestDeleteChat(chat));
  button.classList.add('danger'); button.disabled = busy; return button;
}
function requestDeleteChat(chat) {
  if (busy) { notice('Сначала останови текущую задачу.'); return; }
  const controls = el('div', '', 'dialog-actions');
  const cancel = btn('Отмена', closeModal, 'secondary');
  let version;
  const remove = btn('Удалить чат', async () => {
    if (busy) throw Error('Сначала останови текущую задачу.');
    const current = S.id === chat.id;
    if (current && !await safeSwitch()) return;
    if (current) { queuePaused = true; await saveState(); }
    const next = await rpc('deleteChat', { id: chat.id });
    drafts.delete(chat.id);
    localStorage.setItem('dikri.drafts', JSON.stringify([...drafts]));
    queueItems = queueItems.filter(item => item.chatId !== chat.id); persistQueue();
    const previousCount = navigation.slice(0, navigationAt + 1).filter(id => id !== chat.id).length;
    navigation = navigation.filter(id => id !== chat.id); navigationAt = previousCount - 1;
    if (current) { historyView = 'recent'; $('#chatfilter').value = ''; }
    await state(next);
    if (current) { attached = []; chips(); fill(drafts.get(S.id) || ''); hideMobileSidebar(); }
    if (modalVersion === version) await closeModal();
    notice('Чат удалён');
  }, 'danger');
  controls.append(cancel, remove);
  const title = chat.title.length > 200 ? chat.title.slice(0, 200) + '…' : chat.title;
  modal('Удалить чат?', el('p', '«' + title + '»'),
    el('p', 'Сообщения и вложения будут удалены без возможности восстановления в Dikri. Файлы проекта останутся на компьютере.'), controls);
  version = modalVersion; cancel.focus();
}
function chatMenu(anchor, chat) {
  menu(anchor, [
    choice('Переименовать…', async () => { const name = await ask('Название чата', chat.title); if (name) await changeChat(chat, { name }); }),
    choice(chat.pinned ? 'Открепить' : 'Закрепить', () => changeChat(chat, { pinned: !chat.pinned })),
    choice(chat.archived ? 'Вернуть из архива' : 'Архивировать', () => changeChat(chat, { archived: !chat.archived })),
    choice('Создать копию чата', async () => { if (!busy) { const id = await rpc('forkChat', { id: chat.id }); await switchChat(id); } }),
    deleteChatChoice(chat)
  ]);
}
function drawQueue() {
  const items = queueItems.filter(item => item.chatId === S.id);
  const box = $('#queue'); box.hidden = !items.length; box.replaceChildren();
  if (!items.length) return;
  const title = el('div', '', 'queue-heading');
  title.append(el('span', 'Далее · ' + items.length), el('span', '', 'space'));
  if (!busy) title.append(btn('Продолжить', () => { queuePaused = false; return drainQueue(); }, 'action'));
  title.append(btn('Очистить', () => { queueItems = queueItems.filter(item => item.chatId !== S.id); persistQueue(); }));
  box.append(title);
  for (const item of items) {
    const row = el('div', '', 'queue-row'); row.append(el('span', item.draft, 'cut'));
    const remove = btn('', () => { queueItems = queueItems.filter(candidate => candidate !== item); persistQueue(); });
    remove.append(icon('close')); remove.setAttribute('aria-label', 'Убрать из очереди'); row.append(remove); box.append(row);
  }
}
function persistQueue() { localStorage.setItem('dikri.queue', JSON.stringify(queueItems)); drawQueue(); }
async function drainQueue() {
  if (busy || queuePaused) return;
  const item = queueItems.find(item => item.chatId === S.id);
  if (item) { queueItems = queueItems.filter(candidate => candidate !== item); persistQueue(); await send(item); }
}
async function stop() { queuePaused = true; drawQueue(); await rpc('stop'); $('#activity').textContent = 'Останавливаю…'; }
function updateControls() {
  applyPreferences(); applyExperience();
  const blocked = ['new', 'project', 'models', 'mode', 'plugins'];
  document.querySelectorAll('[data-do]').forEach(button => {
    if (blocked.includes(button.dataset.do)) button.disabled = busy;
  });
  const sendButton = $('#send');
  if (sendButton.dataset.busy !== String(busy)) {
    sendButton.dataset.busy = String(busy); sendButton.replaceChildren(icon(busy ? 'stop' : 'up'));
    softMotion(sendButton.firstChild, [{ opacity: 0, transform: 'scale(.75)' }, { opacity: 1, transform: 'scale(1)' }], { duration: 140 });
  }
  document.body.classList.toggle('agent-working', busy);
  sendButton.setAttribute('aria-label', busy ? 'Остановить' : 'Отправить');
  sendButton.title = busy ? 'Остановить задачу' : 'Отправить · Enter';
  sendButton.disabled = !busy && !$('#prompt').value.trim();
  $('#queueSend').hidden = !busy || !$('#prompt').value.trim();
  $('#send').dataset.do = busy ? 'stop' : 'send';
  $('#hint').textContent = busy ? 'Enter — в очередь · Shift Enter — новая строка' : 'Enter — отправить · Shift Enter — новая строка';
  buttonLabel($('#model'), modelTitle(S.model));
  $('#model').title = modelTitle(S.model) + ' · Выбрать модель';
  mode = S.options?.mode === 'autoedit';
  const modeText = S.options?.mode === 'readonly' ? 'Только чтение' : mode ? 'Автоправки' : 'С подтверждением';
  $('#mode').replaceChildren(icon('shield'), el('span', modeText));
  $('#mode').setAttribute('aria-label', 'Разрешения агента · ' + modeText);
  const path = S.project?.split(/[\\/]/).pop();
  $('#projectName').replaceChildren(icon('folder'), el('span', path && !/^[a-f0-9]{32}$/i.test(path) ? path : 'Папка задачи'));
  $('#projectName').title = S.project || 'Выбрать рабочую папку';
}
function modelTitle(model) {
  if (!model) return 'Модель';
  if (model.startsWith('local::')) {
    if (/parable/i.test(model)) return 'Parable 4B';
    const qwen = model.match(/qwen(3(?:\.5)?)[-_](\d+(?:\.\d+)?)b/i);
    if (qwen) return 'Qwen' + qwen[1] + ' ' + qwen[2] + 'B';
    return S.localModels?.find(item => item.id === model)?.name || model.slice(7);
  }
  const match = model.match(/^GigaChat-(\d+)(?:-(.+))?$/i);
  return match ? (match[2]?.replaceAll('-', ' ') || 'Базовая') + ' ' + match[1] : model;
}
let resultSignature = '';
function renderResults() {
  const files = [...new Map([...(S.turns || [])].reverse().flatMap(turn => turn.attachments || []).map(file => [file.id, file])).values()];
  const signature = S.id + ':' + files.map(file => file.id).join(',');
  if (signature === resultSignature) return;
  const changedChat = !resultSignature.startsWith(S.id + ':');
  resultSignature = signature;
  const region = $('#results'), list = $('#resultFiles');
  region.hidden = !files.length;
  $('#resultsCount').textContent = files.length + ' ' + plural(files.length, ['файл', 'файла', 'файлов']);
  if (changedChat) { region.classList.remove('collapsed'); list.hidden = false; $('#resultsToggle').setAttribute('aria-expanded', 'true'); }
  list.replaceChildren(...files.map(file => {
    const tile = el('article', '', 'result-tile'); tile.setAttribute('role', 'listitem');
    const ext = (file.name.split('.').at(-1) || 'Файл').toUpperCase();
    const image = ['image/png', 'image/jpeg'].includes(file.mediaType);
    tile.dataset.kind = ext === 'PPTX' ? 'presentation' : ['HTML', 'HTM', 'SVG'].includes(ext) ? 'page' : 'document';
    const canOpen = !file.mediaType || image || ext === 'PPTX';
    const save = async () => { if (await rpc('saveAttachment', { id: file.id })) notice('Файл сохранён'); };
    const open = () => rpc('openAttachment', { id: file.id });
    const cover = btn('', canOpen ? open : save, 'result-cover');
    cover.setAttribute('aria-label', (canOpen ? 'Открыть ' : 'Сохранить ') + file.name);
    if (image) {
      const picture = el('img'); picture.src = 'data:' + file.mediaType + ';base64,' + file.content;
      picture.alt = file.name; picture.loading = 'lazy'; cover.append(picture);
    } else {
      cover.append(icon(ext === 'ZIP' ? 'archive' : 'file'), el('strong', ({PPTX:'Презентация',DOCX:'Документ',XLSX:'Таблица',PDF:'Документ PDF',ZIP:'Архив',HTML:'Веб-страница',HTM:'Веб-страница',SVG:'Иллюстрация',MD:'Материал',TXT:'Текст'})[ext] || ext));
      if (!file.mediaType && ['MD', 'TXT'].includes(ext)) cover.append(el('span', file.content.slice(0, 130), 'result-text'));
      else cover.append(el('small', ext));
    }
    const title = el('h3', file.name, 'result-name'); title.title = file.name;
    const bottom = el('div', '', 'result-bottom'); bottom.append(el('small', ext));
    if (canOpen) bottom.append(btn('Открыть', open));
    bottom.append(btn('Сохранить', save)); tile.append(cover, title, bottom); return tile;
  }));
  list.scrollLeft = 0;
  if (!changedChat && files.length) softMotion(region, [{ opacity: .4 }, { opacity: 1 }], { duration: 180 });
}
$('#resultsToggle').onclick = () => {
  const collapsed = $('#results').classList.toggle('collapsed');
  $('#resultFiles').hidden = collapsed; $('#resultsToggle').setAttribute('aria-expanded', String(!collapsed));
};
function welcome() {
  if (S.experience === 'chat') return chatWelcome();
  const box = el('div', '', 'welcome');
  const symbol = el('div', '', 'welcome-symbol'); symbol.append(icon('dikri'));
  box.append(symbol, el('h1', 'Файлы, код и готовые результаты'),
    el('p', S.project ? 'Рабочая папка открыта. Поручи Dikri найти код, изменить файл или проверить результат.' :
      'Создай что-нибудь новое или открой проект, над которым работаешь.'));
  const options = el('div', '', 'launch-options');
  for (const [glyph, title, description, action] of [
    ['file', 'Создать файл', 'Страница, код или документ', () => fill('Создай и прикрепи файл ')],
    ['folder', S.project ? 'Изучить проект' : 'Работать с проектом', S.project ? 'Разобраться в коде' : 'Открыть папку с файлами', () => S.project ? fill('Изучи структуру проекта и объясни, как он устроен.') : actions.project()]
  ]) {
    const button = btn('', action, 'launch-item'), label = el('span');
    label.append(el('strong', title), el('small', description));
    button.append(icon(glyph), label); options.append(button);
  }
  box.append(options);
  return box;
}
function render() {
  const thread = $('#thread');
  const sameChat = renderedChat === S.id;
  const previous = sameChat ? renderedTurns : [];
  const next = [];
  const arrivals = [];
  for (const [index, turn] of (S.turns || []).entries()) {
    const signature = turnSignature(turn), old = previous[index];
    if (old?.signature === signature && old.nodes.every(node => node.parentNode === thread)) {
      next.push(old); continue;
    }
    const pending = sameChat && pendingTurn?.chatId === S.id && pendingTurn.index === index &&
      pendingTurn.question === turn.question ? pendingTurn : null;
    const nodes = [pending?.user || el('div', turn.question, 'user')];
    if (turn.steps?.length) nodes.push(refreshSteps(pending?.steps, turn.steps, turn.seconds, turn.checkpoint));
    const meta = pending?.meta || el('div', '', 'meta');
    if (!pending) meta.append(icon('dikri'), el('span', S.experience === 'chat' ? 'Dikri' : 'Dikri Code'), el('span', modelTitle(turn.model)));
    nodes.push(meta);
    const answer = pending?.answer || el('article', '', 'answer');
    delete answer.dataset.waiting;
    markdown(answer, turn.answer, true, !!pending); nodes.push(answer);
    const outcome = turn.outcome || 'completed';
    if (outcome !== 'completed') nodes.push(el('div', { canceled: 'Задача остановлена', failed: 'Задача завершилась с ошибкой', limited: 'Выполнение приостановлено' }[outcome] || 'Задача не завершена', 'turn-outcome'));
    const responseActions = el('div', '', 'response-actions');
    const copy = btn('', async () => { await navigator.clipboard.writeText(turn.answer); notice('Ответ скопирован'); });
    copy.append(icon('copy')); copy.title = 'Копировать ответ'; copy.setAttribute('aria-label', copy.title);
    responseActions.append(copy);
    if (outcome !== 'completed') responseActions.append(btn('Повторить задачу', () => fill(turn.question), 'action'));
    nodes.push(responseActions);
    next.push({ signature, nodes });
    if (sameChat) arrivals.push(...nodes.filter(node => !pending || ![pending.user, pending.meta, pending.answer, pending.steps].includes(node)));
    if (pending && !revealedChatNodes.has(answer) && turn.answer) arrivals.push(answer);
  }
  const nodes = next.flatMap(turn => turn.nodes);
  if (!nodes.length) nodes.push(sameChat && $('.welcome') || welcome());
  let cursor = thread.firstChild;
  for (const node of nodes) {
    if (node !== cursor) thread.insertBefore(node, cursor);
    cursor = node.nextSibling;
  }
  while (cursor) { const after = cursor.nextSibling; cursor.remove(); cursor = after; }
  renderedChat = S.id; renderedTurns = next; pendingTurn = null;
  arrivals.forEach(node => revealChat(node));
  $('#caption').textContent = S.turns?.length ? S.title : (S.experience === 'chat' ? 'Новый чат' : 'Новая задача');
  if (!sameChat) sticky = true;
  renderResults(); history(); updateControls(); scrollEnd(!sameChat);
}
bindChatScroll();
function fill(text) {
  $('#prompt').value = text;
  $('#prompt').dispatchEvent(new Event('input'));
  $('#prompt').focus();
}
let preservedCodeRoot = null;
async function state(next) {
  if (!next) return;
  const changed = S.project !== next.project;
  const changedChat = S.id !== next.id;
  const switchingMode = S.experience && S.experience !== next.experience;
  if (switchingMode && S.experience === 'code') preservedCodeRoot = S.project;
  const keepCode = switchingMode && (next.experience === 'chat' || next.project === preservedCodeRoot);
  if (changed && !keepCode) await resetIde();
  S = next;
  if (next.window) syncWindowState(next.window);
  if (navigation[navigationAt] !== S.id) {
    navigation = navigation.slice(0, navigationAt + 1); navigation.push(S.id); navigationAt = navigation.length - 1;
  }
  if (next.models?.length) catalog = next.models;
  render(); drawQueue();
  if (changedChat) softMotion($('#thread'), [{ opacity: .25, transform: 'translateY(5px)' }, { opacity: 1, transform: 'none' }]);
  if (changed && !keepCode) await restoreIde(next.ide);
  if (keepCode && S.experience === 'code' && S.project) { await refreshTree(); for (const path of docs.keys()) await external(path); }
}
function stash() {
  drafts.set(S.id, $('#prompt').value);
  localStorage.setItem('dikri.drafts', JSON.stringify([...drafts]));
}
async function switchChat(id) {
  if (busy || id === S.id || !await safeSwitch()) return;
  stash();
  await saveState();
  await state(await rpc('selectChat', { id }));
  fill(drafts.get(id) || ''); attached = []; chips();
  hideMobileSidebar();
}
function chips() {
  $('#chips').replaceChildren(...attached.map((item, index) => btn('@' + item.path + ' ×', () => {
    attached.splice(index, 1); chips();
  })));
}
async function send(queued = null) {
  const draft = queued?.draft ?? $('#prompt').value.trim();
  if (!draft) return;
  if (busy) {
    queueItems.push({ chatId: S.id, draft, attached: attached.map(item => ({ ...item })) });
    attached = []; chips(); fill(''); persistQueue(); return;
  }
  if (!queued) queuePaused = false;
  if (!S.key && !S.model?.startsWith('local::')) { connectionSettings(); return; }
  if (catalog.length && !catalog.includes(S.model)) { actions.models(); return; }
  const context = queued?.attached ?? attached.map(item => ({ ...item }));
  let question = draft;
  for (const item of context) {
    const text = item.text ?? (await rpc('read', { path: item.path })).text;
    question += '\n\n@' + item.path + (item.range ? ' (' + item.range + ')' : '') + '\n' + text.slice(0, 8000);
  }
  busy = true; sticky = true; streamText = ''; liveSteps = [];
  $('#activity').textContent = 'Dikri работает…';
  $('.welcome')?.remove();
  const user = el('div', draft, 'user');
  const meta = el('div', '', 'meta'); meta.append(icon('dikri'), el('span', S.experience === 'chat' ? 'Dikri' : 'Dikri Code'), el('span', modelTitle(S.model)));
  live = el('article', '', 'answer'); live.dataset.waiting = 'true';
  pendingTurn = { chatId: S.id, index: S.turns?.length || 0, question, user, meta, answer: live, steps: null };
  $('#thread').append(user, meta, live);
  revealChat(user); revealChat(meta, 60);
  if (!queued) { attached = []; chips(); fill(''); }
  updateControls(); scrollEnd(); history();
  let completed = false;
  try {
    const next = await rpc('send', { text: question });
    cancelAnimationFrame(streamFrame); streamFrame = 0; live = null;
    stash(); await state(next);
    const outcome = next.turns?.at(-1)?.outcome || 'completed';
    completed = outcome === 'completed';
    if (!completed) { queuePaused = true; notice('Очередь приостановлена: предыдущая задача не завершена.'); }
  } catch (error) {
    queuePaused = true;
    queueItems.unshift({ chatId: S.id, draft, attached: context }); persistQueue(); render(); throw error;
  }
  finally {
    busy = false; live = null; cancelAnimationFrame(streamFrame); streamFrame = 0;
    $('#activity').textContent = ''; $('#activity').classList.remove('running');
    showAnimated($('#approval'), false); updateControls(); history(); drawQueue();
    if (completed && !queuePaused) setTimeout(() => run(drainQueue), 100);
  }
}
function approval(value) {
  const proposal = value.proposal, box = $('#approval');
  const dirty = proposal.tool !== 'open_application' && (hasDirty(proposal.path) || proposal.tool === 'rename_file' && hasDirty(proposal.command));
  const respond = decision => rpc('approval', { id: value.id, decision, scope: value.scope });
  if (!dirty && value.repeatable && value.granted) { run(() => respond('yes')); return; }
  showAnimated(box, true, { y: 6 });
  box.replaceChildren(el('strong', (names[proposal.tool] || proposal.tool) + (proposal.path ? ' · ' + proposal.path : '')));
  if (dirty) box.append(el('p', 'В редакторе есть несохранённые изменения. Сохрани файл и повтори действие.'));
  if (proposal.tool === 'run_command') {
    box.append(el('p', 'Команда запустится в рабочей папке с правами твоей учётной записи.'), el('pre', proposal.command));
  } else if (proposal.tool === 'generate_image') {
    box.append(el('p', proposal.after));
  } else if (proposal.tool === 'open_application') {
    box.append(el('p', 'Программа запустится с правами твоей учётной записи Windows.'), el('pre', proposal.after));
  } else if(['open_directory','read_directory','delete_directory','read_url'].includes(proposal.tool)) {
    box.append(el('p',proposal.path),el('p',proposal.after));
  } else {
    if (proposal.tool === 'rename_file') box.append(el('p', 'Новое имя · ' + proposal.command));
    const pre = el('pre');
    for (const diff of Diff.diffLines(proposal.before, proposal.after)) pre.append(el('span', diff.value, diff.added ? 'add' : diff.removed ? 'del' : ''));
    box.append(pre);
    if (['edit_file', 'write_file', 'create_file'].includes(proposal.tool)) box.append(btn('Сравнить изменения', () => showDiff(proposal), 'action'));
  }
  const controls = el('div', '', 'row');
  if (!dirty) {
    controls.append(btn(['run_command', 'open_application'].includes(proposal.tool) ? 'Запустить' : 'Принять', () => respond('yes'), 'primary'));
    if (value.repeatable) controls.append(btn('Разрешать для файла', () => respond('always'), 'secondary'));
  }
  controls.append(btn('Отклонить', () => respond('no'), 'secondary'));
  box.append(controls); scrollEnd();
}
stream.addEventListener('message', event => {
  const message = event.data;
  if (message.id) {
    const request = waiting.get(message.id);
    if (request) {
      waiting.delete(message.id);
      message.error ? request.reject(new Error(message.error)) : request.resolve(message.result);
    }
    return;
  }
  const value = message.value;
  switch (message.evt) {
    case 'localStatus': if (busy) $('#activity').textContent = value; break;
    case 'windowState': syncWindowState(value); break;
    case 'showTerminal': run(() => showAgentTerminal(value)); break;
    case 'workspace': S.project = value; updateControls(); break;
    case 'token':
      if (live) {
        streamText += value;
        if (!streamFrame) streamFrame = requestAnimationFrame(() => {
          streamFrame = 0;
          if (live) { delete live.dataset.waiting; revealedChatNodes.add(live); markdown(live, streamText, false, true); scrollEnd(); }
        });
      }
      break;
    case 'working': $('#activity').textContent = (names[value.tool] || value.tool) + (value.path ? ' · ' + value.path : ''); break;
    case 'step':
      if (live) {
        cancelAnimationFrame(streamFrame); streamFrame = 0; liveSteps.push(value);
        const existing = pendingTurn?.steps;
        const group = refreshSteps(existing, liveSteps); group.classList.add('live-steps');
        if (!existing) { pendingTurn.meta.before(group); revealChat(group); }
        pendingTurn.steps = group;
        live.textContent = ''; live.dataset.waiting = 'true'; streamText = ''; scrollEnd();
      }
      break;
    case 'approval': approval(value); break;
    case 'approved': showAnimated($('#approval'), false); if ($('#modal').classList.contains('wide')) closeModal(); break;
    case 'preview': run(() => openFile(value.path, value.line, true)); break;
    case 'changed': run(async () => { modified.add(value.path); await refreshTree(); await external(value.path); }); break;
    case 'watch': if (S.experience !== 'chat') watchPath(value); break;
    case 'output': appendLog(value); break;
    case 'term': termData(value); break;
  }
});
function labeledInput(label, placeholder, type = 'text') {
  const wrapper = el('label', '', 'field-label'), input = el('input');
  wrapper.append(el('span', label), input);
  input.placeholder = placeholder; input.type = type; input.autocomplete = 'off'; input.spellcheck = false;
  return { wrapper, input };
}
function settings() {
  openSettings();
}
function connectionSettings(container = null) {
  const field = labeledInput('Ключ авторизации', 'Authorization key…', 'password');
  const feedback = el('div', '', 'inline-status');
  const buttons = el('div', '', 'dialog-actions');
  buttons.append(btn('Сохранить ключ', async () => {
    if (!field.input.value.trim()) { field.input.focus(); throw Error('Вставь ключ авторизации из проекта GigaChat API.'); }
    await rpc('key', { key: field.input.value });
    field.input.value = ''; S.key = true; updateControls();
    feedback.textContent = 'Ключ сохранён. Проверяю связь…';
    await rpc('checkConnection'); await loadModels(); feedback.textContent = 'GigaChat подключён.';
  }, 'primary'), btn('Проверить связь', async () => {
    feedback.textContent = 'Подключаюсь…';
    await rpc('checkConnection'); await loadModels(); feedback.textContent = 'GigaChat подключён.';
  }, 'secondary'));
  buttons.firstChild.disabled = busy; buttons.firstChild.dataset.requiresIdle = '';
  const nodes = [localConnectionSettings(), el('h3', 'GigaChat'), el('p', S.key ? 'Ключ уже сохранён. Здесь можно заменить его или проверить соединение.' :
    'Для облачных моделей добавь ключ своего проекта GigaChat API.'), field.wrapper, buttons, feedback];
  if (container instanceof Element) container.append(...nodes);
  else modal('Подключения', ...nodes);
}
function localConnectionSettings() {
  const area = el('section', '', 'local-connection');
  const config = S.localProvider || { endpoint: 'http://127.0.0.1:1234', autoStart: true };
  const address = labeledInput('Адрес локального сервера', 'http://127.0.0.1:1234');
  address.input.value = config.endpoint;
  const auto = el('label', '', 'plugin-option'), check = el('input'); check.type = 'checkbox'; check.checked = config.autoStart !== false;
  const text = el('span'); text.append(el('strong', 'Запускать движок по запросу'), el('small', 'Если Bionic закрыт, Dikri попробует запустить его локальный API в фоне.'));
  auto.append(check, text);
  const status = el('p', config.enabled ? 'Подключение настроено. Модели доступны в списке выбора.' : 'Ключ API не нужен. Сообщения обрабатываются на ноутбуке.', 'settings-note');
  status.setAttribute('role', 'status');
  const controls = el('div', '', 'dialog-actions');
  const connect = btn('Подключить Bionic', async () => {
    connect.disabled = true; status.textContent = 'Подключаюсь к локальному движку…';
    try {
      S.localProvider = await rpc('localSettings', { enabled: true, endpoint: address.input.value.trim(), autoStart: check.checked });
      const found = await rpc('localConnect'); await loadModels();
      status.textContent = 'Доступно локальных моделей · ' + found.length; disable.hidden = false;
    } catch (error) { status.textContent = error.message; throw error; }
    finally { connect.disabled = busy; }
  }, 'primary');
  const disable = btn('Отключить', async () => {
    S.localProvider = await rpc('localSettings', { enabled: false, endpoint: address.input.value.trim(), autoStart: check.checked });
    await loadModels(); disable.hidden = true; status.textContent = 'Локальные модели отключены.';
  }, 'secondary');
  disable.hidden = !config.enabled;
  for (const button of [connect, disable]) { button.disabled = busy; button.dataset.requiresIdle = ''; }
  controls.append(connect, disable);
  area.append(el('h3', 'Модели на ноутбуке'), el('p', 'Bionic · те же инструменты агента, файлы, команды и приложения. Картинки через GigaChat запрашивают отдельное подтверждение.'), address.wrapper, auto, controls, status);
  return area;
}
function models() {
  const list = el('div', '', 'model-list');
  const available = [...new Set(catalog.length ? catalog : [S.model])].filter(Boolean)
    .sort((a, b) => Number(b.match(/^GigaChat-(\d+)/)?.[1] || 0) - Number(a.match(/^GigaChat-(\d+)/)?.[1] || 0));
  for (const [label, local] of [['На ноутбуке', true], ['GigaChat', false]]) {
  const group = available.filter(model => model.startsWith('local::') === local);
  if (!group.length) continue;
  list.append(el('div', label, 'model-group-label'));
  for (const model of group) {
    const button = btn('', async () => {
      S.model = await rpc('model', { model }); closePopup(true); updateControls();
    }, 'model-option' + (model === S.model ? ' selected' : ''));
    const text = el('span', '', 'model-option-text'); text.append(el('span', modelTitle(model)));
    if (local) {
      const info = S.localModels?.find(item => item.id === model);
      text.append(el('small', info?.sizeBytes > 6000000000 ? 'Локально · больше RAM, медленнее' : (S.experience === 'chat' ? 'Локально · диалог' : 'Локально · инструменты агента')));
    }
    button.append(text);
    if (model === S.model) button.append(icon('check'));
    button.title = modelTitle(model); button.dataset.model = model;
    button.setAttribute('role', 'menuitemradio'); button.setAttribute('aria-checked', String(model === S.model));
    list.append(button);
  }
  }
  if (!available.length) list.append(el('p', 'Список пока пуст', 'empty-note'));
  const heading = el('div', S.experience === 'chat' ? 'Модель для Dikri' : 'Модель для Dikri Code', 'picker-heading');
  const refresh = btn('', async () => { await loadModels(); closePopup(); models(); }, 'picker-refresh');
  refresh.append(icon('refresh')); refresh.title = 'Обновить модели'; refresh.setAttribute('aria-label', refresh.title);
  heading.append(refresh);
  const nodes = [heading, list];
  if (S.modelNotice) nodes.push(el('p', S.modelNotice, 'model-picker-note'));
  menu($('#model'), nodes, { className: 'model-picker', label: 'Выбор модели', alignEnd: true });
}
async function loadModels() {
  const result = await rpc('modelCatalog');
  catalog = result.models; S.model = result.model || S.model; S.localModels = result.localModels; S.modelNotice = result.notice; updateControls();
}
Object.assign(actions, {
  send, stop, settings, models,
  plugins: () => openSettings('extensions'),
  review: async () => {
    if (!S.project) { notice('Изменения появятся после работы с файлами проекта.'); return; }
    const changes = await rpc('changes');
    const list = el('div', '', 'changes-list');
    for (const change of changes) {
      const added = Diff.diffLines(change.before, change.after).filter(part => part.added).reduce((sum, part) => sum + part.count, 0);
      const removed = Diff.diffLines(change.before, change.after).filter(part => part.removed).reduce((sum, part) => sum + part.count, 0);
      const row = btn('', () => showDiff(change), 'change-row');
      row.append(icon('file'), el('span', change.path, 'cut'), el('span', '+' + added, 'add'), el('span', '−' + removed, 'del'));
      list.append(row);
    }
    if (!changes.length) list.append(el('p', 'В этом чате пока нет правок файлов. Изменения Git доступны отдельно.'));
    modal('Изменения агента · ' + changes.length, list);
  },
  home: () => { historyView = 'recent'; history(); },
  archive: () => { historyView = historyView === 'archive' ? 'recent' : 'archive'; history(); },
  historySearch: () => {
    const field = labeledInput('Поиск по чатам', 'Название, вопрос или ответ…');
    const results = el('div', '', 'history-results');
    let version = 0;
    field.input.oninput = () => {
      clearTimeout(field.timer); const current = ++version;
      field.timer = setTimeout(() => run(async () => {
        const found = await rpc('historySearch', { query: field.input.value });
        if (current !== version || !$('#modal').open) return;
        results.replaceChildren(...found.map(item => {
          const button = btn('', async () => { if (!busy) { closeModal(); await switchChat(item.id); } }, 'result');
          button.append(el('strong', item.title + (item.archived ? ' · архив' : '')), el('small', item.snippet)); return button;
        }));
        if (!found.length) results.append(el('p', field.input.value.length < 2 ? 'Введи хотя бы два символа' : 'Ничего не найдено', 'empty-note'));
      }), 180);
    };
    modal('Поиск по истории', field.wrapper, results); field.input.focus();
  },
  back: () => navigate(-1), forward: () => navigate(1),
  minimize: () => rpc('window', { action: 'min' }),
  maximize: async () => { await rpc('window', { action: 'max' }); },
  closeWindow: () => rpc('window', { action: 'close' }),
  fileMenu: () => menu($('[data-do=fileMenu]'), [
    choice('Новый чат                     Ctrl N', actions.new),
    choice('Открыть папку…              Ctrl O', actions.project),
    choice('Экспортировать диалог…', () => rpc('export')),
    choice('Закрыть окно', actions.closeWindow)
  ]),
  editMenu: () => menu($('[data-do=editMenu]'), [
    choice('Поиск по истории              Ctrl K', actions.historySearch),
    choice('Поиск по проекту       Ctrl Shift F', () => actions.search()),
    choice('Очистить черновик', () => fill(''))
  ]),
  viewMenu: () => menu($('[data-do=viewMenu]'), [
    choice('Назад                              Alt ←', actions.back),
    choice('Вперёд                             Alt →', actions.forward),
    choice('Боковая панель', actions.sidebar),
    choice('Редактор                             Ctrl B', () => actions.ide()),
    choice('Терминал                              Ctrl J', () => actions.terminal()),
    choice('Архив чатов', actions.archive)
  ]),
  helpMenu: () => menu($('[data-do=helpMenu]'), [choice('Как работать с Dikri', () => actions.guide()), choice('Подключение к GigaChat', settings)]),
  sidebar: () => setSidebar(!(sidebarTarget ?? (innerWidth < 900 ? document.body.classList.contains('showSide') : !document.body.classList.contains('hideSide')))),
  filter: () => { $('#chatfilter').hidden = !$('#chatfilter').hidden; if (!$('#chatfilter').hidden) $('#chatfilter').focus(); },
  down: () => { sticky = true; scrollEnd(); },
  project: async () => {
    if (S.experience === 'chat') { await setExperience('code'); if (S.experience !== 'code') return; }
    if (busy || !await safeSwitch()) return;
    stash(); await saveState();
    const next = await rpc('openProject');
    if (next) { await state(next); fill(drafts.get(next.id) || ''); attached = []; chips(); showIde(true); hideMobileSidebar(); }
  },
  new: async () => {
    if (busy || !await safeSwitch()) return;
    stash(); await saveState();
    await state(await rpc('newChat')); attached = []; chips(); fill(''); sticky = true;
    hideMobileSidebar();
  },
  workspace: () => {
    if (!S.project) return actions.project();
    menu($('#projectName'), [
      choice('Открыть в Проводнике', () => rpc('openDirectory', { path: '' })),
      choice('Файлы проекта', () => showIde(true)),
      choice('Отвязать папку от чата', async () => {
        if (busy || !await safeSwitch()) return;
        stash(); await saveState(); await state(await rpc('detachProject'));
      }),
      choice('Выбрать другую папку…', actions.project)
    ]);
  },
  mode: () => menu($('#mode'), [
    choice((S.options?.mode === 'approval' ? '✓ ' : '') + 'Подтверждать каждую правку', () => setMode('approval')),
    choice((mode ? '✓ ' : '') + 'Автоправки в рабочей папке', () => setMode('autoedit')),
    choice((S.options?.mode === 'readonly' ? '✓ ' : '') + 'Только чтение', () => setMode('readonly'))
  ]),
  more: () => {
    const current = S.chats?.find(chat => chat.id === S.id) || { id: S.id, title: S.title };
    const items = [
      choice('Переименовать…', async () => { const name = await ask('Название чата', S.title); if (name) await changeChat(current, { name }); }),
      choice(current.pinned ? 'Открепить чат' : 'Закрепить чат', () => changeChat(current, { pinned: !current.pinned })),
      choice(current.archived ? 'Вернуть из архива' : 'Архивировать', () => changeChat(current, { archived: !current.archived })),
      choice('Создать копию чата', async () => { if (!busy) await switchChat(await rpc('forkChat', { id: S.id })); }),
      choice('Экспортировать диалог…', () => rpc('export'))
    ];
    if (S.chats?.some(chat => chat.id === current.id)) items.push(deleteChatChoice(current));
    if (S.turns?.some(turn => turn.steps?.length)) items.unshift(choice('Развернуть действия агента', () => {
      document.querySelectorAll('#thread > details').forEach(detail => detail.open = true);
    }));
    menu($('[data-do=more]'), items);
  },
  guide: () => modal('Как работать с Dikri',
    el('p', 'Напиши задачу внизу. Dikri может создавать файлы и открывать их для просмотра.'),
    el('p', 'Кнопка «Открыть папку» подключает проект. Файлы появятся в редакторе. Правки агента можно сравнить и принять.'),
    el('p', 'Ctrl B — редактор. Ctrl J — терминал. Ctrl Shift F — поиск по проекту. Ctrl S — сохранить файл.'),
    btn('Подключить GigaChat', settings, 'secondary'))
});
async function setSidebar(visible) {
  const version = ++sidebarVersion; sidebarTarget = visible;
  const narrow = innerWidth < 900;
  if (visible) {
    document.body.classList.toggle(narrow ? 'showSide' : 'hideSide', narrow);
    softMotion($('#side'), [{ opacity: 0, transform: 'translateX(-14px)' }, { opacity: 1, transform: 'none' }], { duration: 240 });
    if (narrow) softMotion($('#sideShade'), [{ opacity: 0 }, { opacity: 1 }]);
  } else {
    await softMotion($('#side'), [{ opacity: 1, transform: 'none' }, { opacity: 0, transform: 'translateX(-10px)' }], { duration: 145 });
    if (version !== sidebarVersion) return;
    document.body.classList.toggle(narrow ? 'showSide' : 'hideSide', !narrow);
  }
}
function hideMobileSidebar() { if (innerWidth < 900 && document.body.classList.contains('showSide')) return setSidebar(false); }
window.addEventListener('resize', () => { sidebarTarget = null; });
async function setMode(value) {
  await updateAgentOptions({ mode: value });
  if (value === 'readonly') notice('Агент может изучать файлы и отвечать. Изменения, команды и создание вложений запрещены.');
  if (value === 'autoedit') notice('Автоправки разрешены. Команды и удаление требуют подтверждения.');
}

async function navigate(direction) {
  let index = navigationAt + direction;
  while (index >= 0 && index < navigation.length && !(S.chats || []).some(chat => chat.id === navigation[index])) index += direction;
  if (busy || index < 0 || index >= navigation.length || !await safeSwitch()) return;
  const id = navigation[index];
  stash(); await saveState(); navigationAt = index;
  await state(await rpc('selectChat', { id })); fill(drafts.get(id) || ''); attached = []; chips();
}
function syncWindowState(value) {
  const button = $('[data-do=maximize]');
  button.replaceChildren(icon(value.maximized ? 'restore' : 'square'));
  button.title = value.maximized ? 'Восстановить размер' : 'Развернуть';
  button.setAttribute('aria-label', button.title);
  button.setAttribute('aria-pressed', String(value.maximized));
  document.body.classList.toggle('maximized', value.maximized);
}
document.addEventListener('click', event => {
  const button = event.target.closest('[data-do]');
  if (button && !button.disabled && actions[button.dataset.do]) run(actions[button.dataset.do]);
});
$('#sideShade').onclick = hideMobileSidebar;
$('#chatfilter').oninput = history;
$('#prompt').oninput = event => {
  const input = event.target;
  input.style.height = 'auto'; input.style.height = Math.min(180, Math.max(55, input.scrollHeight)) + 'px';
  updateControls(); atSuggest();
  clearTimeout(stash.timer);
  if (!busy && S.id) stash.timer = setTimeout(stash, 250);
};
$('#prompt').onkeydown = event => {
  if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) { event.preventDefault(); run(send); }
};
document.addEventListener('keydown', event => {
  if (event.key === 'Escape') { if (!$('#popup').hidden) closePopup(true); hideMobileSidebar(); }
  if (event.altKey && ['ArrowLeft', 'ArrowRight'].includes(event.key)) { event.preventDefault(); run(() => navigate(event.key === 'ArrowLeft' ? -1 : 1)); }
  if (!event.ctrlKey || event.altKey) return;
  const action = event.shiftKey && event.code === 'KeyF' ? 'search' :
    { KeyB: 'ide', KeyJ: 'terminal', KeyS: 'save', KeyO: 'project', KeyN: 'new', KeyK: 'historySearch' }[event.code];
  if (action) { event.preventDefault(); if (!busy || !['project', 'new'].includes(action)) run(actions[action]); }
});
window.addEventListener('DOMContentLoaded', () => run(async () => {
  try { drafts = new Map(JSON.parse(localStorage.getItem('dikri.drafts') || '[]')); } catch { drafts = new Map(); }
  try { queueItems = JSON.parse(localStorage.getItem('dikri.queue') || '[]'); if (!Array.isArray(queueItems)) queueItems = []; } catch { queueItems = []; }
  queuePaused = true;
  await state(await rpc('state')); fill(drafts.get(S.id) || '');
  if (S.warnings?.length) modal('Не все данные удалось загрузить', ...S.warnings.map(warning => el('p', warning)));
  await loadModels();
}));

