using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;
using Microsoft.Extensions.Logging;
using CounterStrikeSharp.API.Modules.Extensions;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Utils;
using MenuManager;

namespace BlockingZones;

// The open vote is deliberately independent of the bz number-key menu.
public partial class BlockingZonesPlugin : IPmmMenuPainter
{
    private static readonly PluginCapability<IPmmPaintRegistry?> PaintCapability = new("pmm:paint");
    private IPmmPaintRegistry? _paintRegistry;
    private readonly Dictionary<int, List<string>> _voteChoices = new();
    private const string RootOpenVote = "bz-open-vote";
    private IMenu? _openingVoteMenu;
    private int _openingVoteSlot = -1;
    private const int VoteRows = 9;
    private enum OpenMode
    {
        None,
        All,
        OnlyGroup
    }

    private sealed class OpenVoteState
    {
        public readonly Dictionary<ulong, string> Votes = new();
        public readonly Dictionary<int, ulong> SlotIds = new();
        public bool Passed;
    }

    private readonly OpenVoteState _openVote = new();
    private OpenMode _openMode = OpenMode.None;
    private string _openGroup = "";
    private bool _openVoteRegistered;
    private int _openGeneration;

    private void OnOpenVoteHudClick(CCSPlayerController player, CCSCustomHudLayout layout, string buttonId)
    {
        if (!player.IsValid || _layout is not { IsValid: true } || layout.Handle != _layout.Handle) return;
        OnOpenVoteClick(player, buttonId);
    }

    private void RegisterOpenVotePainter()
    {
        try { _paintRegistry = PaintCapability.Get(); } catch { _paintRegistry = null; }
        if (_paintRegistry == null)
        {
            Logger.LogWarning("PMM pmm:paint capability is unavailable; !open custom BZ panel is disabled");
            return;
        }
        _paintRegistry.Add(this);
    }

    public bool TryPaint(CCSPlayerController player, IMenu menu)
    {
        if (!player.IsValid || player.IsBot || player.IsHLTV || player.Slot is < 0 or >= 64) return false;
        if (!ReferenceEquals(menu, _openingVoteMenu) || player.Slot != _openingVoteSlot)
        {
            Close(player);
            return false;
        }
        if (!EnsureLayout()) return false;
        _voteChoices[player.Slot] = VoteChoices();
        DrawOpenVote(player);
        _layout!.SetInputCaptureEnabled(player, true);
        return true;
    }

    public void Close(CCSPlayerController player)
    {
        if (player.Slot is < 0 or >= 64) return;
        if (!_voteChoices.Remove(player.Slot)) return;
        if (player.IsValid && _layout is { IsValid: true })
        {
            _layout.SetInputCaptureEnabled(player, false);
            SetClass(player, RootOpenVote, Hidden, true);
        }
    }

    public bool IsOpen(CCSPlayerController player) =>
        player.IsValid && _layout is { IsValid: true } && _voteChoices.ContainsKey(player.Slot);

    private void RefreshOpenVotePanels()
    {
        if (_layout is not { IsValid: true }) return;
        var choices = VoteChoices();
        foreach (var p in Utilities.GetPlayers())
        {
            if (!IsOpen(p)) continue;
            if (_voteChoices[p.Slot].SequenceEqual(choices)) DrawOpenVote(p);
            else Close(p);
        }
    }

    private void CloseOpenVotePanels()
    {
        foreach (var p in Utilities.GetPlayers())
            if (p.IsValid && _voteChoices.ContainsKey(p.Slot)) Close(p);
        _voteChoices.Clear();
    }

    private List<string> VoteChoices()
    {
        var groups = OpenGroups();
        return groups.Count >= 2 ? ["*", ..groups.Take(VoteRows - 1)] : ["*"];
    }

    private bool DrawOpenVote(CCSPlayerController player)
    {
        if (_layout is not { IsValid: true } || !_voteChoices.TryGetValue(player.Slot, out var choices)) return false;
        int need = VotesNeeded(EligibleVoters());
        SetVar(player, "bz-open-vote-title", "vote_title", T(player, "open.vote_title"));
        SetVar(player, "bz-open-vote-info", "vote_info", T(player, "open.vote_info", ("MAP", _mapName),
            ("COUNT", _items.Count), ("PLAYERS", CountOpenThresholdPlayers())) +
            (_lastRotation == "" || _hideActive || _openMode != OpenMode.None ? "" :
                T(player, "open.vote_closed", ("GROUP", GroupName(player, _lastRotation)))));
        SetVar(player, "bz-open-vote-close-t", "vote_close", T(player, "hud.close"));
        SetVar(player, "bz-open-vote-hint", "vote_hint", T(player, "open.vote_hint", ("NEED", need)));
        _openVote.Votes.TryGetValue(PlayerId(player), out string? selected);
        for (int i = 0; i < VoteRows; i++)
        {
            string id = $"bz-open-vote-{i}";
            if (i >= choices.Count)
            {
                SetClass(player, id, Hidden, true);
                continue;
            }
            string choice = choices[i];
            int votes = _openVote.Votes.Values.Count(v => v == choice);
            SetVar(player, id + "-t", "vote_label", T(player, choice == "*" ? "open.vote_all" : "open.vote_group", ("GROUP", choice)));
            SetVar(player, id + "-n", "vote_count", $"{votes}/{need}");
            SetClass(player, id, "vote-selected", selected == choice);
            SetClass(player, id, Hidden, false);
        }
        SetClass(player, RootOpenVote, Hidden, false);
        return true;
    }

    private void OnOpenVoteClick(CCSPlayerController player, string id)
    {
        if (!_voteChoices.TryGetValue(player.Slot, out var choices)) return;
        if (id == "bz-open-vote-close") { Close(player); return; }
        const string prefix = "bz-open-vote-";
        if (!id.StartsWith(prefix, StringComparison.Ordinal) || !int.TryParse(id.AsSpan(prefix.Length), out int index) ||
            (uint)index >= (uint)choices.Count || _openVote.Passed) return;
        CastOpenVote(player, PlayerId(player), choices[index]);
    }

    // Call once from Load(), after config has been loaded. The caller owns map/reset hooks.
    internal void RegisterOpenVote()
    {
        if (_openVoteRegistered) return;
        AddCommandListener("say", OnOpenVoteSay, HookMode.Post);
        AddCommandListener("say_team", OnOpenVoteSay, HookMode.Post);
        RegisterListener<Listeners.OnCustomHudClicked>(OnOpenVoteHudClick);
        _openVoteRegistered = true;
    }

    private HookResult OnOpenVoteSay(CCSPlayerController? player, CommandInfo info)
    {
        if (player is not { IsValid: true, IsBot: false } || player.IsHLTV) return HookResult.Continue;
        string command = (Cfg.Open?.Command ?? "").Trim();
        if (command.Length == 0) { return HookResult.Continue; }

        string raw = info.GetCommandString.Trim();
        int space = raw.IndexOf(' ');
        string payload = space < 0 ? "" : raw[(space + 1)..].Trim().Trim('"');
        string[] words = payload.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string text = words.Length == 1 ? words[0] : "";
        if (text.Length < 2 || (text[0] != '!' && text[0] != '/') ||
            !string.Equals(text[1..], command, StringComparison.OrdinalIgnoreCase))
            return HookResult.Continue;

        // The listener must not consume the chat line. Defer all PMM work by one frame.
        ulong id = PlayerId(player);
        int slot = player.Slot;
        int generation = _openGeneration;
        Server.NextFrame(() =>
        {
            var current = Utilities.GetPlayerFromSlot(slot);
            if (generation != _openGeneration || current == null || !current.IsValid || current.IsBot || current.IsHLTV || PlayerId(current) != id)
                return;
            OpenVoteCommand(current, id);
        });
        return HookResult.Continue;
    }

    private void OpenVoteCommand(CCSPlayerController player, ulong id)
    {
        if (Cfg.Open == null || string.IsNullOrWhiteSpace(Cfg.Open.Command))
        {
            Chat(player, T(player, "open.disabled"));
            return;
        }

        if (_openVote.Passed)
        {
            Chat(player, OpenResultText(player));
            return;
        }

        int alive = CountOpenThresholdPlayers();
        if (alive < Cfg.Open.MinPlayers)
        {
            Chat(player, T(player, "open.need_players", ("MIN", Cfg.Open.MinPlayers), ("PLAYERS", alive)));
            return;
        }

        if (_menu == null || _paintRegistry == null)
        {
            Chat(player, T(player, "open.no_painter"));
            return;
        }

        RememberPlayer(player, id);
        OpenVoteMenu(player);
    }

    private void OpenVoteMenu(CCSPlayerController player)
    {
        if (_menu == null) return;
        try { CloseView(player); } catch { }
        try { if (_previews.ContainsKey(player.Slot)) StopPreview(player.Slot, false); } catch { }

        if (!EnsureLayout())
        {
            Chat(player, T(player, "open.no_painter"));
            return;
        }
        _menu.CloseMenu(player);
        var menu = _menu.GetMenuForcetype(T(player, "open.vote_title"), MenuType.PanoramaMenu);
        _openingVoteMenu = menu;
        _openingVoteSlot = player.Slot;
        try { menu.Open(player); }
        catch (Exception ex)
        {
            Close(player);
            Logger.LogWarning(ex, "Could not open the BZ voting panel");
        }
        finally
        {
            _openingVoteMenu = null;
            _openingVoteSlot = -1;
        }
        if (!IsOpen(player))
        {
            _menu.CloseMenu(player);
            Chat(player, T(player, "open.no_painter"));
        }
    }

    private void CastOpenVote(CCSPlayerController player, ulong id, string choice)
    {
        if (id == 0 || _openVote.Passed || !VoteChoices().Contains(choice, StringComparer.Ordinal)) return;
        RememberPlayer(player, id);
        if (_openVote.Votes.TryGetValue(id, out string? previous) && previous == choice) return;
        _openVote.Votes[id] = choice;
        string choiceName = choice == "*" ? T(player, "open.all_name") : GroupName(player, choice);
        ChatAll(TVoteMessage(player, choiceName));
        EvaluateOpenVote();
        if (!_openVote.Passed) RefreshOpenVotePanels();
    }

    // Called by roster hooks and after a vote. It never removes votes for death/team changes.
    internal void EvaluateOpenVote(bool apply = true)
    {
        if (_openVote.Passed || _openVote.Votes.Count == 0) return;
        if (CountOpenThresholdPlayers() < Cfg.Open.MinPlayers) return;

        int need = VotesNeeded(EligibleVoters());
        var winner = _openVote.Votes.Values
            .Where(v => v == "*" || OpenGroups().Contains(v, StringComparer.Ordinal))
            .GroupBy(v => v)
            .Select(g => (Choice: g.Key, Count: g.Count()))
            .Where(x => x.Count >= need)
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Choice == "*" ? "" : x.Choice)
            .FirstOrDefault();
        if (winner == default) return;

        _openVote.Passed = true;
        if (winner.Choice == "*")
        {
            _openMode = OpenMode.All;
            _openGroup = "";
        }
        else
        {
            _openMode = OpenMode.OnlyGroup;
            _openGroup = winner.Choice;
        }
        foreach (var p in Utilities.GetPlayers())
            if (p is { IsValid: true, IsBot: false, IsHLTV: false })
                Chat(p, T(p, "open.passed_public", ("CHOICE", winner.Choice == "*" ? T(p, "open.all_name") : GroupName(p, winner.Choice))));
        CloseOpenVotePanels();
        if (apply && !IsWarmup()) ApplyCurrentStates();
    }

    // Call after item edits/deletions/type changes. Invalid group votes are discarded.
    internal void OnVoteItemsChanged()
    {
        var groups = OpenGroups();
        foreach (ulong id in _openVote.Votes.Keys.ToList())
            if (_openVote.Votes[id] != "*" && !groups.Contains(_openVote.Votes[id], StringComparer.Ordinal))
                _openVote.Votes.Remove(id);

        if (_openVote.Passed && _openMode == OpenMode.OnlyGroup && !groups.Contains(_openGroup, StringComparer.Ordinal))
        {
            _openMode = OpenMode.All;
            _openGroup = "";
        }
        RefreshOpenVotePanels();
    }

    // Call on map start/end and unload. This also clears the deferred vote result.
    internal void ResetOpenVote()
    {
        CloseOpenVotePanels();
        _openGeneration++;
        _openVote.Votes.Clear();
        _openVote.SlotIds.Clear();
        _openVote.Passed = false;
        _openMode = OpenMode.None;
        _openGroup = "";
    }

    internal void OnOpenVoteDisconnect(int slot)
    {
        if (Utilities.GetPlayerFromSlot(slot) is { IsValid: true } player) Close(player);
        else _voteChoices.Remove(slot);
        if (_openVote.SlotIds.Remove(slot, out ulong id)) _openVote.Votes.Remove(id);
        EvaluateOpenVote();
        RefreshOpenVotePanels();
    }

    internal void OnOpenVotePlayerChanged(CCSPlayerController? player = null)
    {
        if (player is { IsValid: true, IsBot: false } && !player.IsHLTV) RememberPlayer(player, PlayerId(player));
        EvaluateOpenVote();
        RefreshOpenVotePanels();
    }

    private void RememberPlayer(CCSPlayerController player, ulong id)
    {
        _openVote.SlotIds[player.Slot] = id;
    }

    private ulong PlayerId(CCSPlayerController player) => player.SteamID;

    private int EligibleVoters() => Utilities.GetPlayers().Count(p => p is { IsValid: true, IsHLTV: false } &&
        (Cfg.Open.CountBots || !p.IsBot) && p.Connected == PlayerConnectedState.Connected &&
        (p.IsBot || PlayerId(p) != 0));

    private int CountOpenThresholdPlayers() => Utilities.GetPlayers().Count(p => p is { IsValid: true, IsHLTV: false } &&
        (!p.IsBot || Cfg.Open.CountBots) && p.PawnIsAlive &&
        (p.Team == CsTeam.Terrorist || p.Team == CsTeam.CounterTerrorist));

    private int VotesNeeded(int eligible) => Math.Max(1, (eligible * Cfg.Open.VotePercent + 99) / 100);

    private List<string> OpenGroups() => _items.Where(it => !it.QuotaInfinite && it.QuotaType != "")
        .Select(it => it.QuotaType).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();

    private string OpenResultText(CCSPlayerController? player)
    {
        return _openMode switch
        {
            OpenMode.All => T(player, "open.already_all"),
            OpenMode.OnlyGroup => T(player, "open.already_group", ("GROUP", GroupName(player, _openGroup))),
            _ => T(player, "open.already")
        };
    }

    private void ChatAll(string text)
    {
        foreach (var p in Utilities.GetPlayers())
            if (p is { IsValid: true, IsBot: false, IsHLTV: false }) Chat(p, text);
    }

    private string TVoteMessage(CCSPlayerController voter, string choice)
    {
        return T(voter, "open.vote_public", ("PLAYER", voter.PlayerName ?? "?"), ("CHOICE", choice));
    }

}
