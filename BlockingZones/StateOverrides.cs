using CounterStrikeSharp.API.Core;

namespace BlockingZones;

public partial class BlockingZonesPlugin
{
    private bool MatchesHide(BzItem it) => _hideType == "*" || it.QuotaType == _hideType;

    private HashSet<BzItem> BuildBaseClosed(int players)
    {
        if (IsWarmup()) return _items.Where(i => i.QuotaInfinite).ToHashSet();
        return PlanRound(players).Closed;
    }

    private HashSet<BzItem> ClosedWithOverrides(HashSet<BzItem> baseClosed)
    {
        var closed = new HashSet<BzItem>(baseClosed);
        if (!IsWarmup())
        {
            if (_openMode == OpenMode.All)
                closed.RemoveWhere(i => !i.QuotaInfinite);
            else if (_openMode == OpenMode.OnlyGroup)
            {
                bool exists = _items.Any(i => !i.QuotaInfinite && i.QuotaType == _openGroup);
                closed.RemoveWhere(i => !i.QuotaInfinite);
                if (exists) closed.UnionWith(_items.Where(i => !i.QuotaInfinite && i.QuotaType != _openGroup));
            }
            if (_hideActive) closed.RemoveWhere(i => !i.QuotaInfinite && MatchesHide(i));
        }
        closed.UnionWith(_items.Where(i => i.QuotaInfinite));
        return closed;
    }

    internal void ApplyCurrentStates()
    {
        if (_items.Count == 0) return;
        _baseClosed ??= BuildBaseClosed(CountTeamPlayers());
        var closed = ClosedWithOverrides(_baseClosed);
        foreach (var item in _items) SetItemState(item, closed.Contains(item));
    }

    internal int ApplyShowAll()
    {
        int count = 0;
        foreach (var item in _items) if (SetItemState(item, true)) count++;
        return count;
    }

    internal void RefreshEditedItems(IEnumerable<BzItem> items)
    {
        foreach (var item in items) { item.Normalize(); ApplyQuotaName(item); ApplyTransform(item); }
        ApplyCurrentStates();
    }
}
