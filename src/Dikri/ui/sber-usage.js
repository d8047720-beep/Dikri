'use strict';

function renderUsage(area, value) {
  area.replaceChildren();
  const count = number => new Intl.NumberFormat('ru-RU').format(number);
  const heading = el('div', '', 'usage-heading'), refresh = btn('', loadBalance, 'usage-refresh');
  refresh.append(icon('refresh')); refresh.title = 'Обновить остаток'; refresh.setAttribute('aria-label', refresh.title);
  heading.append(el('h3', 'Остаток в Сбере'), refresh);
  const balances = el('div', '', 'cloud-balances');
  area.append(heading, balances);
  async function loadBalance() {
    refresh.disabled = true;
    balances.replaceChildren(el('p', S.key ? 'Получаю данные Сбера…' : 'Добавь подключение в настройках, чтобы увидеть остаток.', 'settings-note'));
    if (!S.key) return;
    try {
      const result = await rpc('balance'); if (!balances.isConnected) return;
      balances.replaceChildren();
      if (!result.available) balances.append(el('p', result.note, 'settings-note'));
      else if (!result.balances.length) balances.append(el('p', 'Сбер не вернул доступных пакетов.', 'settings-note'));
      else {
        const table = usageTable(['Модель', 'Осталось токенов']); table.classList.add('balance-table');
        for (const item of result.balances) {
          const row = el('tr', '', 'balance-row'); row.append(el('td', modelTitle(item.model)), el('td', count(item.remaining)));
          table.tBodies[0].append(row);
        }
        balances.append(table);
      }
      balances.append(el('small', 'Данные Сбера · ' + new Intl.DateTimeFormat('ru-RU', { hour: '2-digit', minute: '2-digit' }).format(new Date(result.checkedAt)), 'usage-updated'));
    } catch (error) { if (balances.isConnected) balances.replaceChildren(el('p', error.message || 'Не удалось получить остаток.', 'error')); }
    finally { refresh.disabled = !S.key; }
  }
  const consumption = el('section', '', 'sber-consumption');
  consumption.append(el('h3', 'Использовано в Сбере'));
  if (value.sber) {
    const report = value.sber;
    const metric = el('div', '', 'report-total'); metric.append(el('strong', count(report.used)), el('span', 'токенов по отчёту'));
    consumption.append(metric, el('p', report.fileName, 'report-filename'));
    const table = usageTable(['Модель / услуга', 'Использовано']);
    for (const model of report.models) { const row = el('tr'); row.append(el('td', modelTitle(model.model)), el('td', count(model.used))); table.tBodies[0].append(row); }
    consumption.append(table, el('p', 'Период и проекты определяются выбранным отчётом. Загружен ' + new Intl.DateTimeFormat('ru-RU').format(new Date(report.importedAt)) + '.', 'settings-note'));
  } else consumption.append(el('p', 'Studio → проект → Статистика использования → Скачать отчёт. Загрузи XLSX, чтобы видеть полный расход за выбранный период здесь.', 'settings-note'));
  const tools = el('div', '', 'usage-tools');
  tools.append(btn('Открыть Studio', () => rpc('external', { url: 'https://developers.sber.ru/studio/workspaces/my-space/get/gigachat-api' }), 'secondary'),
    btn(value.sber ? 'Заменить отчёт' : 'Загрузить отчёт', async () => {
      const draft = await rpc('importSberReport'); if (draft) reportImport(draft);
    }, 'secondary'));
  consumption.append(tools); area.append(consumption);
  const local = el('details', '', 'local-usage'); local.append(el('summary', 'Локальный учёт Dikri'));
  const localContent = el('div'); local.append(localContent); renderLocalUsage(localContent, value); area.append(local);
  loadBalance();
}
function usageTable(labels) {
  const table = el('table', '', 'usage-table'), head = el('thead'), row = el('tr');
  for (const text of labels) { const cell = el('th', text); cell.scope = 'col'; row.append(cell); }
  head.append(row); table.append(head, el('tbody')); return table;
}
function reportImport(draft) {
  const sheet = settingsSelect('Таблица', draft.sheets.map((s, i) => [String(i), s.name]), '0', showColumns);
  const columns = el('div', '', 'report-columns');
  function showColumns() {
    const source = draft.sheets[Number(sheet.querySelector('select').value)]; columns.replaceChildren();
    for (const [name, title, guessed, optional] of [
      ['tokens', 'Использованные токены', source.tokens, false], ['model', 'Модель или услуга', source.model, true],
      ['unit', 'Единица измерения', source.unit, true]
    ]) {
      const choices = [[ '-1', optional ? 'Не указан' : 'Выбери столбец' ], ...source.headers.map((h, i) => [String(i), h])];
      const field = settingsSelect(title, choices, String(guessed), () => {}); field.querySelector('select').dataset.column = name; columns.append(field);
    }
  }
  showColumns();
  const save = btn('Загрузить', async () => {
    const mapping = Object.fromEntries([...columns.querySelectorAll('select')].map(select => [select.dataset.column, Number(select.value)]));
    await rpc('commitSberReport', { id: draft.id, sheet: Number(sheet.querySelector('select').value), ...mapping });
    openSettings('usage');
  }, 'primary');
  const buttons = el('div', '', 'dialog-actions'); buttons.append(btn('Назад', () => openSettings('usage'), 'secondary'), save);
  modal('Отчёт Сбера', el('p', draft.name), el('p', 'Проверь столбцы из выгрузки Studio. Строки «Итого» пропускаются. Если есть разные единицы измерения, укажи их столбец.'), sheet, columns, buttons);
}
