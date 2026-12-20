using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using Microsoft.Extensions.Logging;

namespace BlockingZones;

// Files (all under counterstrikesharp/configs/plugins/BlockingZones):
//   config.jsonc                        plugin settings (JSON with comments)
//   items.jsonc                         models for "Create item" (JSON with comments)
//   maps/<map>.json                     items of a regular map
//   maps/workshop/<id>/<map>.json       items of a workshop map (like the CS:GO plugin: workshop/<id>/<map>.txt)
public partial class BlockingZonesPlugin
{
    private List<CatalogEntry> _catalog = new();          // all models (lookup, precache)
    private List<CatalogCategory> _categories = new();    // the same models by section (menu)

    // Every item of the current map, closed this round or not. "Save" writes all of them,
    // so items opened by the quota are not lost (the CS:GO plugin saved only the spawned entities).
    private readonly List<BzItem> _items = new();
    // Quota types (groups) of this map locked against the rotation: closed every round until the quota.
    private readonly HashSet<string> _typeLocks = new();
    private string _mapName = "";
    private string _workshopId = "";
    private string _mapFile = "";
    private bool _dirty;

    private string DataDir => Path.GetFullPath(Path.Combine(ModuleDirectory, "..", "..", "configs", "plugins", "BlockingZones"));
    private string ConfigPath => Path.Combine(DataDir, "config.jsonc");
    private string CatalogPath => Path.Combine(DataDir, "items.jsonc");
    private string MapsDir => Path.Combine(DataDir, "maps");

    // ---------------- config.jsonc ----------------

    private void LoadConfig()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            if (File.Exists(ConfigPath))
            {
                Cfg = JsonSerializer.Deserialize<BzConfig>(File.ReadAllText(ConfigPath), Json.Read) ?? new BzConfig();
                Cfg.Normalize();
            }
            else
            {
                Cfg = new BzConfig();
                Cfg.Normalize();
                File.WriteAllText(ConfigPath, Templates.Config(Cfg));
                Logger.LogInformation("Created {Path}", ConfigPath);
            }
        }
        catch (Exception e)
        {
            Logger.LogError("config.jsonc is broken ({Error}): defaults are used until it is fixed", e.Message);
            Cfg = new BzConfig();
            Cfg.Normalize();
        }
    }

    // Writes the values the menu can change (MessageMode, UsePlayers, Players) into config.jsonc.
    // Only the values are replaced, the admin's comments and layout stay. A missing file (or a key that
    // is not in it) is written anew from the commented template.
    internal void SaveConfig()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            if (File.Exists(ConfigPath))
            {
                string text = File.ReadAllText(ConfigPath);
                bool ok = Templates.PatchJsoncValue(ref text, "MessageMode", Cfg.MessageMode.ToString())
                          & Templates.PatchJsoncValue(ref text, "UsePlayers", Cfg.UsePlayers ? "true" : "false")
                          & Templates.PatchJsoncValue(ref text, "Players", Cfg.Players.ToString());
                if (ok)
                {
                    File.WriteAllText(ConfigPath, text);
                    return;
                }
                Logger.LogWarning("config.jsonc misses MessageMode/UsePlayers/Players: the file is rewritten from the template");
            }
            File.WriteAllText(ConfigPath, Templates.Config(Cfg));
        }
        catch (Exception e)
        {
            Logger.LogError("Cannot write {Path}: {Error}", ConfigPath, e.Message);
        }
    }

    // ---------------- items.jsonc ----------------

    private void LoadCatalog()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            if (!File.Exists(CatalogPath))
            {
                File.WriteAllText(CatalogPath, Templates.Items);
                Logger.LogInformation("Created {Path}", CatalogPath);
            }

            var root = JsonSerializer.Deserialize<List<JsonElement>>(File.ReadAllText(CatalogPath), Json.Read) ?? new();
            var cats = new List<CatalogCategory>();
            CatalogCategory? loose = null;
            foreach (var el in root)
            {
                if (el.ValueKind != JsonValueKind.Object) continue;
                if (TryProp(el, "Items", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    TryProp(el, "Category", out var catName);
                    var cat = new CatalogCategory { Names = ReadNames(catName) };
                    foreach (var it in list.EnumerateArray())
                        if (ReadEntry(it) is { } entry) cat.Items.Add(entry);
                    if (cat.Items.Count > 0) cats.Add(cat);
                }
                else if (ReadEntry(el) is { } entry)
                {
                    if (loose == null)
                    {
                        loose = new CatalogCategory();
                        cats.Add(loose);
                    }
                    loose.Items.Add(entry);
                }
            }
            _categories = cats;
            _catalog = cats.SelectMany(c => c.Items).ToList();
        }
        catch (Exception e)
        {
            Logger.LogError("items.jsonc is broken ({Error}): the model list is empty", e.Message);
            _catalog = new List<CatalogEntry>();
            _categories = new List<CatalogCategory>();
        }
    }

    private static CatalogEntry? ReadEntry(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        var raw = el.Deserialize<CatalogEntry>(Json.Read);
        if (raw == null || string.IsNullOrWhiteSpace(raw.Model)) return null;
        return new CatalogEntry { Model = raw.Model.Trim(), Names = ReadNames(raw.Name) };
    }

    private static bool TryProp(JsonElement el, string name, out JsonElement value)
    {
        foreach (var prop in el.EnumerateObject())
        {
            if (!prop.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            value = prop.Value;
            return true;
        }
        value = default;
        return false;
    }

    // "Name": "text" or { "ru": "...", "en": "..." }. Empty values are skipped.
    private static Dictionary<string, string> ReadNames(JsonElement name)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (name.ValueKind == JsonValueKind.String)
        {
            string s = name.GetString()?.Trim() ?? "";
            if (s.Length > 0) names[""] = s;
        }
        else if (name.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in name.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.String) continue;
                string s = prop.Value.GetString()?.Trim() ?? "";
                if (s.Length > 0) names[prop.Name.Trim()] = s;
            }
        }
        return names;
    }

    // Name in the player's language (the lang file of that language says which code it is: "lang.code"),
    // then English, then a plain string, then the first one, then the model file name.
    internal string CatalogName(CCSPlayerController? player, CatalogEntry entry) =>
        PickName(player, entry.Names) ?? ShortModelName(entry.Model);

    internal string CategoryName(CCSPlayerController? player, CatalogCategory cat) =>
        PickName(player, cat.Names) ?? T(player, "hud.create.other");

    private string? PickName(CCSPlayerController? player, Dictionary<string, string> names)
    {
        if (names.Count == 0) return null;
        string lang = T(player, "lang.code");
        if (names.TryGetValue(lang, out var s)) return s;
        if (names.TryGetValue("en", out s)) return s;
        if (names.TryGetValue("", out s)) return s;
        return names.Values.First();
    }

    internal string ModelName(CCSPlayerController? player, string model)
    {
        if (FindCourt(model) is { } court) return T(player, court.Label);
        var entry = _catalog.FirstOrDefault(c => c.Model.Equals(model, StringComparison.OrdinalIgnoreCase));
        return entry != null ? CatalogName(player, entry) : ShortModelName(model);
    }

    private static string ShortModelName(string model)
    {
        string name = Path.GetFileNameWithoutExtension(model.Replace('\\', '/'));
        return string.IsNullOrEmpty(name) ? model : name;
    }

    // ---------------- maps/<map>.json ----------------

    private void LoadMap(string mapName)
    {
        _items.Clear();
        _typeLocks.Clear();
        ResetRoundState();
        _dirty = false;
        _mapName = mapName ?? "";
        _workshopId = FindWorkshopId(_mapName) ?? "";
        _mapFile = MapFilePath(_mapName, _workshopId);

        string path = _mapFile;
        // A workshop map that was first saved without its id: use the plain file until the next save.
        if (!File.Exists(path) && _workshopId != "")
        {
            string plain = MapFilePath(_mapName, "");
            if (File.Exists(plain)) path = plain;
        }

        if (File.Exists(path))
        {
            try
            {
                var (items, locks) = ReadMap(File.ReadAllText(path));
                foreach (var it in items)
                {
                    it.Normalize();
                    if (it.Model != "") _items.Add(it);
                }
                if (locks != null)
                {
                    foreach (var (type, locked) in locks)
                    {
                        string t = QuotaTypes.Normalize(type);
                        if (locked && t != "") _typeLocks.Add(t);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.LogError("{Path} is broken ({Error}): no items on this map", path, e.Message);
            }
        }

        Logger.LogInformation("Map {Map}{Ws}: {Count} items, locked groups: {Locks} ({File})", _mapName,
            _workshopId == "" ? "" : $" (workshop {_workshopId})", _items.Count,
            _typeLocks.Count == 0 ? "-" : string.Join(",", _typeLocks.OrderBy(t => t)), path);
    }

    // { "Map", "WorkshopId", "TypeLocks", "Items": [...] } or just [...] (hand-written files).
    // Files of 0.1.x have no QuotaType / TypeLocks: no type, nothing locked.
    private static (List<BzItem> Items, Dictionary<string, bool>? Locks) ReadMap(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });

        if (doc.RootElement.ValueKind == JsonValueKind.Array)
            return (doc.RootElement.Deserialize<List<BzItem>>(Json.Read) ?? new(), null);

        var file = doc.RootElement.Deserialize<MapFile>(Json.Read);
        return (file?.Items ?? new(), file?.TypeLocks);
    }

    private static List<BzItem> ReadItems(string json) => ReadMap(json).Items;

    // Writes every item of the map. Returns the number written or -1 on error.
    internal int SaveMap()
    {
        try
        {
            var file = new MapFile
            {
                Map = _mapName,
                WorkshopId = _workshopId,
                TypeLocks = _typeLocks.Count == 0 ? null : _typeLocks.OrderBy(t => t).ToDictionary(t => t, _ => true),
                Items = _items.Select(i => new BzItem
                {
                    Model = i.Model,
                    Pos = i.Pos.Select(Round).ToArray(),
                    Ang = i.Ang.Select(Round).ToArray(),
                    Alpha = i.Alpha,
                    Quota = i.Quota,
                    QuotaType = i.QuotaType,
                    QuotaInfinite = i.QuotaInfinite
                }).ToList()
            };

            Directory.CreateDirectory(Path.GetDirectoryName(_mapFile)!);
            File.WriteAllText(_mapFile, JsonSerializer.Serialize(file, Json.Write));
            _dirty = false;
            return file.Items.Count;
        }
        catch (Exception e)
        {
            Logger.LogError("Cannot write {Path}: {Error}", _mapFile, e.Message);
            return -1;
        }
    }

    private static float Round(float v) => MathF.Round(v, 2);

    internal string MapFileShort => Path.GetRelativePath(DataDir, _mapFile).Replace('\\', '/');

    private string MapFilePath(string map, string workshopId)
    {
        string file = SafeFileName(LastPart(map)) + ".json";
        return workshopId == ""
            ? Path.Combine(MapsDir, file)
            : Path.Combine(MapsDir, "workshop", SafeFileName(workshopId), file);
    }

    private static string LastPart(string map)
    {
        string[] parts = map.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "unknown" : parts[^1];
    }

    private static string SafeFileName(string name)
    {
        char[] bad = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => bad.Contains(c) ? '_' : c).ToArray();
        string s = new string(chars).Trim();
        return s == "" ? "unknown" : s;
    }

    // ---------------- Workshop ----------------
    // CS2 has no GetCurrentWorkshopMap(). Server.MapName of a workshop map is the vpk name (awp_lego_2),
    // the id is the folder the vpk sits in: …/steamapps/workshop/content/730/<id>/<map>.vpk.
    // A Source 1 style name "workshop/<id>/<map>" is understood as well.
    private string? FindWorkshopId(string map)
    {
        try
        {
            string[] parts = map.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3 && parts[0].Equals("workshop", StringComparison.OrdinalIgnoreCase))
                return parts[1];

            string name = LastPart(map);
            foreach (string dir in WorkshopDirs())
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string sub in Directory.EnumerateDirectories(dir))
                {
                    if (File.Exists(Path.Combine(sub, name + ".vpk")))
                        return Path.GetFileName(sub);
                }
            }
        }
        catch (Exception e)
        {
            Logger.LogDebug("Workshop lookup failed: {Error}", e.Message);
        }
        return null;
    }

    private IEnumerable<string> WorkshopDirs()
    {
        string game = Server.GameDirectory; // …/game
        yield return Path.Combine(game, "bin", "linuxsteamrt64", "steamapps", "workshop", "content", "730");
        yield return Path.Combine(game, "bin", "win64", "steamapps", "workshop", "content", "730");
        yield return Path.GetFullPath(Path.Combine(game, "..", "steamapps", "workshop", "content", "730"));
        foreach (string d in Cfg.WorkshopContentDirs)
            if (!string.IsNullOrWhiteSpace(d)) yield return d;
    }

    // ---------------- Precache ----------------
    // prop_dynamic needs the model in the precache list of the map: every model of items.jsonc and of all map files.
    private void OnPrecache(ResourceManifest manifest)
    {
        var models = new HashSet<string>(Courts.Select(c => c.Model), StringComparer.OrdinalIgnoreCase);
        foreach (var c in _catalog) models.Add(c.Model);

        try
        {
            if (Directory.Exists(MapsDir))
            {
                foreach (string file in Directory.EnumerateFiles(MapsDir, "*.json", SearchOption.AllDirectories))
                {
                    try
                    {
                        foreach (var it in ReadItems(File.ReadAllText(file)))
                            if (!string.IsNullOrWhiteSpace(it.Model)) models.Add(it.Model);
                    }
                    catch
                    {
                        // a broken file is reported when its map loads
                    }
                }
            }
        }
        catch (Exception e)
        {
            Logger.LogWarning("Precache scan of {Dir} failed: {Error}", MapsDir, e.Message);
        }

        foreach (string m in models) manifest.AddResource(m);
        Logger.LogInformation("Precached {Count} models", models.Count);
    }
}
