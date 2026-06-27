using System.Text;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Cvars.Validators;
using CounterStrikeSharp.API.Modules.Entities;
using CounterStrikeSharp.API.Modules.Utils;
using Microsoft.Extensions.Logging;
using TrustNetwork.Models;
using TrustNetwork.Services;

namespace TrustNetwork;

public sealed class TrustNetworkPlugin : BasePlugin
{
    public override string ModuleName => "TrustNetwork";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "CSSPanel";
    public override string ModuleDescription =>
        "Cross-community trust/reputation checks on connect (kick low-trust players, notify admins, /rep lookup).";

    private readonly TrustApiClient _api = new();

    // -------------------------------------------------------------------------
    // ConVars — everything is driven from here so servers can tune it live in
    // server.cfg / the console with no plugin edits.
    // -------------------------------------------------------------------------

    /// <summary>Base URL of the trust platform API. Defaults to the hosted CSSPanel network.</summary>
    public readonly FakeConVar<string> CvUrl =
        new("css_trust_url", "Trust platform API base URL.", "https://rep.csspanel.dev");

    /// <summary>Kick players whose trust score is below this value. 0 disables score-based kicking.</summary>
    public readonly FakeConVar<int> CvMinScore =
        new("css_trust_min_score", "Kick players with a trust score below this (1-100). 0 = disabled.",
            0, ConVarFlags.FCVAR_NONE, new RangeValidator<int>(0, 100));

    /// <summary>Kick any player that has at least one ACTIVE ban anywhere on the network.</summary>
    public readonly FakeConVar<bool> CvKickOnActiveBan =
        new("css_trust_kick_on_active_ban", "Kick players with any ACTIVE network ban, regardless of score.", false);

    /// <summary>Only act on a player when at least this many communities returned data (avoids acting on thin data).</summary>
    public readonly FakeConVar<int> CvMinCommunities =
        new("css_trust_min_communities", "Only kick when at least this many communities reported data. 0 = always.",
            0, ConVarFlags.FCVAR_NONE, new RangeValidator<int>(0, 128));

    /// <summary>Message shown to a kicked player.</summary>
    public readonly FakeConVar<string> CvKickMessage =
        new("css_trust_kick_message", "Reason shown to kicked players.", "You are not allowed to join this server.");

    /// <summary>Whether to broadcast the connect summary to admins.</summary>
    public readonly FakeConVar<bool> CvAdminNotify =
        new("css_trust_admin_notify", "Send a connect summary to online admins.", true);

    /// <summary>Permission flag that defines an "admin" (notifications + command access). "*" = everyone.</summary>
    public readonly FakeConVar<string> CvAdminFlag =
        new("css_trust_admin_flag", "Flag required to receive notifications / run the command (\"*\" = everyone).",
            "@css/generic");

    /// <summary>Players with this flag are never kicked by the trust check.</summary>
    public readonly FakeConVar<string> CvImmunityFlag =
        new("css_trust_immunity_flag", "Players with this flag bypass the kick check.", "@css/ban");

    /// <summary>HTTP request timeout in seconds.</summary>
    public readonly FakeConVar<int> CvTimeout =
        new("css_trust_timeout", "HTTP request timeout in seconds.",
            5, ConVarFlags.FCVAR_NONE, new RangeValidator<int>(1, 30));

    // -------------------------------------------------------------------------

    public override void Load(bool hotReload)
    {
        RegisterListener<Listeners.OnClientAuthorized>(OnClientAuthorized);
        Logger.LogInformation("TrustNetwork loaded — platform: {Url}", CvUrl.Value);
    }

    public override void Unload(bool hotReload) => _api.Dispose();

    // -------------------------------------------------------------------------
    // On connect: look the player up and act on the result.
    // -------------------------------------------------------------------------

    private void OnClientAuthorized(int slot, SteamID steamId)
    {
        // Nothing to do? Don't waste an API call on every connect.
        if (!CvAdminNotify.Value && !KickingEnabled) return;

        var player = Utilities.GetPlayerFromSlot(slot);
        if (player is null || !player.IsValid || player.IsBot || player.IsHLTV) return;

        var steam64 = steamId.SteamId64;
        if (steam64 == 0) return;

        var name = player.PlayerName;
        var immune = HasPermission(player, CvImmunityFlag.Value);

        // Snapshot convar values; the worker thread must not touch game state.
        var url = CvUrl.Value;
        var timeout = CvTimeout.Value;

        Task.Run(async () =>
        {
            var rep = await _api.GetPlayerAsync(url, steam64, timeout);
            // Marshal back to the main game thread before touching anything.
            Server.NextFrame(() => OnReputationReady(slot, steam64, name, immune, rep));
        });
    }

    private void OnReputationReady(int slot, ulong steam64, string name, bool immune, TrustResponse? rep)
    {
        var player = Utilities.GetPlayerFromSlot(slot);
        var stillConnected = player is not null && player.IsValid && !player.IsBot &&
                             player.Connected == PlayerConnectedState.Connected;

        if (rep is null)
        {
            Logger.LogInformation("TrustNetwork: no data for {Name} ({SteamId}) — leaving them alone.", name, steam64);
            return; // fail open: never punish on an API failure
        }

        var kicked = false;
        if (!immune && stillConnected && ShouldKick(rep))
        {
            var reason = Sanitize(CvKickMessage.Value);
            var userId = player!.UserId ?? -1;
            if (userId >= 0)
            {
                Server.ExecuteCommand($"kickid {userId} \"{reason}\"");
                kicked = true;
                Logger.LogInformation("TrustNetwork: kicked {Name} ({SteamId}) — trust {Score}, {ActiveBans} active bans.",
                    name, steam64, rep.Trust?.Score, rep.ActiveBans);
            }
        }

        if (CvAdminNotify.Value)
            NotifyAdmins(MessageFormatter.BuildConnectLines(name, rep, kicked, CvMinScore.Value));
    }

    /// <summary>True when at least one kick rule is active (score gate or active-ban gate).</summary>
    private bool KickingEnabled => CvMinScore.Value > 0 || CvKickOnActiveBan.Value;

    private bool ShouldKick(TrustResponse rep)
    {
        if (rep.CommunityCount < CvMinCommunities.Value) return false;
        if (CvKickOnActiveBan.Value && rep.ActiveBans > 0) return true;

        var min = CvMinScore.Value;
        if (min <= 0) return false;
        return rep.Trust is not null && rep.Trust.Score < min;
    }

    // -------------------------------------------------------------------------
    // Command: !rep / !trust / css_rep / css_trust [<name|#userid|steamid64>]
    // -------------------------------------------------------------------------

    [ConsoleCommand("css_rep", "Look up a player's TrustNetwork reputation.")]
    [ConsoleCommand("css_trust", "Look up a player's TrustNetwork reputation.")]
    [CommandHelper(minArgs: 0, usage: "<name|#userid|steamid64>", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    public void OnTrustCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (caller is not null && !HasPermission(caller, CvAdminFlag.Value))
        {
            command.ReplyToCommand($"{MessageFormatter.Tag} {ChatColors.Red}You don't have permission to use this command.");
            return;
        }

        var arg = command.ArgCount > 1 ? command.GetArg(1).Trim() : string.Empty;
        ulong targetSteam;
        string targetName;

        if (string.IsNullOrEmpty(arg))
        {
            if (caller is null)
            {
                command.ReplyToCommand("Usage: css_rep <name|#userid|steamid64>");
                return;
            }
            targetSteam = caller.AuthorizedSteamID?.SteamId64 ?? caller.SteamID;
            targetName = caller.PlayerName;
        }
        else if (!TryResolveTarget(arg, out targetSteam, out targetName))
        {
            command.ReplyToCommand($"{MessageFormatter.Tag} {ChatColors.Red}No player matched \"{arg}\". " +
                                   $"Use a name, #userid, or a 17-digit SteamID64.");
            return;
        }

        if (targetSteam == 0)
        {
            command.ReplyToCommand($"{MessageFormatter.Tag} {ChatColors.Red}Could not resolve a SteamID for that player.");
            return;
        }

        var callerSlot = caller?.Slot;
        command.ReplyToCommand($"{MessageFormatter.Tag} {ChatColors.Grey}Looking up {ChatColors.White}{targetName}{ChatColors.Grey}…");

        var url = CvUrl.Value;
        var timeout = CvTimeout.Value;

        Task.Run(async () =>
        {
            var rep = await _api.GetPlayerAsync(url, targetSteam, timeout);
            Server.NextFrame(() =>
            {
                if (rep is null)
                {
                    Respond(callerSlot,
                        new[] { $"{MessageFormatter.Tag} {ChatColors.Red}No reputation data found for {targetName}." });
                    return;
                }
                Respond(callerSlot, MessageFormatter.BuildLookupLines(targetName, targetSteam, rep));
            });
        });
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static bool TryResolveTarget(string arg, out ulong steamId, out string name)
    {
        steamId = 0;
        name = arg;

        // Raw SteamID64 (17 digits, above the SteamID64 base) — works for offline players.
        if (arg.Length == 17 && ulong.TryParse(arg, out var sid) && sid > 76561197960265728UL)
        {
            steamId = sid;
            return true;
        }

        // #userid
        if (arg.StartsWith('#') && int.TryParse(arg.AsSpan(1), out var userid))
        {
            var byId = Utilities.GetPlayerFromUserid(userid);
            if (byId is { IsValid: true, IsBot: false })
            {
                steamId = byId.AuthorizedSteamID?.SteamId64 ?? byId.SteamID;
                name = byId.PlayerName;
                return steamId != 0;
            }
            return false;
        }

        // Name (case-insensitive substring, first connected match)
        var match = Utilities.GetPlayers().FirstOrDefault(p =>
            p is { IsValid: true, IsBot: false, IsHLTV: false } &&
            p.PlayerName.Contains(arg, StringComparison.OrdinalIgnoreCase));

        if (match is not null)
        {
            steamId = match.AuthorizedSteamID?.SteamId64 ?? match.SteamID;
            name = match.PlayerName;
            return steamId != 0;
        }

        return false;
    }

    private void NotifyAdmins(IReadOnlyList<string> lines)
    {
        foreach (var admin in Utilities.GetPlayers())
        {
            if (admin is not { IsValid: true, IsBot: false, IsHLTV: false }) continue;
            if (admin.Connected != PlayerConnectedState.Connected) continue;
            if (!HasPermission(admin, CvAdminFlag.Value)) continue;

            foreach (var line in lines) admin.PrintToChat(line);
        }
    }

    private void Respond(int? slot, IReadOnlyList<string> lines)
    {
        if (slot is null)
        {
            foreach (var line in lines) Server.PrintToConsole(StripColors(line));
            return;
        }

        var player = Utilities.GetPlayerFromSlot(slot.Value);
        if (player is null || !player.IsValid || player.Connected != PlayerConnectedState.Connected) return;

        foreach (var line in lines) player.PrintToChat(line);
    }

    private static bool HasPermission(CCSPlayerController player, string flag)
    {
        if (string.IsNullOrWhiteSpace(flag)) return false;
        flag = flag.Trim();
        return flag == "*" || AdminManager.PlayerHasPermissions(player, flag);
    }

    /// <summary>Strip a kick reason of characters that would break the quoted console command.</summary>
    private static string Sanitize(string s) =>
        string.IsNullOrWhiteSpace(s)
            ? "You are not allowed to join this server."
            : s.Replace("\"", string.Empty).Replace("\n", " ").Replace("\r", " ").Trim();

    /// <summary>Remove chat color control characters for clean console output.</summary>
    private static string StripColors(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
            if (c >= ' ') sb.Append(c);
        return sb.ToString().Trim();
    }
}
