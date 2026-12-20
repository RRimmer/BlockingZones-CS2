# BlockingZones-CS2

[![Boosty](https://img.shields.io/badge/Boosty-Support%20%2F%20%D0%9F%D0%BE%D0%B4%D0%B4%D0%B5%D1%80%D0%B6%D0%B0%D1%82%D1%8C-F15F2C?style=for-the-badge&logo=boosty&logoColor=white)](https://boosty.to/rimmerquinella)

<h3 align="center">Больше моих плагинов и более подробная информация на моем сайте</h3>
<h2 align="center"><a href="https://genesis-cs.space/menuconstructor/menumanager/plugins/">GENESIS-CS.SPACE</a></h2>
<a href="https://genesis-cs.space/menuconstructor/menumanager/plugins/">
  <img src="images/PMMPluginsMini.jpg" alt="PMM MenuManager — many plugins in one place">
</a>

![BlockingZones](preview.png)

[English](#english) · [Русский](#русский)

## English

Author: **Rimmer**. A CS2 / CounterStrikeSharp plugin inspired by BlockingZones 1.3 (CS:GO, Drumanid).
BlockingZones closes passages with props while the T and CT teams are below a configured player quota. Admins place the props in game, assign them to groups and save a layout for each map.

Version **0.4.0** requires .NET 10, CounterStrikeSharp 1.0.374+ (built against 1.0.377) and PanoramaMenuManager core 1.3.00+. The vote panel uses PMM’s `pmm:paint` capability. [PanoramaMenuManager](https://github.com/RRimmer/PanoramaMenuManagerCS2)

- Admins operate `!bz` and the placement preview with number keys 1–9 and 0. Players open `!open` or `/open` and click a row in a matching left-side Panorama panel. Each row shows its vote count.
- Props are created once and then only switched closed / open (`TurnOn`/`TurnOff` + `EnableCollision`/`DisableCollision`, or `"HideMode": "teleport"`); the state is applied on `round_start`, so it is visible during the freeze time.
- Eligible unlocked groups A–H close in order, one per round. Locked groups and ungrouped items stay closed until their quota is reached. Team sizes are counted at round end, optionally including bots.
- During warmup, items with a finite quota are open. Decorations with an infinite quota (∞) remain visible and solid throughout the map.
- Placement preview: a ghost follows the crosshair and lines up with the surface normal; 1 place, 2/3/4 rotate X/Y/Z, 5 reset, 0 cancel.
- Item settings: move (forward / back / left / right from the view, up / down, put back), rotation, visibility, quota, delete.
  Key 7 cycles movement steps (10, 45, 1 units) or rotation steps (45°, 10°, 1°). After placement, the item settings open by default. Change this with `Preview.OpenSettingsAfterPlace`.
- Use key 5 in `!bz` to edit all items or a quota group together. Admins can also hide finite-quota items through the end of the next round or map. Manual hiding takes priority over a player vote.
- One JSON per map (`maps/<map>.json`, `maps/workshop/<id>/<map>.json`), `config.jsonc` and `items.jsonc` with comments.
- “Create item” opens the model catalog. The supplied `items.jsonc` has 350 entries in 16 sections, including map-specific bombsite props. Names are localized in Russian and English.
- Notifications appear in chat and in the Panorama banner by default (`MessageMode = 3`).
- Ten optional map layouts are available in [templates/maps](templates/maps).
- `templates/de_mirage.json` — a ready de_mirage layout converted from a CS:GO config (not created automatically).

### AIM arenas

Open `!bz → 2` and choose **1** Court, **2** Cascade, **3** Offset, **4** Pulse, **5** Gallery or **6** Rift. Each arena is one solid prop with an infinite quota, symmetrical cover and two marked entry points. Cover blocks direct sight between the crosses.

In the preview, **2/3** change distance, **4** rotates by 90°, **5** resets, **1** places and **0** cancels. Placement prints the centre and both entry coordinates to the player console. Use your teleport plugin to reach them. Save with **6** in the main menu.

![AIM arenas](arena-views/arenas.png)

### Player voting

By default, four living T/CT players are required to open the vote. Each connected human, including spectators, can vote once and change their choice until a result passes. The threshold is 66% of eligible connected players, rounded up. With four eligible players, three must agree. Set `Open.CountBots` to include bots in both counts.

Players can open the entire map. When at least two groups have finite-quota items, they can also open a single group, closing the other finite-quota items. The result lasts until the map changes. Set `Open.Command` to an empty string to disable voting.

### Screenshots

| Main menu | Item settings | Auxiliary menu |
| --- | --- | --- |
| ![Main menu](screenshots/main-menu.png) | ![Item settings](screenshots/item-settings.png) | ![Auxiliary menu](screenshots/auxiliary-menu.png) |

### Repository layout

| Folder | What it is |
| --- | --- |
| `BlockingZones` | Plugin code. `Rounds.cs` and `StateOverrides.cs` determine which passages close. `OpenVote.cs` handles voting. `Menus.cs` and `AdminMenus.cs` implement the admin screens. |
| `BlockingZones/lang` | `ru.json`, `en.json` |
| `BlockingZones/models`, `BlockingZones/materials` | Arena sources for Workshop Tools |
| `BlockingZones/panorama` | Client files for the MultiAddonManager addon: `bz.xml`, `bz.css` |
| `tools` | `gen_layout.py` — generates the panorama files (`python3 tools/gen_layout.py`); `build-addon.cmd` — compiles them into your client addon |
| `MenuManagerApi` | Compile-time library (PMM core 1.3.00 API). Do not copy `MenuManagerApi.dll` next to this plugin |
| `configs` | Example `config.jsonc` and `items.jsonc` |
| `templates` | Ready map layouts to copy by hand |
| `screenshots` | In-game screenshots |

### Build

```
dotnet build BlockingZones.sln -c Release
```

or `BlockingZones\build.cmd` (log in `build.log`). Output: `BlockingZones/bin/Release/net10.0/` — `BlockingZones.dll` and `lang/`.

### Install

See [INSTALL.md](INSTALL.md).

Commands: `css_bz` / `!bz` (open / close the menu, `AdminFlag`), `css_bz_reload` (re-read `config.jsonc` and `items.jsonc`).

Admins need the PMM number-key binds:
`bind "1" "css_1; slot1"` … `bind "0" "css_0; slot10"`. If they are missing, `!bz` prints the line into the console.

### Author

**Rimmer**. Inspired by BlockingZones 1.3 (CS:GO, Drumanid).

License: GPL-3.0.

---

## Русский

Автор: **Rimmer**. Плагин для CS2 / CounterStrikeSharp, вдохновлён BlockingZones 1.3 (CS:GO, Drumanid).
BlockingZones закрывает проходы, пока в командах T и CT мало игроков. Админ расставляет предметы прямо в игре, задаёт им квоты и группы и сохраняет раскладку для каждой карты.

Для версии **0.4.0** нужны .NET 10, CounterStrikeSharp 1.0.374+ (собрано под 1.0.377) и PanoramaMenuManager core 1.3.00+. Для панели голосования нужен интерфейс PMM `pmm:paint`. [PanoramaMenuManager](https://github.com/RRimmer/PanoramaMenuManagerCS2)

- Админ управляет меню `!bz` и предпросмотром цифрами 1–9 и 0. Игроки открывают `!open` или `/open` и голосуют мышью. Панель находится слева, как `!bz`. Напротив каждого варианта виден счётчик голосов.
- Пропы создаются один раз и дальше только переключаются «закрыт / открыт» (`TurnOn`/`TurnOff` + `EnableCollision`/`DisableCollision` или `"HideMode": "teleport"`); состояние применяется на `round_start` — видно уже во время заморозки.
- Незаблокированные группы A–H с ненабранной квотой закрываются по очереди, по одной за раунд. Заблокированные группы и предметы без типа закрыты, пока не набрана квота. Игроки T и CT считаются в конце раунда, учёт ботов настраивается.
- В разминке предметы с конечной квотой открыты. Декорации с квотой ∞ видны и сохраняют коллизию на протяжении всей карты.
- Предпросмотр установки: призрак за прицелом, ориентация по нормали поверхности; 1 поставить, 2/3/4 поворот X/Y/Z, 5 сброс, 0 отмена.
- Настройки предмета: передвинуть (вперёд / назад / влево / вправо от взгляда, вверх / вниз, вернуть), поворот, видимость, квота, удаление.
  Клавиша 7 переключает шаг передвижения (10, 45, 1 юнит) или поворота (45°, 10°, 1°). После установки открываются настройки предмета. Это задаёт `Preview.OpenSettingsAfterPlace`.
- Пункт 5 в `!bz` позволяет редактировать все предметы сразу или выбрать группу по типу квоты. Админ может скрыть предметы с конечной квотой до конца следующего раунда или карты. Ручное скрытие имеет приоритет над голосованием.
- JSON на каждую карту (`maps/<map>.json`, `maps/workshop/<id>/<map>.json`), `config.jsonc` и `items.jsonc` с комментариями.
- Пункт «Создать предмет» открывает каталог. В комплектном `items.jsonc` 350 записей в 16 разделах, в том числе предметы для плентов разных карт. Названия доступны на русском и английском.
- По умолчанию уведомления появляются в чате и на баннере Panorama (`MessageMode = 3`).
- В [templates/maps](templates/maps) есть готовые раскладки для десяти карт.
- `templates/de_mirage.json` — готовая раскладка de_mirage, перенесённая из конфига CS:GO (сама не создаётся).

### AIM-арены

Откройте `!bz → 2` и выберите арену. **1** — Арена, **2** — Каскад, **3** — Смещение, **4** — Импульс, **5** — Галерея, **6** — Разлом. Каждая площадка занимает один предмет с квотой ∞. Укрытия симметричны и закрывают прямой обзор между крестиками.

В предпросмотре **2/3** меняют расстояние, **4** поворачивает на 90°, **5** сбрасывает настройки, **1** ставит арену, **0** отменяет установку. Координаты центра и двух входов автоматически появятся в консоли игрока после установки. Для перемещения используйте свой плагин телепортации. Сохраните предметы клавишей **6** в главном меню.

![Все арены](arena-views/arenas.png)

### Голосование игроков

По умолчанию для открытия меню нужны четыре живых игрока T/CT. Голосовать могут все подключённые игроки, включая наблюдателей. Каждый может изменить свой голос до подведения итога. Для победы нужны 66% голосов от числа учитываемых подключённых игроков с округлением вверх. При четырёх игроках нужны три голоса. `Open.CountBots` включает ботов в оба подсчёта.

Игроки могут открыть всю карту. Если предметы с конечной квотой есть хотя бы в двух группах, можно открыть одну группу. Тогда остальные предметы с конечной квотой закроются. Результат действует до смены карты. Чтобы отключить голосование, задай пустую строку в `Open.Command`.

### Скриншоты

| Главное меню | Настройки предмета | Дополнительное меню |
| --- | --- | --- |
| ![Главное меню](screenshots/main-menu.png) | ![Настройки предмета](screenshots/item-settings.png) | ![Дополнительное меню](screenshots/auxiliary-menu.png) |

### Состав репозитория

| Папка | Что это |
| --- | --- |
| `BlockingZones` | Исходники плагина. `Rounds.cs` и `StateOverrides.cs` определяют, какие проходы закрыты. `OpenVote.cs` отвечает за голосование, `Menus.cs` и `AdminMenus.cs` — за меню админа. |
| `BlockingZones/lang` | `ru.json`, `en.json` |
| `BlockingZones/models`, `BlockingZones/materials` | Исходники арен для Workshop Tools |
| `BlockingZones/panorama` | Клиентские файлы для аддона MultiAddonManager: `bz.xml`, `bz.css` |
| `tools` | `gen_layout.py` — генерирует файлы панорамы (`python3 tools/gen_layout.py`); `build-addon.cmd` — компилирует их в ваш клиентский аддон |
| `MenuManagerApi` | Библиотека только для сборки (API PMM core 1.3.00). `MenuManagerApi.dll` рядом с этим плагином не клади |
| `configs` | Пример `config.jsonc` и `items.jsonc` |
| `templates` | Готовые раскладки карт, копируются вручную |
| `screenshots` | Скриншоты из игры |

### Сборка

```
dotnet build BlockingZones.sln -c Release
```

или `BlockingZones\build.cmd` (лог в `build.log`). Результат: `BlockingZones/bin/Release/net10.0/` — `BlockingZones.dll` и `lang/`.

### Установка

См. [INSTALL.md](INSTALL.md).

Команды: `css_bz` / `!bz` (открыть / закрыть меню, `AdminFlag`), `css_bz_reload` (перечитать `config.jsonc` и `items.jsonc`).

Админам нужны бинды цифр PMM:
`bind "1" "css_1; slot1"` … `bind "0" "css_0; slot10"`. Если их нет, `!bz` печатает строку в консоль.

### Автор

**Rimmer**. Вдохновлён BlockingZones 1.3 (CS:GO, Drumanid).

Лицензия: GPL-3.0.
