/* Dikri and Dikri Code share the app; conversations and model choices stay separate. */
'use strict';
const experienceContexts = new Map();
let changingExperience = false;
async function setExperience(experience) {
  if (busy || changingExperience || S.experience === experience) return;
  changingExperience = true; applyExperience(); closePopup();
  try {
    if (!await safeSwitch()) return;
    experienceContexts.set(S.id, attached.map(item => ({ ...item })));
    stash(); await saveState(); historyView = 'recent';
    await state(await rpc('experience', { experience }));
    attached = experienceContexts.get(S.id) || []; chips(); fill(drafts.get(S.id) || '');
    hideMobileSidebar();
  } finally { changingExperience = false; applyExperience(); }
}
function applyExperience() {
  const experience = S.experience || 'code';
  document.body.dataset.experience = experience;
  for (const button of document.querySelectorAll('[data-experience]')) {
    const selected = button.dataset.experience === experience;
    button.setAttribute('aria-selected', String(selected)); button.tabIndex = selected ? 0 : -1; button.disabled = busy || changingExperience;
  }
  $('#prompt').setAttribute('aria-label', experience === 'chat' ? 'Сообщение Dikri' : 'Задача для Dikri Code');
  $('#mode').hidden = experience === 'chat';
  $('#prompt').placeholder = experience === 'chat' ? 'Сообщение Dikri' : 'Задача для Dikri Code';
  const newButton = document.querySelector('.new');
  for (const node of newButton.childNodes) if (node.nodeType === Node.TEXT_NODE) node.textContent = experience === 'chat' ? 'Новый чат ' : 'Новая задача ';
  newButton.querySelector('kbd').textContent = 'Ctrl N';
}
function chatWelcome() {
  const box = el('div', '', 'welcome chat-welcome'), mark = el('div', '', 'welcome-symbol'); mark.append(icon('dikri'));
  box.append(mark, el('h1', 'Давай разберёмся'), el('p', 'Вопросы, тексты и идеи. Начни с того, что сейчас важно.'));
  const options = el('div', '', 'launch-options');
  options.append(btn('Объяснить тему', () => fill('Объясни простыми словами '), 'launch-item'), btn('Написать текст', () => fill('Помоги написать '), 'launch-item'));
  box.append(options); return box;
}
const modeButtons = [...document.querySelectorAll('[data-experience]')];
for (const button of modeButtons) button.onclick = () => run(() => setExperience(button.dataset.experience));
$('#experienceSwitch').onkeydown = event => {
  if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key) || busy) return;
  event.preventDefault();
  const at = modeButtons.indexOf(document.activeElement);
  const target = modeButtons[event.key === 'Home' ? 0 : event.key === 'End' ? 1 : (at + 1) % 2];
  run(async () => { await setExperience(target.dataset.experience); target.focus(); });
};

for (const name of ['ide', 'terminal', 'search', 'git', 'save']) {
  const action = actions[name];
  actions[name] = async () => {
    if (S.experience === 'chat') { await setExperience('code'); if (S.experience !== 'code') return; }
    return action();
  };
}
