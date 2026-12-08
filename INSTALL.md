# BlockingZones 0.3.0 — install

## EN

### What you need

- CounterStrikeSharp 1.0.374+ (built against 1.0.377)
- PanoramaMenuManager (MenuManagerCore) **1.3.00+** and the matching `shared/MenuManagerApi`. Voting uses the `pmm:paint` capability.
- A client addon for MultiAddonManager (the one that already carries the PMM panorama) and CS2 Workshop Tools to compile it

### Server

Build `BlockingZones.sln` in Release mode. Under `game/csgo/`, install the following files from the build output and the repository’s `configs/` folder:

- `addons/counterstrikesharp/plugins/BlockingZones/BlockingZones.dll` and `lang/`
- `addons/counterstrikesharp/configs/plugins/BlockingZones/config.jsonc`, `items.jsonc` (do not overwrite your own)

`MenuManagerApi.dll` is not put into the plugin folder — only into `shared/`. Change the map after the install (models are precached on map load).

### Client addon

Run `tools/build-addon.cmd`: it asks for the addon name, copies `BlockingZones/panorama` into it and compiles `bz.xml` and `bz.css`.
Update the addon in the Workshop; players reconnect. Without the addon a player just sees no panel — the plugin still works.

### Map layouts

The plugin writes `configs/plugins/BlockingZones/maps/<map>.json` (workshop maps: `maps/workshop/<id>/<map>.json`) when you press "Save items".
To start with an example, copy the file for your map from `templates/maps/` into that directory. The older CS:GO conversion for Mirage is also available as `templates/de_mirage.json`. Both Mirage layouts use the destination name `maps/de_mirage.json`, so choose one.

## RU

### Что нужно

- CounterStrikeSharp 1.0.374+ (собрано под 1.0.377)
- PanoramaMenuManager (MenuManagerCore) **1.3.00+** и `shared/MenuManagerApi` той же версии. Для голосования нужен интерфейс `pmm:paint`.
- Клиентский аддон MultiAddonManager (тот, где уже лежит панорама PMM) и CS2 Workshop Tools для его сборки

### Сервер

Собери `BlockingZones.sln` в режиме Release. Внутри `game/csgo/` размести следующие файлы из результата сборки и папки `configs/` репозитория:

- `addons/counterstrikesharp/plugins/BlockingZones/BlockingZones.dll` и `lang/`
- `addons/counterstrikesharp/configs/plugins/BlockingZones/config.jsonc`, `items.jsonc` (свои не перезаписывай)

`MenuManagerApi.dll` в папку плагина не кладётся — только в `shared/`. После установки смени карту (модели прекэшируются при загрузке карты).

### Клиентский аддон

Запусти `tools/build-addon.cmd`: спросит имя аддона, скопирует в него `BlockingZones/panorama` и скомпилирует `bz.xml` и `bz.css`.
Обнови аддон в Workshop, игроки перезаходят. Без аддона игрок просто не видит панель — плагин работает.

### Раскладки карт

Плагин пишет `configs/plugins/BlockingZones/maps/<map>.json` (workshop-карты: `maps/workshop/<id>/<map>.json`) по пункту «Сохранить предметы».
Чтобы начать с готовой раскладки, скопируй файл своей карты из `templates/maps/` в эту папку. Для Mirage также доступна раскладка из CS:GO в `templates/de_mirage.json`. Обе раскладки Mirage используют имя `maps/de_mirage.json`, поэтому выбери одну.
