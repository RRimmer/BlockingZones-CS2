using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using Microsoft.Extensions.Logging;

namespace BlockingZones;

// Round logic.
//   round_end   - the players for the next round are counted (T + CT), so the decision is ready before
//                 the next round begins.
//   round_start - the decision is applied at once: during the freeze time everybody already sees what is
//                 closed. Props are not re-created: they are switched closed / open (Props.cs). A round
//                 without a preceding round_end (map start, end of warmup, mp_restartgame, hot reload)
//                 counts the players right there.
//   warmup      - finite items are open; decorations remain closed.
// An item is closed while the players are fewer than its quota. Players joining or leaving mid-round
// change nothing until the next round_start.
//
// Quota types (groups A..H, BzItem.QuotaType) with rotation:
//   no type          - closed every round (until its quota), as before;
//   locked group     - (TypeLocks of the map file) closed every round (until the quota);
//   unlocked groups  - exactly one eligible group is closed per round, in A..H order.
//                      With a stable pool each group gets one round per cycle.
//   UsePlayers false - everything is closed every round, no counting, no rotation.
public partial class BlockingZonesPlugin
{
    private string _lastRotation = ""; // group closed by the rotation in the previous round ("" none): notice only on change
    private int _nextPlayers = -1;      // players counted at round_end for the next round (-1: count at round_start)
    private HashSet<BzItem>? _baseClosed;
    private bool _hideActive;
    private string _hideType = "*";
    private int _hideRoundsLeft;
    private int _roundNumber;

    private sealed record RoundPlan(HashSet<BzItem> Closed, string Rotation, List<string> Pool);

    // Map change / map start: the rotation starts anew.
    private void ResetRoundState()
    {
        _lastRotation = "";
        _nextPlayers = -1;
        _baseClosed = null;
        _hideActive = false;
        _hideType = "*";
        _hideRoundsLeft = 0;
        _roundNumber = 0;
    }

    private HookResult OnRoundEnd(EventRoundEnd @event, GameEventInfo info)
    {
        _nextPlayers = CountTeamPlayers();
        Logger.LogDebug("Round end: {Players} players in T + CT for the next round", _nextPlayers);
        return HookResult.Continue;
    }

    private HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
    {
        _roundToken++;
        _roundNumber++;
        if (_hideRoundsLeft > 0 && --_hideRoundsLeft == 0) _hideActive = false;
        EvaluateOpenVote(apply: false);
        // A round restart can delete the layout entity: have it back (and redraw open menus).
        AddTimer(0.3f, () => EnsureLayout());

        int players = _nextPlayers >= 0 ? _nextPlayers : CountTeamPlayers();
        _nextPlayers = -1;
        ApplyRound(players, announce: true);
        return HookResult.Continue;
    }

    // Players of T and CT (dead or alive: at round start everybody is respawned). Bots by CountBots.
    internal int CountTeamPlayers()
    {
        int count = 0;
        foreach (var p in Utilities.GetPlayers())
        {
            if (p == null || !p.IsValid || p.IsHLTV) continue;
            if (p.IsBot && !Cfg.CountBots) continue;
            if (p.Team != CsTeam.Terrorist && p.Team != CsTeam.CounterTerrorist) continue;
            count++;
        }
        return count;
    }

    // Which items are closed this round.
    private RoundPlan PlanRound(int players)
    {
        var closed = new HashSet<BzItem>();
        if (!Cfg.UsePlayers)
        {
            foreach (var it in _items) closed.Add(it);
            return new RoundPlan(closed, "", new List<string>());
        }

        // Items whose quota is not reached yet; the others are open this round.
        var active = _items.Where(it => !it.QuotaInfinite && it.Quota > players).ToList();

        var pool = active.Select(it => it.QuotaType)
            .Where(t => t != "" && !_typeLocks.Contains(t))
            .Distinct()
            .OrderBy(t => t)
            .ToList();

        // Stable round-robin rotation. The next group follows the previous selected group,
        // so a stable A/B pool produces A, B, A, B rather than repeating randomly.
        string pick = "";
        if (pool.Count > 0)
        {
            int previous = pool.IndexOf(_lastRotation);
            pick = pool[(previous + 1 + pool.Count) % pool.Count];
        }

        foreach (var it in active)
        {
            if (it.QuotaType == "" || _typeLocks.Contains(it.QuotaType) || it.QuotaType == pick)
                closed.Add(it);
        }
        return new RoundPlan(closed, pick, pool);
    }

    private void ApplyRound(int players, bool announce)
    {
        if (_items.Count == 0) return;
        _spawnedCount = 0;
        _reusedCount = 0;

        if (IsWarmup())
        {
            _baseClosed = _items.Where(i => i.QuotaInfinite).ToHashSet();
            foreach (var it in _items) SetItemState(it, it.QuotaInfinite);
            Logger.LogInformation("Round (warmup): finite items open, {Decorations} decorations closed", _items.Count(i => i.QuotaInfinite));
            return;
        }

        var plan = PlanRound(players);
        _baseClosed = plan.Closed;
        int closedCount = 0, maxQuota = 0;
        foreach (var it in _items)
        {
            bool closed = ClosedWithOverrides(plan.Closed).Contains(it);
            if (!SetItemState(it, closed) || !closed || it.QuotaInfinite) continue;
            closedCount++;
            maxQuota = Math.Max(maxQuota, it.Quota);
        }

        // Notice only when the closed group changes: one group left (others locked) is not repeated every round.
        bool rotationNotice = plan.Rotation != "" && plan.Rotation != _lastRotation;
        _lastRotation = plan.Rotation;

        Logger.LogInformation(
            "Round: players {Players}, closed {Closed}/{Total} (props reused {Reused}, created {Created}), rotation {Rotation} of [{Pool}], locked [{Locks}], UsePlayers {Use}",
            players, closedCount, _items.Count, _reusedCount, _spawnedCount,
            plan.Rotation == "" ? "-" : plan.Rotation, string.Join(",", plan.Pool),
            string.Join(",", _typeLocks.OrderBy(t => t)), Cfg.UsePlayers);

        if (!announce || !Cfg.UsePlayers || closedCount == 0) return;

        // A moment later, after the round restart has settled (HUD layout, chat).
        int token = _roundToken;
        // Once an admin hide or !open override is active, the rotating group is no
        // longer the reason for the closed passage. Show only the generic notice.
        string rotation = rotationNotice && !_hideActive && _openMode == OpenMode.None ? plan.Rotation : "";
        AddTimer(0.5f, () =>
        {
            if (token == _roundToken) Announce(maxQuota, players, closedCount, rotation);
        }, TimerFlags.STOP_ON_MAPCHANGE);
    }

    // Name of a group for the player: lang "group.B" ("plant B"), or just the letter.
    internal string GroupName(CCSPlayerController? player, string type)
    {
        if (type == "") return T(player, "hud.qt.none");
        string key = "group." + type;
        string name = T(player, key);
        return name == key ? type : name;
    }

    // Items of a group on this map.
    private int GroupSize(string type) => _items.Count(it => it.QuotaType == type);
}
