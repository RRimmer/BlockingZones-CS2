# BlockingZones 0.4.0 — install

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

Run `tools/build-addon.cmd` with CS2 Workshop Tools installed. Select your addon to compile the Panorama panel and all six models. Publish the addon update, mount it on the server and update the DLL and both language files. Restart the server and reconnect after Workshop finishes downloading. Keep your configs and saved layouts.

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

Запустите `tools/build-addon.cmd` с установленными CS2 Workshop Tools. Выберите аддон для сборки панели Panorama и всех шести моделей. Опубликуйте обновление аддона, подключите его на сервере и обновите DLL и оба языковых файла. Дождитесь загрузки из Workshop, перезапустите сервер и переподключитесь. Сохраните свои конфиги и раскладки карт.

### Раскладки карт

Плагин пишет `configs/plugins/BlockingZones/maps/<map>.json` (workshop-карты: `maps/workshop/<id>/<map>.json`) по пункту «Сохранить предметы».
Чтобы начать с готовой раскладки, скопируй файл своей карты из `templates/maps/` в эту папку. Для Mirage также доступна раскладка из CS:GO в `templates/de_mirage.json`. Обе раскладки Mirage используют имя `maps/de_mirage.json`, поэтому выбери одну.
