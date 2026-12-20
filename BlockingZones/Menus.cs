using CounterStrikeSharp.API.Core;

namespace BlockingZones;

// Menus of the "bz" panorama, driven only by the number keys 1-9, 0 (PMM IMenuApi.NumberKeyPressed).
// 8 = back (or previous page), 9 = next page where there is one, 0 = close. Aim-based actions read the
// crosshair at the moment of the key press; nothing captures the mouse, so the player aims freely.
// Feedback goes into the status line of the panel, not into chat.
public partial class BlockingZonesPlugin
{
    private enum Screen
    {
        Main, Maps, Categories, Create, Settings, Move, Rotate, Alpha, Quota, QuotaType, Aux,
        AllItems, BulkTypes, BulkSettings, BulkMove, BulkRotate, BulkAlpha, BulkQuota, BulkQuotaType,
        HideAll, Confirm
    }

    private enum ConfirmKind { DeleteAimed, DeleteFromSettings, DeleteAll, DeleteBulk, ResetBulkAngles, ResetHide }

    private sealed class View
    {
        public Screen Screen;
        public int Page;
        public string Status = "";
        public int StatusKind; // 0 hint, 1 ok, 2 error
        public int[] Keys = Array.Empty<int>(); // keys of the rows on screen, for the press highlight
        public int MoveStepIndex;               // index into Cfg.MoveSteps (key 7 on the Move screen)
        public int RotateStepIndex;             // index into Cfg.RotateSteps (key 7 on the Rotate screen)
        public float[]? MoveOrigin;             // position when the Move screen was opened (key 9 = undo)
        public int Category;                    // section shown on the Create screen (index into _categories)
        public int CategoryPage;                // page of the section list to return to (key 8)
        public string BulkType = "*";
        public int BulkPage;
        public Dictionary<BzItem, float[]> BulkPosOrigin = new();
        public ConfirmKind ConfirmKind;
        public BzItem? ConfirmItem;
        public List<BzItem>? ConfirmItems;
        public Screen ConfirmReturn;
        public string HideType = "?";
        public bool HideChooseMode = true;
    }

    private readonly View?[] _views = new View?[64];
    private readonly Dictionary<int, BzItem> _editTarget = new();

    private static readonly int[] AlphaPresets = { 255, 204, 153, 102, 51, 0 };
    private static readonly int[] QuotaPage0 = { 4, 8, 10, 16, 32 };          // keys 3..7
    private static readonly int[] QuotaPage1 = { 5, 12, 14, 18, 20, 24, 64 };     // keys 1..7, key 9 = ∞
    private const int QuotaMin = 4;
    private const int QuotaMax = 64;
    private const int ModelsPerPage = 7;

    // ---------------- open / close ----------------

    private void OpenView(CCSPlayerController player, Screen screen, int page = 0, string status = "", int kind = 0)
    {
        if (player.Slot is < 0 or >= 64) return;
        var v = _views[player.Slot] ??= new View();
        v.Screen = screen;
        v.Page = page;
        v.Status = status;
        v.StatusKind = kind;
        Render(player);
    }

    private void CloseView(CCSPlayerController player)
    {
        if (player.Slot is < 0 or >= 64) return;
        _views[player.Slot] = null;
        _editTarget.Remove(player.Slot);
        ShowRoot(player, RootMenu, false);
    }

    private bool IsViewOpen(CCSPlayerController player) => player.Slot is >= 0 and < 64 && _views[player.Slot] != null;

    private void Status(CCSPlayerController player, string text, int kind)
    {
        var v = _views[player.Slot];
        if (v == null) return;
        v.Status = text;
        v.StatusKind = kind;
    }

    // ---------------- keys ----------------

    private void OnNumberKey(CCSPlayerController player, int digit)
    {
        if (player is not { IsValid: true, IsBot: false } || player.Slot is < 0 or >= 64) return;

        if (_previews.ContainsKey(player.Slot))
        {
            PreviewKey(player, digit);
            return;
        }

        var v = _views[player.Slot];
        if (v == null) return;

        // A PMM menu opened over ours takes the keys: ours steps aside.
        try
        {
            if (_menu != null && _menu.HasOpenedMenu(player))
            {
                CloseView(player);
                return;
            }
        }
        catch
        {
            // older core: ignore
        }

        if (!IsAdmin(player))
        {
            CloseView(player);
            return;
        }

        if (digit == 0)
        {
            CloseView(player);
            return;
        }

        var before = v.Screen;
        int beforePage = v.Page;
        v.Status = "";
        v.StatusKind = 0;

        switch (v.Screen)
        {
            case Screen.Main: KeyMain(player, digit); break;
            case Screen.Maps: KeyMaps(player, digit); break;
            case Screen.Categories: KeyCategories(player, v, digit); break;
            case Screen.Create: KeyCreate(player, v, digit); break;
            case Screen.Settings: KeySettings(player, digit); break;
            case Screen.Move or Screen.BulkMove: KeyMove(player, v, digit); break;
            case Screen.Rotate or Screen.BulkRotate: KeyRotate(player, v, digit); break;
            case Screen.Alpha or Screen.BulkAlpha: KeyAlpha(player, v, digit); break;
            case Screen.Quota or Screen.BulkQuota: KeyQuota(player, v, digit); break;
            case Screen.QuotaType: KeyQuotaType(player, v, digit); break;
            case Screen.Aux: KeyAux(player, digit); break;
            case Screen.AllItems: KeyAllItems(player, v, digit); break;
            case Screen.BulkTypes: KeyBulkTypes(player, v, digit); break;
            case Screen.BulkSettings: KeyBulkSettings(player, v, digit); break;
            case Screen.BulkQuotaType: KeyBulkQuotaType(player, v, digit); break;
            case Screen.HideAll: KeyHideAll(player, v, digit); break;
            case Screen.Confirm: KeyConfirm(player, v, digit); break;
        }

        // Still on the same screen: redraw and light up the pressed row.
        var now = _views[player.Slot];
        if (now == null || _previews.ContainsKey(player.Slot)) return;
        Render(player);
        if (now.Screen == before && now.Page == beforePage)
        {
            int row = Array.IndexOf(now.Keys, digit);
            if (row >= 0) FlashRow(player, row);
        }
    }

    // ---------------- render ----------------

    private void Render(CCSPlayerController player)
    {
        var v = _views[player.Slot];
        if (v == null) return;

        var m = v.Screen switch
        {
            Screen.Main => ModelMain(player),
            Screen.Maps => ModelMaps(player),
            Screen.Categories => ModelCategories(player, v),
            Screen.Create => ModelCreate(player, v),
            Screen.Settings => ModelSettings(player),
            Screen.Move or Screen.BulkMove => ModelMove(player, v),
            Screen.Rotate or Screen.BulkRotate => ModelRotate(player, v),
            Screen.Alpha or Screen.BulkAlpha => ModelAlpha(player, v),
            Screen.Quota or Screen.BulkQuota => ModelQuota(player, v),
            Screen.QuotaType => ModelQuotaType(player, v),
            Screen.Aux => ModelAux(player),
            Screen.AllItems => ModelAllItems(player),
            Screen.BulkTypes => ModelBulkTypes(player, v),
            Screen.BulkSettings => ModelBulkSettings(player, v),
            Screen.BulkQuotaType => ModelBulkQuotaType(player, v),
            Screen.HideAll => ModelHideAll(player, v),
            Screen.Confirm => ModelConfirm(player, v),
            _ => null
        };
        if (m == null) return; // the model switched the screen and rendered already

        if (v.Status != "")
        {
            m.Status = v.Status;
            m.StatusKind = v.StatusKind;
        }
        m.Close = T(player, "hud.close");
        v.Keys = m.Rows.Select(r => r.Key).ToArray();
        DrawMenu(player, m);
    }

    private static MenuRow Row(int key, string text, string note = "", NoteStyle style = NoteStyle.Plain,
        bool selected = false, bool danger = false, bool accent = false, int bar = -1) =>
        new() { Key = key, Text = text, Note = note, Style = style, Selected = selected, Danger = danger, Accent = accent, Bar = bar };

    // ---------------- 1. main ----------------

    private MenuModel ModelMain(CCSPlayerController p)
    {
        var m = new MenuModel
        {
            Title = T(p, "hud.main.title"),
            Sub = T(p, _lastRotation == "" ? "hud.main.sub" : "hud.main.sub_rot", ("MAP", _mapName), ("COUNT", _items.Count),
                ("PLAYERS", CountTeamPlayers()), ("GROUP", _lastRotation == "" ? "" : GroupName(p, _lastRotation))),
            Status = T(p, "hud.main.hint")
        };
        string aim = T(p, "hud.tag.aim");
        m.Rows.Add(Row(1, T(p, "hud.main.create")));
        m.Rows.Add(Row(2, T(p, "hud.main.maps")));
        m.Rows.Add(Row(3, T(p, "hud.main.delete"), aim, NoteStyle.Chip));
        m.Rows.Add(Row(4, T(p, "hud.main.settings"), aim, NoteStyle.Chip));
        m.Rows.Add(Row(5, T(p, "hud.main.all")));
        m.Rows.Add(_dirty
            ? Row(6, T(p, "hud.main.save"), "● " + T(p, "hud.main.unsaved"), NoteStyle.Warn)
            : Row(6, T(p, "hud.main.save"), _items.Count.ToString()));
        m.Rows.Add(Row(7, T(p, "hud.main.aux")));
        return m;
    }

    private void KeyMain(CCSPlayerController p, int d)
    {
        switch (d)
        {
            case 1:
                if (_catalog.Count == 0) Status(p, T(p, "msg.catalog_empty"), 2);
                else OpenCreate(p);
                break;
            case 2: OpenView(p, Screen.Maps); break;
            case 3: DeleteAimed(p); break;
            case 4: OpenSettingsByAim(p); break;
            case 5: OpenView(p, Screen.AllItems); break;
            case 6: SaveItems(p); break;
            case 7: OpenView(p, Screen.Aux); break;
        }
    }

    // ---------------- create: sections -> models ----------------

    // One section (or the old flat items.jsonc): straight to the models.
    private bool UseCategories => _categories.Count > 1;

    private static int Pages(int count) => Math.Max(1, (count + ModelsPerPage - 1) / ModelsPerPage);

    private void OpenCreate(CCSPlayerController p)
    {
        var v = _views[p.Slot] ??= new View();
        v.Category = 0;
        v.CategoryPage = 0;
        OpenView(p, UseCategories ? Screen.Categories : Screen.Create);
    }

    private MenuModel ModelCategories(CCSPlayerController p, View v)
    {
        int pages = Pages(_categories.Count);
        v.Page = Math.Clamp(v.Page, 0, pages - 1);
        var m = new MenuModel
        {
            Title = T(p, "hud.cats.title"),
            Sub = T(p, "hud.cats.sub", ("COUNT", _categories.Count), ("MODELS", _catalog.Count)),
            Status = T(p, "hud.cats.hint"),
            Back = T(p, "hud.back")
        };
        int start = v.Page * ModelsPerPage;
        for (int i = 0; i < ModelsPerPage && start + i < _categories.Count; i++)
        {
            var cat = _categories[start + i];
            m.Rows.Add(Row(i + 1, CategoryName(p, cat), cat.Items.Count.ToString()));
        }
        if (v.Page < pages - 1) m.Rows.Add(Row(9, T(p, "hud.more"), accent: true));
        return m;
    }

    private void KeyCategories(CCSPlayerController p, View v, int d)
    {
        int pages = Pages(_categories.Count);
        if (d == 8)
        {
            if (v.Page > 0) v.Page--;
            else OpenView(p, Screen.Main);
            return;
        }
        if (d == 9)
        {
            if (v.Page < pages - 1) v.Page++;
            return;
        }
        int index = v.Page * ModelsPerPage + d - 1;
        if (d is >= 1 and <= ModelsPerPage && index < _categories.Count)
        {
            v.CategoryPage = v.Page;
            v.Category = index;
            OpenView(p, Screen.Create);
        }
    }

    private CatalogCategory? CurrentCategory(View v) =>
        v.Category >= 0 && v.Category < _categories.Count ? _categories[v.Category] : null;

    private MenuModel? ModelCreate(CCSPlayerController p, View v)
    {
        var cat = CurrentCategory(v);
        if (cat == null)
        {
            // items.jsonc was reloaded and the section is gone
            if (_catalog.Count == 0) OpenView(p, Screen.Main, 0, T(p, "msg.catalog_empty"), 2);
            else OpenCreate(p);
            return null;
        }
        var list = cat.Items;
        int pages = Pages(list.Count);
        v.Page = Math.Clamp(v.Page, 0, pages - 1);
        var m = new MenuModel
        {
            Title = UseCategories ? CategoryName(p, cat) : T(p, "hud.create.title"),
            Sub = T(p, "hud.create.sub", ("PAGE", v.Page + 1), ("PAGES", pages), ("COUNT", list.Count)),
            Status = T(p, "hud.create.hint"),
            Back = T(p, "hud.back")
        };
        int start = v.Page * ModelsPerPage;
        for (int i = 0; i < ModelsPerPage && start + i < list.Count; i++)
            m.Rows.Add(Row(i + 1, CatalogName(p, list[start + i])));
        if (v.Page < pages - 1) m.Rows.Add(Row(9, T(p, "hud.more"), accent: true));
        return m;
    }

    private void KeyCreate(CCSPlayerController p, View v, int d)
    {
        var cat = CurrentCategory(v);
        if (cat == null)
        {
            OpenView(p, Screen.Main);
            return;
        }
        var list = cat.Items;
        if (d == 8)
        {
            if (v.Page > 0) v.Page--;
            else if (UseCategories) OpenView(p, Screen.Categories, v.CategoryPage);
            else OpenView(p, Screen.Main);
            return;
        }
        if (d == 9)
        {
            if (v.Page < Pages(list.Count) - 1) v.Page++;
            return;
        }
        int index = v.Page * ModelsPerPage + d - 1;
        if (d is >= 1 and <= ModelsPerPage && index < list.Count)
            StartPreview(p, list[index]);
    }

    // ---------------- 2. delete (aim) ----------------

    private void DeleteAimed(CCSPlayerController p)
    {
        var it = AimedItem(p, out string reason);
        if (it == null)
        {
            Status(p, T(p, reason), 2);
            return;
        }
        var v = _views[p.Slot]!;
        v.ConfirmKind = ConfirmKind.DeleteAimed;
        v.ConfirmItem = it;
        v.ConfirmReturn = Screen.Main;
        OpenView(p, Screen.Confirm);
    }

    private void RemoveItem(BzItem it)
    {
        KillItem(it);
        _items.Remove(it);
        OnVoteItemsChanged();
        foreach (int slot in _editTarget.Where(kv => kv.Value == it).Select(kv => kv.Key).ToList())
            _editTarget.Remove(slot);
        _dirty = true;
    }

    // ---------------- 3. settings (aim) ----------------

    private void OpenSettingsByAim(CCSPlayerController p)
    {
        var it = AimedItem(p, out string reason);
        if (it == null)
        {
            Status(p, T(p, reason), 2);
            return;
        }
        _editTarget[p.Slot] = it;
        OpenView(p, Screen.Settings);
    }

    // The item chosen by aim stays selected through the settings screens.
    private BzItem? EditTarget(CCSPlayerController p)
    {
        if (_editTarget.TryGetValue(p.Slot, out var it) && _items.Contains(it)) return it;
        _editTarget.Remove(p.Slot);
        OpenView(p, Screen.Main, 0, T(p, "msg.target_lost"), 2);
        return null;
    }

    private (string, string, string) Card(CCSPlayerController p, BzItem it) =>
        ("#" + (_items.IndexOf(it) + 1), ModelName(p, it.Model),
            T(p, "hud.card.info", ("STATE", T(p, it.Entity is { IsValid: true } && it.Closed ? "state.spawned" : "state.hidden")),
                ("QUOTA", it.QuotaInfinite ? "∞" : it.Quota.ToString()), ("TYPE", it.QuotaType == "" ? "—" : it.QuotaType), ("PERCENT", Percent(it.Alpha))));

    private string ItemLine(CCSPlayerController p, BzItem it) => "#" + (_items.IndexOf(it) + 1) + " " + ModelName(p, it.Model);
    private static int Percent(int alpha) => (int)Math.Round(alpha * 100 / 255.0);
    private static string Position(BzItem it) => $"{Fmt(it.Pos[0])} · {Fmt(it.Pos[1])} · {Fmt(it.Pos[2])}";
    private static string Angles(BzItem it) => $"X {Fmt(it.Ang[0])}° · Y {Fmt(it.Ang[1])}° · Z {Fmt(it.Ang[2])}°";

    private MenuModel? ModelSettings(CCSPlayerController p)
    {
        var it = EditTarget(p);
        if (it == null) return null;
        var m = new MenuModel
        {
            Title = T(p, "hud.settings.title"),
            Sub = _mapName,
            Card = Card(p, it),
            Status = T(p, "hud.settings.hint"),
            Back = T(p, "hud.back")
        };
        m.Rows.Add(Row(1, T(p, "hud.settings.move"), Position(it)));
        m.Rows.Add(Row(2, T(p, "hud.settings.rotate"), Angles(it)));
        m.Rows.Add(Row(3, T(p, "hud.settings.alpha"), Percent(it.Alpha) + "%", bar: (int)Math.Round(it.Alpha / 25.5)));
        m.Rows.Add(Row(4, T(p, "hud.settings.quota"), it.QuotaInfinite ? "∞" : it.Quota.ToString(), NoteStyle.Value));
        m.Rows.Add(Row(5, T(p, "hud.settings.qtype"), TypeNote(p, it), NoteStyle.Value));
        m.Rows.Add(Row(6, T(p, "hud.settings.reselect"), T(p, "hud.tag.aim"), NoteStyle.Chip));
        m.Rows.Add(Row(7, T(p, "hud.settings.delete"), danger: true));
        return m;
    }

    private void KeySettings(CCSPlayerController p, int d)
    {
        switch (d)
        {
            case 1:
                var target = EditTarget(p);
                if (target == null) return;
                var view = _views[p.Slot]!;
                view.MoveOrigin = (float[])target.Pos.Clone();
                view.MoveStepIndex = 0;
                OpenView(p, Screen.Move);
                break;
            case 2:
                if (EditTarget(p) == null) return;
                _views[p.Slot]!.RotateStepIndex = 0;
                OpenView(p, Screen.Rotate);
                break;
            case 3: if (EditTarget(p) != null) OpenView(p, Screen.Alpha); break;
            case 4: if (EditTarget(p) != null) OpenView(p, Screen.Quota); break;
            case 5:
                if (EditTarget(p) != null) OpenView(p, Screen.QuotaType);
                break;
            case 6: OpenSettingsByAim(p); break;
            case 7:
                var it = EditTarget(p);
                if (it == null) return;
                var confirmView = _views[p.Slot]!;
                confirmView.ConfirmKind = ConfirmKind.DeleteFromSettings;
                confirmView.ConfirmItem = it;
                confirmView.ConfirmReturn = Screen.Settings;
                OpenView(p, Screen.Confirm);
                break;
            case 8: OpenView(p, Screen.Main); break;
        }
    }

    // ---------------- move ----------------
    // Directions are relative to where the admin looks, snapped to the nearest world axis, so every press
    // moves the item exactly one step (Cfg.MoveSteps; Hammer units: 1 ≈ 1 inch ≈ 2.54 cm, a player is 72 tall).

    private float MoveStep(View v) => Cfg.MoveSteps[Math.Clamp(v.MoveStepIndex, 0, Cfg.MoveSteps.Count - 1)];
    private float RotateStep(View v) => Cfg.RotateSteps[Math.Clamp(v.RotateStepIndex, 0, Cfg.RotateSteps.Count - 1)];
    private static string StepList(List<float> steps) => string.Join(" / ", steps.Select(Fmt));

    private MenuModel? ModelMove(CCSPlayerController p, View v)
    {
        if (v.Screen == Screen.BulkMove)
        {
            var items = BulkItems(v); var mb = new MenuModel { Title = T(p, "hud.move.title"), Sub = T(p, "hud.bulk.settings_sub", ("TYPE", BulkName(p, v)), ("COUNT", items.Count)), Status = T(p, "hud.move.hint"), Back = T(p, "hud.back") };
            string stepBulk = T(p, "hud.move.units", ("STEP", Fmt(MoveStep(v))));
            mb.Rows.Add(Row(1, T(p, "hud.move.forward"), stepBulk)); mb.Rows.Add(Row(2, T(p, "hud.move.back"), stepBulk)); mb.Rows.Add(Row(3, T(p, "hud.move.left"), stepBulk)); mb.Rows.Add(Row(4, T(p, "hud.move.right"), stepBulk)); mb.Rows.Add(Row(5, T(p, "hud.move.up"), stepBulk)); mb.Rows.Add(Row(6, T(p, "hud.move.down"), stepBulk)); mb.Rows.Add(Row(7, T(p, "hud.step", ("LIST", StepList(Cfg.MoveSteps))), Fmt(MoveStep(v)), NoteStyle.Value, accent: true)); mb.Rows.Add(Row(9, T(p, "hud.move.undo"), accent: true)); return mb;
        }
        var it = EditTarget(p);
        if (it == null) return null;
        var m = new MenuModel
        {
            Title = T(p, "hud.move.title"),
            Sub = ItemLine(p, it),
            Now = (T(p, "hud.now"), Position(it)),
            Status = T(p, "hud.move.hint"),
            Back = T(p, "hud.back")
        };
        string step = T(p, "hud.move.units", ("STEP", Fmt(MoveStep(v))));
        m.Rows.Add(Row(1, T(p, "hud.move.forward"), step));
        m.Rows.Add(Row(2, T(p, "hud.move.back"), step));
        m.Rows.Add(Row(3, T(p, "hud.move.left"), step));
        m.Rows.Add(Row(4, T(p, "hud.move.right"), step));
        m.Rows.Add(Row(5, T(p, "hud.move.up"), step));
        m.Rows.Add(Row(6, T(p, "hud.move.down"), step));
        m.Rows.Add(Row(7, T(p, "hud.step", ("LIST", StepList(Cfg.MoveSteps))), Fmt(MoveStep(v)), NoteStyle.Value, accent: true));
        m.Rows.Add(Row(9, T(p, "hud.move.undo"), accent: true));
        return m;
    }

    private void KeyMove(CCSPlayerController p, View v, int d)
    {
        if (v.Screen == Screen.BulkMove)
        {
            if (d == 8) { OpenView(p, Screen.BulkSettings); return; }
            if (d == 7) { v.MoveStepIndex = (v.MoveStepIndex + 1) % Cfg.MoveSteps.Count; return; }
            if (d == 9) { foreach (var pair in v.BulkPosOrigin) { pair.Key.Pos = (float[])pair.Value.Clone(); ApplyTransform(pair.Key); } _dirty = true; return; }
            if (d is < 1 or > 6) return;
            float step = MoveStep(v); float yaw = p.PlayerPawn.Value is { IsValid: true } pawn ? pawn.EyeAngles.Y : 0f; int q = (int)MathF.Round(yaw / 90f); int fx = (int)MathF.Round(MathF.Cos(q * MathF.PI / 2f)); int fy = (int)MathF.Round(MathF.Sin(q * MathF.PI / 2f)); int lx = -fy, ly = fx;
            (int dx, int dy) = d switch { 1 => (fx, fy), 2 => (-fx, -fy), 3 => (lx, ly), _ => (-lx, -ly) };
            foreach (var item in BulkItems(v)) { if (d is 5 or 6) item.Pos[2] += d == 5 ? step : -step; else { item.Pos[0] += dx * step; item.Pos[1] += dy * step; } ApplyTransform(item); }
            _dirty = true; return;
        }
        if (d == 8)
        {
            OpenView(p, Screen.Settings);
            return;
        }
        if (d == 7)
        {
            v.MoveStepIndex = (v.MoveStepIndex + 1) % Cfg.MoveSteps.Count;
            return;
        }
        var it = EditTarget(p);
        if (it == null) return;

        if (d == 9)
        {
            if (v.MoveOrigin is { Length: 3 } origin) it.Pos = (float[])origin.Clone();
        }
        else if (d is >= 1 and <= 6)
        {
            float step = MoveStep(v);
            if (d is 5 or 6)
            {
                it.Pos[2] += d == 5 ? step : -step;
            }
            else
            {
                // forward = the admin's view yaw snapped to 90°; left = forward rotated +90° (Source: Y is left of X)
                float yaw = p.PlayerPawn.Value is { IsValid: true } pawn ? pawn.EyeAngles.Y : 0f;
                int q = (int)MathF.Round(yaw / 90f);
                int fx = (int)MathF.Round(MathF.Cos(q * MathF.PI / 2f));
                int fy = (int)MathF.Round(MathF.Sin(q * MathF.PI / 2f));
                int lx = -fy, ly = fx;
                (int dx, int dy) = d switch
                {
                    1 => (fx, fy),
                    2 => (-fx, -fy),
                    3 => (lx, ly),
                    _ => (-lx, -ly)
                };
                it.Pos[0] += dx * step;
                it.Pos[1] += dy * step;
            }
        }
        else return;

        ApplyTransform(it);
        _dirty = true;
    }

    // ---------------- rotation ----------------

    private MenuModel? ModelRotate(CCSPlayerController p, View v)
    {
        if (v.Screen == Screen.BulkRotate)
        {
            var items = BulkItems(v); var mr = new MenuModel { Title = T(p, "hud.rotate.title"), Sub = T(p, "hud.bulk.settings_sub", ("TYPE", BulkName(p, v)), ("COUNT", items.Count)), Status = T(p, "hud.rotate.hint"), Back = T(p, "hud.back") }; string stepBulk = Fmt(RotateStep(v));
            mr.Rows.Add(Row(1, $"X +{stepBulk}°")); mr.Rows.Add(Row(2, $"X −{stepBulk}°")); mr.Rows.Add(Row(3, $"Y +{stepBulk}°")); mr.Rows.Add(Row(4, $"Y −{stepBulk}°")); mr.Rows.Add(Row(5, $"Z +{stepBulk}°")); mr.Rows.Add(Row(6, $"Z −{stepBulk}°")); mr.Rows.Add(Row(7, T(p, "hud.step", ("LIST", StepList(Cfg.RotateSteps))), stepBulk + "°", NoteStyle.Value, accent: true)); mr.Rows.Add(Row(9, T(p, "hud.rotate.reset"), accent: true)); return mr;
        }
        var it = EditTarget(p);
        if (it == null) return null;
        var m = new MenuModel
        {
            Title = T(p, "hud.rotate.title"),
            Sub = ItemLine(p, it),
            Now = (T(p, "hud.now"), Angles(it)),
            Status = T(p, "hud.rotate.hint"),
            Back = T(p, "hud.back")
        };
        string step = Fmt(RotateStep(v));
        m.Rows.Add(Row(1, $"X +{step}°"));
        m.Rows.Add(Row(2, $"X −{step}°"));
        m.Rows.Add(Row(3, $"Y +{step}°"));
        m.Rows.Add(Row(4, $"Y −{step}°"));
        m.Rows.Add(Row(5, $"Z +{step}°"));
        m.Rows.Add(Row(6, $"Z −{step}°"));
        m.Rows.Add(Row(7, T(p, "hud.step", ("LIST", StepList(Cfg.RotateSteps))), step + "°", NoteStyle.Value, accent: true));
        m.Rows.Add(Row(9, T(p, "hud.rotate.reset"), accent: true));
        return m;
    }

    private void KeyRotate(CCSPlayerController p, View v, int d)
    {
        if (v.Screen == Screen.BulkRotate)
        {
            if (d == 8) { OpenView(p, Screen.BulkSettings); return; }
            if (d == 7) { v.RotateStepIndex = (v.RotateStepIndex + 1) % Cfg.RotateSteps.Count; return; }
            var items = BulkItems(v); if (d == 9) { foreach (var item in items) { item.Ang = new float[3]; ApplyTransform(item); } _dirty = true; return; }
            if (d is < 1 or > 6) return; int axis = (d - 1) / 2; float step = RotateStep(v); foreach (var item in items) { item.Ang[axis] = NormAngle(item.Ang[axis] + (d % 2 == 1 ? step : -step)); ApplyTransform(item); } _dirty = true; return;
        }
        if (d == 8)
        {
            OpenView(p, Screen.Settings);
            return;
        }
        if (d == 7)
        {
            v.RotateStepIndex = (v.RotateStepIndex + 1) % Cfg.RotateSteps.Count;
            return;
        }
        var it = EditTarget(p);
        if (it == null) return;

        if (d == 9) it.Ang = new float[3];
        else if (d is >= 1 and <= 6)
        {
            int axis = (d - 1) / 2;
            float step = RotateStep(v);
            it.Ang[axis] = NormAngle(it.Ang[axis] + (d % 2 == 1 ? step : -step));
        }
        else return;

        ApplyTransform(it);
        _dirty = true;
    }

    // ---------------- visibility ----------------

    private MenuModel? ModelAlpha(CCSPlayerController p, View v)
    {
        if (v.Screen == Screen.BulkAlpha)
        {
            var items = BulkItems(v);
            var mBulk = new MenuModel { Title = T(p, "hud.alpha.title"), Sub = T(p, "hud.bulk.settings_sub", ("TYPE", BulkName(p, v)), ("COUNT", items.Count)), Status = T(p, "hud.alpha.hint"), Back = T(p, "hud.back") };
            for (int i = 0; i < AlphaPresets.Length; i++) mBulk.Rows.Add(Row(i + 1, AlphaPresets[i] == 0 ? T(p, "hud.alpha.invisible") : Percent(AlphaPresets[i]) + "%", selected: items.All(x => x.Alpha == AlphaPresets[i])));
            return mBulk;
        }
        var it = EditTarget(p);
        if (it == null) return null;
        var m = new MenuModel
        {
            Title = T(p, "hud.alpha.title"),
            Sub = ItemLine(p, it),
            Now = (T(p, "hud.now"), $"{Percent(it.Alpha)}% · {it.Alpha}"),
            Status = T(p, "hud.alpha.hint"),
            Back = T(p, "hud.back")
        };
        for (int i = 0; i < AlphaPresets.Length; i++)
        {
            int a = AlphaPresets[i];
            string text = a == 0 ? T(p, "hud.alpha.invisible") : Percent(a) + "%";
            m.Rows.Add(Row(i + 1, text, a.ToString(), selected: it.Alpha == a));
        }
        return m;
    }

    private void KeyAlpha(CCSPlayerController p, View v, int d)
    {
        if (v.Screen == Screen.BulkAlpha)
        {
            if (d == 8) { OpenView(p, Screen.BulkSettings); return; }
            if (d is < 1 or > 6) return;
            var items = BulkItems(v); int alpha = AlphaPresets[d - 1];
            foreach (var item in items)
            {
                item.Alpha = alpha;
                if (item.Entity is { IsValid: true } entity) ApplyRender(entity, alpha, System.Drawing.Color.White, network: true);
            }
            _dirty = true;
            Status(p, T(p, "msg.bulk_alpha", ("COUNT", items.Count)), 1);
            return;
        }
        if (d == 8)
        {
            OpenView(p, Screen.Settings);
            return;
        }
        if (d is < 1 or > 6) return;
        var it = EditTarget(p);
        if (it == null) return;

        it.Alpha = AlphaPresets[d - 1];
        if (it.Entity is { IsValid: true } e) ApplyRender(e, it.Alpha, System.Drawing.Color.White, network: true);
        _dirty = true;
    }

    // ---------------- quota ----------------

    private MenuModel? ModelQuota(CCSPlayerController p, View v)
    {
        if (v.Screen == Screen.BulkQuota)
        {
            var items = BulkItems(v);
            var mBulk = new MenuModel { Title = T(p, "hud.quota.title"), Sub = T(p, "hud.bulk.settings_sub", ("TYPE", BulkName(p, v)), ("COUNT", items.Count)), Status = T(p, "hud.quota.hint", ("QUOTA", "")), Back = T(p, "hud.back") };
            if (v.Page == 0)
            {
                mBulk.Rows.Add(Row(1, "−1")); mBulk.Rows.Add(Row(2, "+1"));
                for (int i = 0; i < QuotaPage0.Length; i++) mBulk.Rows.Add(Row(i + 3, QuotaPage0[i].ToString()));
                mBulk.Rows.Add(Row(9, T(p, "hud.quota.more", ("LIST", string.Join(" · ", QuotaPage1) + " · ∞")), accent: true));
            }
            else
            {
                for (int i = 0; i < QuotaPage1.Length; i++) mBulk.Rows.Add(Row(i + 1, QuotaPage1[i].ToString()));
                mBulk.Rows.Add(Row(9, "∞", selected: items.Count > 0 && items.All(x => x.QuotaInfinite)));
            }
            return mBulk;
        }
        var it = EditTarget(p);
        if (it == null) return null;
        var m = new MenuModel
        {
            Title = T(p, "hud.quota.title"),
            Sub = ItemLine(p, it),
            Now = (T(p, "hud.now"), it.QuotaInfinite ? T(p, "hud.quota.now_inf") : T(p, "hud.quota.now", ("QUOTA", it.Quota))),
            Status = it.QuotaInfinite ? T(p, "hud.quota.hint_inf") : T(p, "hud.quota.hint", ("QUOTA", it.Quota)),
            Back = T(p, "hud.back")
        };

        if (v.Page == 0)
        {
            m.Rows.Add(Row(1, "−1"));
            m.Rows.Add(Row(2, "+1"));
            for (int i = 0; i < QuotaPage0.Length; i++)
                m.Rows.Add(Row(i + 3, QuotaPage0[i].ToString(), selected: it.Quota == QuotaPage0[i]));
            m.Rows.Add(Row(9, T(p, "hud.quota.more", ("LIST", string.Join(" · ", QuotaPage1))), accent: true));
        }
        else
        {
            for (int i = 0; i < QuotaPage1.Length; i++)
                m.Rows.Add(Row(i + 1, QuotaPage1[i].ToString(), selected: !it.QuotaInfinite && it.Quota == QuotaPage1[i]));
            m.Rows.Add(Row(9, "∞", selected: it.QuotaInfinite));
        }
        return m;
    }

    private void KeyQuota(CCSPlayerController p, View v, int d)
    {
        if (v.Screen == Screen.BulkQuota)
        {
            if (d == 8) { if (v.Page > 0) v.Page = 0; else OpenView(p, Screen.BulkSettings); return; }
            var items = BulkItems(v); int? bulkValue = null; bool infinite = false;
            if (v.Page == 0)
            {
                if (d == 1) bulkValue = -1; else if (d == 2) bulkValue = 1; else if (d is >= 3 and <= 7) bulkValue = QuotaPage0[d - 3]; else if (d == 9) { v.Page = 1; return; }
            }
            else { if (d is >= 1 and <= 7) bulkValue = QuotaPage1[d - 1]; else if (d == 9) infinite = true; }
            if (bulkValue == null && !infinite) return;
            foreach (var item in items) { item.QuotaInfinite = infinite; if (!infinite) item.Quota = Math.Clamp(item.Quota + bulkValue!.Value, QuotaMin, QuotaMax); ApplyQuotaName(item); }
            RefreshEditedItems(items);
            _dirty = true; RefreshEditedItems(items); Status(p, T(p, "msg.bulk_quota", ("COUNT", items.Count)), 1); return;
        }
        if (d == 8)
        {
            if (v.Page > 0) v.Page = 0;
            else OpenView(p, Screen.Settings);
            return;
        }
        var it = EditTarget(p);
        if (it == null) return;

        int? value = null;
        if (v.Page == 0)
        {
            if (d == 1) value = it.Quota - 1;
            else if (d == 2) value = it.Quota + 1;
            else if (d is >= 3 and <= 7) value = QuotaPage0[d - 3];
            else if (d == 9)
            {
                v.Page = 1;
                return;
            }
        }
        else
        {
            if (d is >= 1 and <= 7) value = QuotaPage1[d - 1];
            else if (d == 9) { it.QuotaInfinite = true; _dirty = true; ApplyQuotaName(it); return; }
        }
        if (value == null) return;

        it.Quota = Math.Clamp(value.Value, QuotaMin, QuotaMax);
        it.QuotaInfinite = false;
        ApplyQuotaName(it);
        _dirty = true;
    }

    // ---------------- quota type (group) + rotation locks ----------------
    // Page 0: 1 no type, 2..7 A..F, 9 more.  Page 1: 1 G, 2 H, 3 lock of the item's group, 4 locks of all groups.
    // Page 2: locks of all groups, 1..7 A..G, 9 H. 8 goes one page back, from page 0 to the item settings.

    private string TypeNote(CCSPlayerController p, BzItem it) =>
        it.QuotaType == "" ? "—"
            : _typeLocks.Contains(it.QuotaType) ? it.QuotaType + " · " + T(p, "hud.qt.lock_tag") : it.QuotaType;

    // "plant A · 3" (group name and its items on this map); just the count if the group has no name.
    private string GroupNote(CCSPlayerController p, string type)
    {
        string name = GroupName(p, type);
        int n = GroupSize(type);
        return name == type ? n.ToString() : $"{name} · {n}";
    }

    private string LockRowText(CCSPlayerController p, string type) =>
        T(p, "hud.qt.lock_row", ("TYPE", type), ("STATE", T(p, _typeLocks.Contains(type) ? "state.on" : "state.off")));

    private MenuModel? ModelQuotaType(CCSPlayerController p, View v)
    {
        var it = EditTarget(p);
        if (it == null) return null;
        v.Page = Math.Clamp(v.Page, 0, 2);

        string now = it.QuotaType == ""
            ? T(p, "hud.qt.none")
            : T(p, "hud.qt.now", ("TYPE", it.QuotaType), ("GROUP", GroupName(p, it.QuotaType)),
                ("STATE", T(p, _typeLocks.Contains(it.QuotaType) ? "hud.qt.locked" : "hud.qt.rotating")));
        var m = new MenuModel
        {
            Title = T(p, v.Page == 2 ? "hud.qt.locks_title" : "hud.qt.title"),
            Sub = ItemLine(p, it),
            Now = (T(p, "hud.now"), now),
            Status = T(p, v.Page == 2 ? "hud.qt.locks_hint" : "hud.qt.hint"),
            Back = T(p, "hud.back")
        };

        switch (v.Page)
        {
            case 0:
                m.Rows.Add(Row(1, T(p, "hud.qt.none"), selected: it.QuotaType == ""));
                for (int i = 0; i < 6; i++)
                {
                    string t = QuotaTypes.All[i];
                    m.Rows.Add(Row(i + 2, t, GroupNote(p, t), selected: it.QuotaType == t));
                }
                m.Rows.Add(Row(9, T(p, "hud.qt.more"), accent: true));
                break;
            case 1:
                for (int i = 6; i < 8; i++)
                {
                    string t = QuotaTypes.All[i];
                    m.Rows.Add(Row(i - 5, t, GroupNote(p, t), selected: it.QuotaType == t));
                }
                if (it.QuotaType != "")
                    m.Rows.Add(Row(3, LockRowText(p, it.QuotaType), selected: _typeLocks.Contains(it.QuotaType)));
                m.Rows.Add(Row(4, T(p, "hud.qt.locks"), accent: true));
                break;
            default:
                for (int i = 0; i < QuotaTypes.All.Length; i++)
                {
                    string t = QuotaTypes.All[i];
                    m.Rows.Add(Row(i < 7 ? i + 1 : 9, LockRowText(p, t), GroupNote(p, t), selected: _typeLocks.Contains(t)));
                }
                break;
        }
        return m;
    }

    private void KeyQuotaType(CCSPlayerController p, View v, int d)
    {
        if (d == 8)
        {
            if (v.Page > 0) v.Page--;
            else OpenView(p, Screen.Settings);
            return;
        }
        var it = EditTarget(p);
        if (it == null) return;

        switch (v.Page)
        {
            case 0:
                if (d == 9) v.Page = 1;
                else if (d == 1) SetQuotaType(p, it, "");
                else if (d is >= 2 and <= 7) SetQuotaType(p, it, QuotaTypes.All[d - 2]);
                break;
            case 1:
                if (d is 1 or 2) SetQuotaType(p, it, QuotaTypes.All[d + 5]);
                else if (d == 3 && it.QuotaType != "") ToggleLock(p, it.QuotaType);
                else if (d == 4) v.Page = 2;
                break;
            default:
                int index = d is >= 1 and <= 7 ? d - 1 : d == 9 ? 7 : -1;
                if (index >= 0) ToggleLock(p, QuotaTypes.All[index]);
                break;
        }
    }

    // Takes effect from the next round (the current one keeps its state).
    private void SetQuotaType(CCSPlayerController p, BzItem it, string type)
    {
        if (it.QuotaType == type) return;
        it.QuotaType = type;
        _dirty = true;
        OnVoteItemsChanged();
        Status(p, T(p, "msg.qtype_set", ("TYPE", type == "" ? T(p, "hud.qt.none") : type)), 1);
    }

    private void ToggleLock(CCSPlayerController p, string type)
    {
        bool locked = !_typeLocks.Remove(type);
        if (locked) _typeLocks.Add(type);
        _dirty = true;
        Status(p, T(p, locked ? "msg.lock_on" : "msg.lock_off", ("TYPE", type), ("GROUP", GroupName(p, type))), 1);
    }

    // ---------------- 4. auxiliary ----------------

    private MenuModel ModelAux(CCSPlayerController p)
    {
        var m = new MenuModel
        {
            Title = T(p, "hud.aux.title"),
            Sub = T(p, "hud.aux.sub"),
            Status = T(p, "hud.aux.hint"),
            Back = T(p, "hud.back")
        };
        string off = Cfg.UsePlayers ? "" : T(p, "hud.tag.inactive");
        m.Rows.Add(Row(1, T(p, "hud.aux.mode", ("MODE", T(p, "mode." + Cfg.MessageMode))), off, NoteStyle.Chip));
        m.Rows.Add(Row(2, T(p, Cfg.UsePlayers ? "hud.aux.useplayers_on" : "hud.aux.useplayers_off"), selected: Cfg.UsePlayers));
        m.Rows.Add(Row(3, T(p, "hud.aux.players"), Cfg.UsePlayers ? Cfg.Players.ToString() : off,
            Cfg.UsePlayers ? NoteStyle.Value : NoteStyle.Chip));
        return m;
    }

    private void KeyAux(CCSPlayerController p, int d)
    {
        switch (d)
        {
            case 1:
                Cfg.MessageMode = (Cfg.MessageMode + 1) % 4;
                SaveConfig();
                break;
            case 2:
                Cfg.UsePlayers = !Cfg.UsePlayers;
                SaveConfig();
                break;
            case 3:
                // 2 → 4 → 6 … → 64 → 2: default quota for new items.
                Cfg.Players = Cfg.Players >= 64 ? 2 : Math.Min(64, Cfg.Players + 2);
                SaveConfig();
                break;
            case 8:
                OpenView(p, Screen.Main);
                break;
        }
    }

    // ---------------- 5. save ----------------

    private void SaveItems(CCSPlayerController p)
    {
        if (_items.Count == 0 && !File.Exists(_mapFile))
        {
            Status(p, T(p, "msg.no_items"), 2);
            return;
        }
        int count = SaveMap();
        if (count < 0) Status(p, T(p, "msg.save_error"), 2);
        else Status(p, T(p, "msg.saved", ("COUNT", count), ("FILE", MapFileShort)), 1);
    }

    // ---------------- 6. show all (editing) ----------------
    // Items hidden by the quota or by the warmup cannot be aimed at: spawn all of them for the rest of the round.
    private void ShowAll(CCSPlayerController p)
    {
        ApplyShowAll();
        Status(p, T(p, "msg.shown_all", ("COUNT", _items.Count)), 1);
    }

    // ---------------- 7. delete all ----------------

    private MenuModel ModelDeleteAllConfirm(CCSPlayerController p)
    {
        var m = new MenuModel
        {
            Title = T(p, "hud.confirm.title"),
            Sub = T(p, "hud.confirm.sub", ("COUNT", _items.Count), ("FILE", MapFileShort)),
            Status = T(p, "hud.confirm.hint"),
            Back = T(p, "hud.back")
        };
        m.Rows.Add(Row(1, T(p, "hud.confirm.yes"), danger: true));
        m.Rows.Add(Row(2, T(p, "hud.confirm.no")));
        return m;
    }

    private void KeyDeleteAllConfirm(CCSPlayerController p, int d)
    {
        switch (d)
        {
            case 1:
                int count = _items.Count;
                KillSpawned();
                _items.Clear();
                _editTarget.Clear();
                int written = SaveMap(); // an empty item list = the map file is cleared
                OpenView(p, Screen.Main, 0,
                    written < 0 ? T(p, "msg.save_error") : T(p, "msg.deleted_all", ("COUNT", count)), written < 0 ? 2 : 1);
                break;
            case 2:
            case 8:
                OpenView(p, Screen.Main, 0, T(p, "msg.delete_all_cancel"), 0);
                break;
        }
    }
}
