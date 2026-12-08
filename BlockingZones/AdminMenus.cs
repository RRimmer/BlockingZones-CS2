using CounterStrikeSharp.API.Core;

namespace BlockingZones;

public partial class BlockingZonesPlugin
{
    private MenuModel ModelAllItems(CCSPlayerController p)
    {
        var m = new MenuModel { Title = T(p, "hud.all.title"), Sub = T(p, "hud.all.sub", ("MAP", _mapName), ("COUNT", _items.Count)), Status = T(p, "hud.all.hint"), Back = T(p, "hud.back") };
        m.Rows.Add(Row(1, T(p, "hud.all.show")));
        m.Rows.Add(Row(2, T(p, "hud.all.bulk")));
        m.Rows.Add(Row(3, T(p, "hud.all.hide")));
        m.Rows.Add(Row(4, T(p, "hud.all.delete"), danger: true));
        return m;
    }

    private void KeyAllItems(CCSPlayerController p, View v, int d)
    {
        switch (d)
        {
            case 1: ApplyShowAll(); Status(p, T(p, "msg.shown_all", ("COUNT", _items.Count)), 1); break;
            case 2: v.BulkPage = 0; OpenView(p, Screen.BulkTypes); break;
            case 3:
                v.HideType = "?";
                v.HideChooseMode = true;
                OpenView(p, Screen.HideAll);
                break;
            case 4:
                if (_items.Count == 0) { Status(p, T(p, "msg.delete_all_denied"), 2); break; }
                v.ConfirmKind = ConfirmKind.DeleteAll; v.ConfirmReturn = Screen.AllItems; OpenView(p, Screen.Confirm); break;
            case 8: OpenView(p, Screen.Main); break;
        }
    }

    private List<BzItem> BulkItems(View v) => v.BulkType == "*" ? _items.ToList() : _items.Where(i => i.QuotaType == v.BulkType).ToList();
    private string BulkName(CCSPlayerController p, View v) => v.BulkType == "*" ? T(p, "hud.bulk.all") : v.BulkType == "" ? T(p, "hud.bulk.none") : v.BulkType;

    private MenuModel ModelBulkTypes(CCSPlayerController p, View v)
    {
        var types = _items.Select(i => i.QuotaType).Distinct().OrderBy(x => x).ToList();
        var m = new MenuModel { Title = T(p, "hud.bulk.types_title"), Sub = T(p, "hud.bulk.types_sub"), Status = T(p, "hud.bulk.types_hint"), Back = T(p, "hud.back") };
        m.Rows.Add(Row(1, T(p, "hud.bulk.all"), _items.Count.ToString()));
        m.Rows.Add(Row(2, T(p, "hud.bulk.none"), _items.Count(i => i.QuotaType == "").ToString()));
        int key = 3;
        foreach (var type in types.Where(x => x != "").Skip(v.BulkPage * 5).Take(5)) m.Rows.Add(Row(key++, type, _items.Count(i => i.QuotaType == type).ToString()));
        if (types.Count(x => x != "") > (v.BulkPage + 1) * 5) m.Rows.Add(Row(9, T(p, "hud.more"), accent: true));
        return m;
    }

    private void KeyBulkTypes(CCSPlayerController p, View v, int d)
    {
        if (d == 8) { if (v.BulkPage > 0) v.BulkPage--; else OpenView(p, Screen.AllItems); return; }
        if (d == 9) { v.BulkPage++; return; }
        var types = _items.Select(i => i.QuotaType).Distinct().OrderBy(x => x).Where(x => x != "").ToList();
        string? type = d == 1 ? "*" : d == 2 ? "" : d is >= 3 and <= 7 && (v.BulkPage * 5 + d - 3) < types.Count ? types[v.BulkPage * 5 + d - 3] : null;
        if (type == null) return;
        v.BulkType = type;
        if (BulkItems(v).Count == 0) { Status(p, T(p, "msg.bulk_empty"), 2); return; }
        OpenView(p, Screen.BulkSettings);
    }

    private MenuModel ModelBulkSettings(CCSPlayerController p, View v)
    {
        var items = BulkItems(v); var m = new MenuModel { Title = T(p, "hud.bulk.settings_title"), Sub = T(p, "hud.bulk.settings_sub", ("TYPE", BulkName(p, v)), ("COUNT", items.Count)), Status = T(p, "hud.bulk.settings_hint"), Back = T(p, "hud.back") };
        m.Rows.Add(Row(1, T(p, "hud.settings.move"), items.Count.ToString()));
        m.Rows.Add(Row(2, T(p, "hud.settings.rotate"), items.Count.ToString()));
        m.Rows.Add(Row(3, T(p, "hud.settings.alpha"), items.Count.ToString()));
        m.Rows.Add(Row(4, T(p, "hud.settings.quota"), items.Count.ToString()));
        m.Rows.Add(Row(5, T(p, "hud.settings.qtype"), items.Count.ToString()));
        m.Rows.Add(Row(6, T(p, "hud.bulk.delete"), danger: true)); return m;
    }

    private void KeyBulkSettings(CCSPlayerController p, View v, int d)
    {
        var items = BulkItems(v);
        if (d == 8) { OpenView(p, Screen.BulkTypes, v.BulkPage); return; }
        if (d == 1) { v.BulkPosOrigin = items.ToDictionary(i => i, i => (float[])i.Pos.Clone()); OpenView(p, Screen.BulkMove); }
        else if (d == 2) OpenView(p, Screen.BulkRotate);
        else if (d == 3) OpenView(p, Screen.BulkAlpha);
        else if (d == 4) OpenView(p, Screen.BulkQuota);
        else if (d == 5) OpenView(p, Screen.BulkQuotaType);
        else if (d == 6) { v.ConfirmKind = ConfirmKind.DeleteBulk; v.ConfirmItems = items; v.ConfirmReturn = Screen.BulkSettings; OpenView(p, Screen.Confirm); }
    }

    private MenuModel ModelBulkQuotaType(CCSPlayerController p, View v) => new() { Title = T(p, "hud.bulk.qtype_title"), Sub = BulkName(p, v), Status = T(p, "hud.bulk.qtype_hint"), Back = T(p, "hud.back"), Rows = { Row(1, T(p, "hud.qt.none")), Row(2, "A"), Row(3, "B"), Row(4, "C"), Row(5, "D"), Row(6, "E"), Row(7, "F"), Row(9, T(p, "hud.more"), accent: true) } };
    private void KeyBulkQuotaType(CCSPlayerController p, View v, int d)
    {
        if (d == 8) { OpenView(p, Screen.BulkSettings); return; }
        string? type = d == 1 ? "" : d is >= 2 and <= 7 ? ((char)('A' + d - 2)).ToString() : d == 9 ? "G" : null;
        if (type == null) return; foreach (var it in BulkItems(v)) it.QuotaType = type; _dirty = true; RefreshEditedItems(BulkItems(v)); OnVoteItemsChanged(); OpenView(p, Screen.BulkTypes, v.BulkPage, T(p, "msg.bulk_qtype", ("TYPE", type), ("COUNT", BulkItems(v).Count)), 1);
    }

    private List<string> HideTypes()
    {
        var present = _items.Where(i => !i.QuotaInfinite).Select(i => i.QuotaType).ToHashSet();
        var types = new List<string> { "*" };
        if (present.Contains("")) types.Add("");
        types.AddRange(QuotaTypes.All.Where(present.Contains));
        return types;
    }

    private static bool MatchesHideType(BzItem item, string type) =>
        !item.QuotaInfinite && (type == "*" || item.QuotaType == type);

    private string HideTypeName(CCSPlayerController p, string type) => type switch
    {
        "*" => T(p, "hud.hide.all"),
        "" => T(p, "hud.qt.none"),
        _ => type
    };

    private MenuModel ModelHideAll(CCSPlayerController p, View v)
    {
        string name = HideTypeName(p, v.HideType);
        var m = new MenuModel
        {
            Title = T(p, v.HideChooseMode ? "hud.hide.choose_title" : "hud.hide.title"),
            Sub = v.HideChooseMode ? "" : T(p, "hud.hide.sub", ("TYPE", name),
                ("COUNT", _items.Count(i => MatchesHideType(i, v.HideType)))),
            Status = T(p, "hud.hide.hint"),
            Back = T(p, "hud.back")
        };
        if (v.HideChooseMode)
        {
            bool selected = HideTypes().Contains(v.HideType);
            m.Rows.Add(Row(1, T(p, "hud.hide.type", ("TYPE", name))));
            m.Rows.Add(Row(2, T(p, "hud.hide.continue"),
                selected ? "" : T(p, "hud.tag.inactive"), NoteStyle.Chip, accent: selected));
        }
        else
        {
            m.Rows.Add(Row(1, T(p, "hud.hide.next")));
            m.Rows.Add(Row(2, T(p, "hud.hide.map")));
            m.Rows.Add(Row(3, T(p, "hud.hide.reset"), danger: true));
        }
        return m;
    }

    private void KeyHideAll(CCSPlayerController p, View v, int d)
    {
        if (v.HideChooseMode)
        {
            if (d == 8) OpenView(p, Screen.AllItems);
            else if (d == 1)
            {
                var types = HideTypes();
                v.HideType = types[(types.IndexOf(v.HideType) + 1) % types.Count];
            }
            else if (d == 2 && HideTypes().Contains(v.HideType)) v.HideChooseMode = false;
            return;
        }

        if (d == 8) { v.HideChooseMode = true; return; }
        if (d == 3)
        {
            v.ConfirmKind = ConfirmKind.ResetHide;
            v.ConfirmReturn = Screen.HideAll;
            OpenView(p, Screen.Confirm);
            return;
        }
        if (d is not (1 or 2)) return;
        if (!_items.Any(i => MatchesHideType(i, v.HideType)))
        {
            Status(p, T(p, "msg.bulk_empty"), 2);
            return;
        }
        _hideActive = true;
        _hideType = v.HideType;
        _hideRoundsLeft = d == 1 ? 2 : -1;
        ApplyCurrentStates();
        Status(p, T(p, "msg.hide_set"), 1);
    }

    private MenuModel ModelConfirm(CCSPlayerController p, View v)
    {
        if (v.ConfirmKind == ConfirmKind.DeleteAll) return ModelDeleteAllConfirm(p);
        var m = new MenuModel { Back = T(p, "hud.back"), Status = T(p, "hud.confirm.hint") };
        string yes = "hud.confirm.item_yes";
        switch (v.ConfirmKind)
        {
            case ConfirmKind.ResetHide:
                m.Title = T(p, "hud.hide.reset");
                m.Sub = T(p, "hud.confirm.hide_reset_sub");
                m.Status = T(p, "hud.confirm.hide_reset_hint");
                yes = "hud.confirm.hide_reset_yes";
                break;
            case ConfirmKind.DeleteBulk:
                m.Title = T(p, "hud.confirm.bulk_sub", ("COUNT", v.ConfirmItems?.Count ?? 0));
                m.Sub = BulkName(p, v);
                yes = "hud.confirm.bulk_yes";
                break;
            default:
                m.Title = T(p, "hud.confirm.item_title");
                if (v.ConfirmItem is { } item && _items.IndexOf(item) is int index && index >= 0)
                    m.Sub = T(p, "hud.confirm.item_sub", ("INDEX", index + 1),
                        ("NAME", ModelName(p, item.Model)), ("FILE", MapFileShort));
                else
                    m.Sub = T(p, "msg.target_lost");
                break;
        }
        m.Rows.Add(Row(1, T(p, yes), danger: true));
        m.Rows.Add(Row(2, T(p, "hud.confirm.no")));
        return m;
    }

    private void KeyConfirm(CCSPlayerController p, View v, int d)
    {
        if (d is 2 or 8) { OpenView(p, v.ConfirmReturn, 0, T(p, "msg.cancelled"), 0); return; }
        if (d != 1) return;
        if (v.ConfirmKind == ConfirmKind.DeleteAll) { KeyDeleteAllConfirm(p, 1); return; }
        if (v.ConfirmKind == ConfirmKind.ResetHide)
        {
            _hideActive = false;
            _hideRoundsLeft = 0;
            ApplyCurrentStates();
            v.HideChooseMode = true;
            OpenView(p, Screen.HideAll, 0, T(p, "msg.hide_reset"), 1);
            return;
        }
        if (v.ConfirmKind == ConfirmKind.DeleteAimed || v.ConfirmKind == ConfirmKind.DeleteFromSettings)
        {
            if (v.ConfirmItem == null || !_items.Contains(v.ConfirmItem)) { OpenView(p, Screen.Main, 0, T(p, "msg.target_lost"), 2); return; }
            string name = ModelName(p, v.ConfirmItem.Model);
            RemoveItem(v.ConfirmItem);
            OpenView(p, Screen.Main, 0, T(p, "msg.deleted", ("NAME", name)), 1);
            return;
        }
        if (v.ConfirmKind == ConfirmKind.DeleteBulk) { foreach (var it in v.ConfirmItems ?? new()) RemoveItem(it); OpenView(p, Screen.AllItems, 0, T(p, "msg.bulk_deleted"), 1); }
    }
}
