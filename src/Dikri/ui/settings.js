'use strict';

const defaultPreferences = { displayName: '', about: '', responseStyle: 'standard', textSize: 'standard', reduceMotion: false, theme: 'green' };
let appliedTheme = '';
function applyTheme(theme) {
  if (appliedTheme === theme && document.documentElement.dataset.theme === theme) return;
  appliedTheme = theme;
  document.documentElement.dataset.theme = ['dark', 'light', 'green'].includes(theme) ? theme : 'green';
  document.querySelector('meta[name=theme-color]').content = getComputedStyle(document.documentElement).getPropertyValue('--bg').trim();
  if (typeof syncEditorTheme === 'function') syncEditorTheme();
}
let settingsSection = 'profile';
function profileInitials(name) {
  const words = (name || '').trim().split(/\s+/).filter(Boolean).slice(0, 2);
  const segmenter = new Intl.Segmenter('ru', { granularity: 'grapheme' });
  return words.map(word => [...segmenter.segment(word)][0].segment).join('').toLocaleUpperCase() || 'D';
}
function applyPreferences() {
  const preferences = { ...defaultPreferences, ...S.preferences };
  applyTheme(preferences.theme);
  setAppMotion(preferences.reduceMotion);
  document.documentElement.dataset.textSize = preferences.textSize;
  document.documentElement.classList.toggle('reduce-motion', preferences.reduceMotion);
  const avatar = $('#profileButton');
  avatar.textContent = profileInitials(preferences.displayName);
  avatar.title = preferences.displayName || 'Локальный профиль';
  avatar.setAttribute('aria-label', avatar.title + ' · Меню профиля');
  $('#sideProfile .profile-monogram').textContent = avatar.textContent;
  $('#sideProfile strong').textContent = preferences.displayName || 'Мой профиль';
  document.querySelectorAll('[data-requires-idle]').forEach(button => button.disabled = busy);
}
actions.profile = () => {
  const identity = el('div', '', 'profile-identity');
  identity.append(el('span', profileInitials(S.preferences?.displayName), 'profile-monogram'));
  const label = el('div'); label.append(el('strong', S.preferences?.displayName || 'Локальный профиль'), el('small', 'На этом устройстве'));
  identity.append(label);
  menu($('#sideProfile'), [identity,
    choice('Настройки', () => openSettings('profile')),
    choice('Использование', () => openSettings('usage')),
    choice('О Dikri', actions.guide)], { label: 'Профиль', className: 'profile-menu' });
};

function settingsSelect(label, choices, value, change) {
  const field = el('label', '', 'field-label'), select = el('select');
  field.append(el('span', label), select);
  for (const [id, title] of choices) { const option = el('option', title); option.value = id; select.append(option); }
  select.value = value; select.onchange = () => change(select.value);
  return field;
}

function openSettings(section = settingsSection) {
  const draft = { ...defaultPreferences, ...S.preferences };
  const shell = el('div', '', 'settings-shell'), navigation = el('nav', '', 'settings-nav');
  navigation.setAttribute('role', 'tablist'); navigation.setAttribute('aria-label', 'Разделы настроек');
  const compact = matchMedia('(max-width: 700px)');
  const orientTabs = () => navigation.setAttribute('aria-orientation', compact.matches ? 'horizontal' : 'vertical');
  compact.addEventListener('change', orientTabs); orientTabs();
  const pane = el('section', '', 'settings-pane'); pane.id = 'settingsPanel'; pane.setAttribute('role', 'tabpanel');
  const footer = el('div', '', 'settings-footer'), feedback = el('span', '', 'settings-feedback');
  feedback.setAttribute('role', 'status');
  let viewVersion = 0;
  const save = btn('Сохранить', async () => {
    S.preferences = await rpc('preferences', draft); Object.assign(draft, S.preferences);
    applyPreferences(); feedback.textContent = 'Сохранено';
    footer.hidden = !['profile', 'appearance'].includes(pane.dataset.section);
  }, 'primary');
  save.id = 'settingsSave'; save.dataset.requiresIdle = ''; save.disabled = busy;
  footer.append(feedback, save);
  const edit = (name, value) => { draft[name] = value; feedback.textContent = 'Есть несохранённые изменения'; };
  const tabs = [
    ['profile', 'Профиль', 'person'], ['appearance', 'Интерфейс', 'type'], ['usage', 'Использование', 'chart'],
    ['extensions', 'Расширения', 'plugin'], ['connection', 'Подключение', 'settings']
  ];
  function show(id) {
    settingsSection = id; pane.dataset.section = id;
    const version = ++viewVersion;
    pane.replaceChildren();
    pane.scrollTop = 0;
    for (const tab of navigation.children) {
      const selected = tab.dataset.section === id;
      tab.setAttribute('aria-selected', String(selected)); tab.tabIndex = selected ? 0 : -1;
    }
    pane.setAttribute('aria-labelledby', 'settingsTab-' + id);
    footer.hidden = !['profile', 'appearance'].includes(id) && feedback.textContent !== 'Есть несохранённые изменения';
    pane.append(el('h2', tabs.find(tab => tab[0] === id)[1]));
    if (id === 'profile') {
      pane.append(el('p', 'Как к тебе обращаться и какие ответы тебе удобнее.'));
      const name = labeledInput('Имя', 'Как к тебе обращаться');
      name.input.id = 'displayName'; name.input.maxLength = 60; name.input.value = draft.displayName;
      name.input.autocomplete = 'nickname'; name.input.oninput = () => edit('displayName', name.input.value);
      const about = el('label', '', 'field-label'), text = el('textarea');
      text.id = 'aboutYou'; text.rows = 3; text.maxLength = 400; text.value = draft.about;
      text.placeholder = 'Например: учусь на программиста, люблю простые объяснения';
      text.oninput = () => edit('about', text.value); about.append(el('span', 'О тебе · необязательно'), text);
      pane.append(name.wrapper, about, settingsSelect('Подробность ответов',
        [['standard', 'По ситуации'], ['brief', 'Кратко'], ['detailed', 'Подробно']], draft.responseStyle, value => edit('responseStyle', value)));
      pane.append(el('p', 'Профиль сохраняется на этом устройстве. Имя и описание отправляются модели вместе с сообщениями для персонализации ответов.', 'settings-note'));
    } else if (id === 'appearance') {
      pane.append(el('p', 'Выбери оформление. Тему можно посмотреть до сохранения.'));
      const themes = el('div', '', 'theme-options'); themes.setAttribute('role', 'radiogroup'); themes.setAttribute('aria-label', 'Тема оформления');
      for (const [value, title] of [['dark', 'Тёмная'], ['light', 'Светлая'], ['green', 'Зелёная']]) {
        const option = btn('', () => {
          edit('theme', value); applyTheme(value);
          for (const item of themes.children) { item.setAttribute('aria-checked', String(item === option)); item.tabIndex = item === option ? 0 : -1; }
        }, 'theme-option');
        option.dataset.theme = value; option.setAttribute('role', 'radio'); option.setAttribute('aria-checked', String(draft.theme === value)); option.tabIndex = draft.theme === value ? 0 : -1;
        const sample = el('span', '', 'theme-sample'); sample.setAttribute('aria-hidden', 'true');
        option.append(sample, el('span', title)); themes.append(option);
      }
      themes.onkeydown = event => {
        const items = [...themes.children], at = items.indexOf(document.activeElement);
        const step = ['ArrowRight', 'ArrowDown'].includes(event.key) ? 1 : ['ArrowLeft', 'ArrowUp'].includes(event.key) ? -1 : 0;
        if (step) { event.preventDefault(); const target = items[(at + step + items.length) % items.length]; target.click(); target.focus(); }
      };
      pane.append(themes);
      pane.append(settingsSelect('Размер текста в чате', [['small', 'Компактный'], ['standard', 'Обычный'], ['large', 'Крупный']],
        draft.textSize, value => edit('textSize', value)));
      const motion = el('label', '', 'preference-toggle'), check = el('input');
      check.type = 'checkbox'; check.checked = draft.reduceMotion;
      check.onchange = () => edit('reduceMotion', check.checked);
      const label = el('span'); label.append(el('strong', 'Уменьшить движение'), el('small', 'Более спокойные переходы. Системная настройка учитывается всегда.'));
      motion.append(check, label); pane.append(motion);
      const preview = el('div', '', 'text-preview'); preview.append(el('span', 'Dikri', 'muted'), el('p', 'Хорошо, разберёмся по шагам.'));
      pane.append(preview);
      const sizeSelect = pane.querySelector('select');
      const sizePreview = () => preview.style.fontSize = { small: '13px', standard: '14px', large: '16px' }[draft.textSize];
      sizeSelect.addEventListener('change', sizePreview); sizePreview();
    } else if (id === 'usage') {
      const area = el('div', 'Загружаю статистику…', 'usage-area'); pane.append(area);
      rpc('usage').then(value => {
        if (pane.isConnected && viewVersion === version) renderUsage(area, value);
      }).catch(error => { if (pane.isConnected && viewVersion === version) area.replaceChildren(el('p', error.message, 'error')); });
    } else if (id === 'connection') connectionSettings(pane);
    else {
      // Reuse the same native permission controls as the rail shortcut.
      pane.append(extensionControls());
    }
    softMotion(pane, [{ opacity: .35, transform: 'translateY(3px)' }, { opacity: 1, transform: 'none' }], { duration: 170 });
  }
  for (const [id, title, glyph] of tabs) {
    const tab = btn(title, () => show(id), 'settings-row');
    tab.prepend(icon(glyph)); tab.id = 'settingsTab-' + id; tab.dataset.section = id;
    tab.setAttribute('role', 'tab'); tab.setAttribute('aria-controls', pane.id); navigation.append(tab);
  }
  navigation.onkeydown = event => {
    const list = [...navigation.children], at = list.indexOf(document.activeElement);
    let index = ['ArrowDown', 'ArrowRight'].includes(event.key) ? (at + 1) % list.length :
      ['ArrowUp', 'ArrowLeft'].includes(event.key) ? (at + list.length - 1) % list.length :
      event.key === 'Home' ? 0 : event.key === 'End' ? list.length - 1 : -1;
    if (index >= 0) { event.preventDefault(); show(list[index].dataset.section); list[index].focus(); }
  };
  shell.append(navigation, pane); modal('Настройки Dikri', shell, footer);
  $('#modal').classList.add('settings-dialog');
  const cleanup = () => {
    compact.removeEventListener('change', orientTabs); $('#modal').classList.remove('settings-dialog');
    $('#modal').removeEventListener('replacecontent', cleanup); $('#modal').removeEventListener('close', cleanup);
    applyPreferences();
  };
  $('#modal').addEventListener('replacecontent', cleanup);
  $('#modal').addEventListener('close', cleanup);
  show(tabs.some(tab => tab[0] === section) ? section : 'profile');
}

function extensionControls() {
  const list = el('div', '', 'plugin-list');
  for (const [key, title, description] of [
    ['web', 'Веб-страницы', 'Чтение страниц по ссылке. Каждый адрес требует подтверждения.'],
    ['images', 'Изображения', 'Создание картинок и выдача результата файлом.'],
    ['commands', 'Команды и приложения', 'Запуск команд и установленных программ по подтверждению, с правами твоей учётной записи Windows.']
  ]) {
    const card = el('label', '', 'plugin-option'), check = el('input');
    check.type = 'checkbox'; check.checked = S.options?.[key] ?? key !== 'web'; check.disabled = busy;
    check.setAttribute('aria-label', title); check.dataset.requiresIdle = '';
    const label = el('span'); label.append(el('strong', title), el('small', description));
    check.onchange = () => run(async () => {
      const previous = !check.checked; check.disabled = true;
      try { await updateAgentOptions({ [key]: check.checked }); }
      catch (error) { check.checked = previous; throw error; } finally { check.disabled = busy; }
    });
    card.append(check, label); list.append(card);
  }
  list.prepend(el('p', 'Доступные инструменты агента. Режим «Только чтение» дополнительно запрещает изменения и команды.'));
  return list;
}

function renderLocalUsage(area, value) {
  area.replaceChildren();
  const count = number => new Intl.NumberFormat('ru-RU').format(number);
  const data = value.local || { days: [] };
  const summary = el('div'), models = el('div');
  const period = settingsSelect('Период', [['today', 'Сегодня'], ['month', 'Последние 30 дней'], ['all', 'Всё время']], 'month', redraw);
  area.append(period, summary, models);
  function redraw() {
    const selected = period.querySelector('select').value;
    const cutoff = new Date(value.today + 'T12:00:00'); if (selected === 'month') cutoff.setDate(cutoff.getDate() - 29);
    const day = [cutoff.getFullYear(), String(cutoff.getMonth() + 1).padStart(2, '0'), String(cutoff.getDate()).padStart(2, '0')].join('-');
    const rows = (data.days || []).filter(row => selected === 'all' || row.day >= day);
    const sum = name => rows.reduce((total, row) => total + (row[name] || 0), 0);
    const reported = sum('reported'), requests = sum('requests');
    summary.replaceChildren(); models.replaceChildren();
    const metrics = el('div', '', 'usage-metrics');
    const cloud = rows.filter(row => !row.model.startsWith('local::')), local = rows.filter(row => row.model.startsWith('local::'));
    const metricsData = [['Обращения', count(requests)], ['Токены GigaChat', cloud.some(row => row.reported) ? count(cloud.reduce((sum, row) => sum + row.billedTokens, 0)) : '—']];
    if (local.length) metricsData.push(['Локальные токены', count(local.reduce((sum, row) => sum + row.billedTokens, 0))]);
    for (const [label, value] of metricsData) {
      const metric = el('div'); metric.append(el('small', label), el('strong', value)); metrics.append(metric);
    }
    summary.append(metrics);
    if (reported) summary.append(el('p', 'Вход: ' + count(sum('inputTokens')) + ' · Ответ: ' + count(sum('outputTokens')) + ' · Кэш: ' + count(sum('cachedTokens')), 'usage-breakdown'));
    if (requests > reported) summary.append(el('p', 'У ' + count(requests - reported) + ' ' + plural(requests - reported, ['обращения', 'обращений', 'обращений']) + ' нет данных о токенах. Сумма может быть неполной.', 'settings-note'));
    if (!requests) models.append(el('p', 'За этот период данных пока нет.', 'usage-empty'));
    else {
      const table = el('table', '', 'usage-table'), head = el('tr');
      for (const label of ['Модель', 'Обращения', 'Токены']) { const cell = el('th', label); cell.scope = 'col'; head.append(cell); }
      const thead = el('thead'); thead.append(head); table.append(thead);
      const body = el('tbody');
      for (const model of [...new Set(rows.map(row => row.model))]) {
        const group = rows.filter(row => row.model === model), row = el('tr');
        row.append(el('td', modelTitle(model)), el('td', count(group.reduce((sum, item) => sum + item.requests, 0))),
          el('td', group.some(item => item.reported) ? count(group.reduce((sum, item) => sum + item.billedTokens, 0)) : '—')); body.append(row);
      }
      table.append(body); models.append(table);
    }
  }
  redraw();
  if (data.warning) area.append(el('p', data.warning, 'error'));
  const since = data.since ? ' Учёт с ' + new Intl.DateTimeFormat('ru-RU').format(new Date(data.since)) + '.' : ' Учёт начнётся с первого обращения.';
  area.append(el('p', 'Только обращения с этого устройства, включая служебные запросы и шаги агента.' + since, 'settings-note'));
}
