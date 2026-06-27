using CounterStrikeSharp.API.Modules.Utils;
using TrustNetwork.Models;

namespace TrustNetwork.Services;

/// <summary>
/// Builds the colored, multi-line chat blocks shown to admins on connect and
/// in response to the lookup command. Every method returns one string per chat
/// line (CS2 chat has no multi-line message, so we print several lines).
/// </summary>
public static class MessageFormatter
{
    // A compact, recognisable prefix for every line.
    public static string Tag => $" {ChatColors.Blue}[{ChatColors.LightBlue}TrustNet{ChatColors.Blue}]{ChatColors.Default}";

    /// <summary>Pick a chat color for a trust level / score.</summary>
    public static char LevelColor(TrustScore? trust)
    {
        var level = trust?.Level?.ToLowerInvariant();
        return level switch
        {
            "trusted" => ChatColors.Green,
            "neutral" => ChatColors.Lime,
            "caution" => ChatColors.Orange,
            "risky" => ChatColors.Red,
            _ => trust is null ? ChatColors.Grey : ScoreColor(trust.Score),
        };
    }

    private static char ScoreColor(int score) => score switch
    {
        >= 80 => ChatColors.Green,
        >= 55 => ChatColors.Lime,
        >= 30 => ChatColors.Orange,
        _ => ChatColors.Red,
    };

    public static string LevelLabel(TrustScore? trust)
    {
        var level = trust?.Level;
        if (string.IsNullOrEmpty(level)) return "UNKNOWN";
        return level.ToUpperInvariant();
    }

    /// <summary>
    /// The 3–4 row block broadcast to admins when a watched player connects.
    /// </summary>
    public static List<string> BuildConnectLines(string playerName, TrustResponse rep, bool kicked, int minScore)
    {
        var trust = rep.Trust;
        var color = LevelColor(trust);
        var csrep = rep.CsRep;
        var lines = new List<string>(5);

        // Row 1 — header
        lines.Add($"{Tag} {ChatColors.White}{playerName} {ChatColors.Grey}connected");

        // Row 2 — trust + steam profile snapshot
        var score = trust is null ? "?" : trust.Score.ToString();
        var profile = $"{ChatColors.Grey}Steam Lvl {ChatColors.White}{Val(csrep?.SteamLevel)}" +
                      $"{ChatColors.Grey} | {ChatColors.White}{Val(csrep?.Cs2Hours)}h CS2";
        if (csrep?.FaceitLevel is int fl && fl > 0)
            profile += $"{ChatColors.Grey} | {ChatColors.White}FACEIT Lvl {fl}";
        lines.Add($"{Tag} {color}Trust {score}/100 ({LevelLabel(trust)}){ChatColors.Default} {profile}");

        // Row 3 — cross-community punishment summary
        var banColor = rep.ActiveBans > 0 ? ChatColors.Red : ChatColors.Grey;
        lines.Add(
            $"{Tag} {ChatColors.Grey}Network: {banColor}{rep.TotalBans} bans " +
            $"{ChatColors.Grey}({rep.ActiveBans} active){ChatColors.Grey}, " +
            $"{ChatColors.White}{rep.TotalMutes}{ChatColors.Grey} mutes, " +
            $"{ChatColors.White}{rep.TotalReports}{ChatColors.Grey} reports " +
            $"across {ChatColors.White}{rep.CommunityCount}{ChatColors.Grey} communities");

        // Row 4 — only when there is a hard Steam ban flag, or a kick happened
        if (rep.HasSteamBanFlag)
            lines.Add($"{Tag} {ChatColors.Red}⚑ Steam bans: {csrep!.Bans!.Summary}");

        if (kicked)
            lines.Add($"{Tag} {ChatColors.Red}→ Kicked: trust below minimum ({score} < {minScore})");

        return lines;
    }

    /// <summary>
    /// Detailed block returned by !rep / !trust for a single player.
    /// </summary>
    public static List<string> BuildLookupLines(string displayName, ulong steamId64, TrustResponse rep)
    {
        var trust = rep.Trust;
        var color = LevelColor(trust);
        var csrep = rep.CsRep;
        var lines = new List<string>(8);

        var name = !string.IsNullOrWhiteSpace(csrep?.Name) ? csrep!.Name! : displayName;

        // Header
        lines.Add($"{Tag} {ChatColors.Gold}{name} {ChatColors.Grey}({steamId64})");

        // Trust score
        var score = trust is null ? "?" : trust.Score.ToString();
        var prov = trust?.Provisional == true ? $" {ChatColors.Grey}(provisional)" : string.Empty;
        lines.Add($"{Tag} {ChatColors.Grey}Trust score: {color}{score}/100 — {LevelLabel(trust)}{prov}");

        // Steam / FACEIT profile
        lines.Add(
            $"{Tag} {ChatColors.Grey}Steam Lvl {ChatColors.White}{Val(csrep?.SteamLevel)}{ChatColors.Grey} | " +
            $"{ChatColors.White}{Val(csrep?.Cs2Hours)}h{ChatColors.Grey} CS2 | " +
            $"FACEIT {ChatColors.White}Lvl {Val(csrep?.FaceitLevel)} / {Val(csrep?.FaceitElo)} elo{ChatColors.Grey} | " +
            $"Premier {ChatColors.White}{Val(csrep?.PremierElo)}");

        // Steam ban flags
        var flagColor = rep.HasSteamBanFlag ? ChatColors.Red : ChatColors.Green;
        lines.Add($"{Tag} {ChatColors.Grey}Steam bans: {flagColor}{csrep?.Bans?.Summary ?? "unknown"}");

        // Network punishments
        var banColor = rep.ActiveBans > 0 ? ChatColors.Red : ChatColors.Green;
        lines.Add(
            $"{Tag} {ChatColors.Grey}Network: {banColor}{rep.TotalBans} bans{ChatColors.Grey} " +
            $"({rep.ActiveBans} active), {ChatColors.White}{rep.TotalMutes}{ChatColors.Grey} mutes, " +
            $"{ChatColors.White}{rep.TotalReports}{ChatColors.Grey} reports across " +
            $"{ChatColors.White}{rep.CommunityCount}{ChatColors.Grey} communities");

        // Up to 3 most relevant active community bans (reason · community)
        var activeBans = rep.Communities?.Values
            .SelectMany(c => (c.Bans ?? new List<Punishment>())
                .Where(b => b.IsActive)
                .Select(b => (Ban: b, Community: c.Community?.Title ?? c.Community?.Id ?? "?")))
            .Take(3)
            .ToList();

        if (activeBans is { Count: > 0 })
        {
            foreach (var (ban, community) in activeBans)
            {
                var perm = ban.IsPermanent ? "permanent" : "temporary";
                lines.Add($"{Tag} {ChatColors.Red}• {ban.Reason ?? "ban"} {ChatColors.Grey}({perm}) — {community}");
            }
        }

        return lines;
    }

    private static string Val(int? v) => v?.ToString() ?? "?";
}
