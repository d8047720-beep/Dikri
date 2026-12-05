# Dikri interface directions

Twenty independent visual directions for the user's design selection. These are
separate concepts, not a change to the installed application. All concepts retain
the existing Dikri D+ symbol and Medeo Sans, use Russian UI copy, and show the same
sample presentation task so differences in layout and hierarchy are comparable.
All content is synthetic; there are no credentials, personal conversations or API calls.

| No. | Direction | Layout and emphasis |
| --- | --- | --- |
| 01 | Тихий графит | Quiet dark conversation and recent history |
| 02 | Светлый графит | A light framed work area and cool green accent |
| 03 | Хвоя | Refined evolution of Dikri's existing green identity |
| 04 | Север | Navy canvas with a compact navigation rail |
| 05 | Дымчатая лаванда | Soft lavender and an independent history shelf |
| 06 | Открытый стол | Light chat and a large paper-like result preview |
| 07 | Мастерская | History, conversation and generated results |
| 08 | Фокус | A single central conversation with floating navigation |
| 09 | Журнал | Reading-first conversation, history on the right |
| 10 | Вкладки | Horizontal task tabs instead of a wide history column |
| 11 | Сплит | Equal conversation and document preview |
| 12 | Острова | Independent rounded panels on a neutral desktop |
| 13 | Контур | Airy outlines and minimal filled surfaces |
| 14 | Точный инструмент | A task execution lane and compact work controls |
| 15 | Галерея результатов | Tangible file previews above the conversation |
| 16 | Моно | Monochrome palette and horizontal navigation |
| 17 | Тёплый металл | Warm graphite cabin and a bronze accent |
| 18 | Воздух | Open white space and restrained blue accents |
| 19 | Ателье | Light canvas-first workspace, assistant on the right |
| 20 | Dikri Studio | Branded dark studio, large result and compact agent pane |

## Design system

Each direction has six explicit palette values: background, panel, surface,
foreground, secondary text and accent. The color values, corner scale and
navigation width are defined alongside each direction in `gallery.js`. Medeo is
used for interface copy and headings; Consolas appears only in the technical
execution hint. Borders encode boundaries between working regions, not decorative
card grids. Rounded corners have separate scales for windows, fields and controls.

The exploration deliberately varies the spatial model (history left/right/top,
focus, two-pane workspaces and result-first studios), rather than making twenty
color presets of one layout. One primary visual idea is emphasized per direction.

## Open and export

Open `index.html` from this checkout, or run `python design/interface-options-2026-12-06/build.py`
from the repository root to create a self-contained offline gallery under
`outputs/Dikri-design-options-2026-12-06`. The standalone file embeds the bundled
Medeo font; the archive retains its unmodified OFL license. No third-party network
requests are needed.

Click a concept to inspect it, mark favorites, and compare them. In the large
prototype, the model picker, history collapse, activity disclosure, slide controls
and composer have demonstrative interactions. They do not execute agent tasks.
Keyboard arrows navigate variants; Escape closes the viewer. Reduced motion is respected.

The gallery also exposes deterministic capture routes:

- `?capture=1&variant=1` through `20`: a full desktop concept and its number.
- `?sheet=group&group=0` through `3`: four sheets with five concepts each.
- `?sheet=overview`: all twenty at a glance.

The generated previews are review artifacts in `outputs/`; production UI files are
unchanged. After a selection, the chosen layout, palette and controls can be
implemented and tested against real Dikri features.
