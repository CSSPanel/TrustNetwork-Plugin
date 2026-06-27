using System.Text.Json.Serialization;

namespace TrustNetwork.Models;

/// <summary>
/// Top-level response from <c>GET {platform}/players/{steamid64}</c>.
/// Mirrors the TrustNetwork API (https://github.com/CSSPanel/TrustNetwork).
/// Only the fields the plugin actually uses are mapped; the rest are ignored.
/// </summary>
public sealed class TrustResponse
{
    [JsonPropertyName("steamid")] public string? SteamId { get; set; }
    [JsonPropertyName("csrep")] public CsRep? CsRep { get; set; }

    /// <summary>Per-community results, keyed by community id (e.g. "bans.example.com").</summary>
    [JsonPropertyName("communities")] public Dictionary<string, CommunityEntry>? Communities { get; set; }

    [JsonPropertyName("trust")] public TrustScore? Trust { get; set; }
    [JsonPropertyName("fetchedAt")] public string? FetchedAt { get; set; }

    // ----- Convenience aggregates (computed from the raw payload) -----

    [JsonIgnore] public int CommunityCount => Communities?.Count ?? 0;

    [JsonIgnore] public int TotalReports => Communities?.Values.Sum(c => c.Reports) ?? 0;

    [JsonIgnore] public int TotalBans => Communities?.Values.Sum(c => c.Bans?.Count ?? 0) ?? 0;

    [JsonIgnore]
    public int ActiveBans => Communities?.Values
        .Sum(c => c.Bans?.Count(b => b.IsActive) ?? 0) ?? 0;

    [JsonIgnore] public int TotalMutes => Communities?.Values.Sum(c => c.Mutes?.Count ?? 0) ?? 0;

    [JsonIgnore]
    public int ActiveMutes => Communities?.Values
        .Sum(c => c.Mutes?.Count(m => m.IsActive) ?? 0) ?? 0;

    /// <summary>True if csrep reports a hard Steam-level ban flag (VAC / game / community / faceit / economy).</summary>
    [JsonIgnore] public bool HasSteamBanFlag => CsRep?.Bans?.HasAnyFlag ?? false;
}

public sealed class CsRep
{
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("avatar")] public string? Avatar { get; set; }
    [JsonPropertyName("steam_level")] public int? SteamLevel { get; set; }
    [JsonPropertyName("steam_created_at")] public string? SteamCreatedAt { get; set; }
    [JsonPropertyName("cs2_hours")] public int? Cs2Hours { get; set; }
    [JsonPropertyName("inventory_value")] public double? InventoryValue { get; set; }
    [JsonPropertyName("faceit_level")] public int? FaceitLevel { get; set; }
    [JsonPropertyName("faceit_elo")] public int? FaceitElo { get; set; }
    [JsonPropertyName("premier_elo")] public int? PremierElo { get; set; }
    [JsonPropertyName("trust_rating")] public double? TrustRating { get; set; }
    [JsonPropertyName("bans")] public CsRepBans? Bans { get; set; }
}

public sealed class CsRepBans
{
    [JsonPropertyName("vac")] public bool Vac { get; set; }
    [JsonPropertyName("game")] public bool Game { get; set; }
    [JsonPropertyName("faceit")] public bool Faceit { get; set; }
    [JsonPropertyName("economy")] public bool Economy { get; set; }
    [JsonPropertyName("community")] public bool Community { get; set; }
    [JsonPropertyName("overwatch")] public bool Overwatch { get; set; }
    [JsonPropertyName("days_since_last_ban")] public int? DaysSinceLastBan { get; set; }

    [JsonIgnore] public bool HasAnyFlag => Vac || Game || Faceit || Economy || Community;

    /// <summary>Short human list of the active flags, e.g. "VAC, Game ban".</summary>
    [JsonIgnore]
    public string Summary
    {
        get
        {
            var flags = new List<string>(5);
            if (Vac) flags.Add("VAC");
            if (Game) flags.Add("Game ban");
            if (Community) flags.Add("Community");
            if (Faceit) flags.Add("FACEIT");
            if (Economy) flags.Add("Economy");
            return flags.Count == 0 ? "none" : string.Join(", ", flags);
        }
    }
}

public sealed class CommunityEntry
{
    [JsonPropertyName("community")] public CommunityInfo? Community { get; set; }
    [JsonPropertyName("reports")] public int Reports { get; set; }
    [JsonPropertyName("bans")] public List<Punishment>? Bans { get; set; }
    [JsonPropertyName("mutes")] public List<Punishment>? Mutes { get; set; }
}

public sealed class CommunityInfo
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("url")] public string? Url { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
}

public sealed class Punishment
{
    [JsonPropertyName("reason")] public string? Reason { get; set; }

    /// <summary>Minutes; 0 = permanent.</summary>
    [JsonPropertyName("duration")] public long Duration { get; set; }

    /// <summary>ACTIVE / UNBANNED / EXPIRED.</summary>
    [JsonPropertyName("status")] public string? Status { get; set; }

    /// <summary>Only present on mutes: GAG / MUTE / SILENCE.</summary>
    [JsonPropertyName("type")] public string? Type { get; set; }

    [JsonIgnore]
    public bool IsActive => string.Equals(Status, "ACTIVE", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore] public bool IsPermanent => Duration == 0;
}

public sealed class TrustScore
{
    [JsonPropertyName("score")] public int Score { get; set; }

    /// <summary>"trusted" | "neutral" | "caution" | "risky".</summary>
    [JsonPropertyName("level")] public string? Level { get; set; }

    [JsonPropertyName("provisional")] public bool Provisional { get; set; }
}
