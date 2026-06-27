# TrustNetwork — CS2 CounterStrikeSharp plugin

A turnkey [CounterStrikeSharp](https://docs.cssharp.dev) plugin that wires your CS2
server into the [**Trust Network**](https://github.com/CSSPanel/TrustNetwork) — a
cross-community reputation system. On every connect it looks the player up against
the network (bans, mutes and reports gathered from every participating community,
blended with their [csrep.gg](https://csrep.gg) profile into a single **0–100 trust
score**) and acts on the result:

- 🚫 **Auto-kick** players whose trust score is below a threshold you choose (or who carry an active network ban).
- 📢 **Notify admins** in chat with a colored, multi-row summary every time someone joins.
- 🔎 **`!rep` / `!trust` command** to look up any player on demand.

Everything is driven by **ConVars**, so you can point it at the hosted network
(`rep.csspanel.dev`) or your own self-hosted instance, and tune the behaviour live
from `server.cfg` or the console — no recompiling.

---

## Requirements

- A CS2 server with **[Metamod:Source](https://www.sourcemm.net/)** + **[CounterStrikeSharp](https://docs.cssharp.dev/docs/guides/getting-started.html)** installed.
- This plugin is built against **CounterStrikeSharp API `1.0.369`** (targets **.NET 10**). If your CSS build is older/newer, bump the `Version` in [`TrustNetwork.csproj`](TrustNetwork.csproj) to match and rebuild.

---

## Install

### Option A — download a release

1. Grab the latest `TrustNetwork-vX.Y.Z.zip` from the [releases](../../releases).
2. Extract it into your server's **`game/csgo/`** folder — the zip already contains the
   `addons/counterstrikesharp/plugins/TrustNetwork/` layout, so you end up with:
   ```
   game/csgo/addons/counterstrikesharp/plugins/TrustNetwork/TrustNetwork.dll
   ```
3. Restart the server (or `css_plugins load TrustNetwork`).

> Releases are built automatically by GitHub Actions whenever a `v*` tag is pushed.

### Option B — build from source

```bash
git clone https://github.com/CSSPanel/TrustNetwork-Plugin
cd TrustNetwork-Plugin
dotnet build -c Release
```

The compiled plugin is at `bin/Release/net10.0/TrustNetwork.dll`. Copy it into:

```
addons/counterstrikesharp/plugins/TrustNetwork/TrustNetwork.dll
```

> Only `TrustNetwork.dll` is needed — the CounterStrikeSharp API is provided by the
> runtime and is intentionally **not** bundled.

Confirm it loaded:

```
css_plugins list
```

---

## Quick start

Add to `game/csgo/cfg/server.cfg` (or any cfg that runs on boot):

```cfg
// Use the hosted CSSPanel network (this is also the default)
css_trust_url "https://rep.csspanel.dev"

// Kick anyone joining with a trust score below 40 (set 0 to disable kicking)
css_trust_min_score 40

// Show the colored connect summary to admins
css_trust_admin_notify true
```

That's it. Low-trust players get kicked with *"You are not allowed to join this
server."*, and your admins see a summary for everyone who connects.

> **Heads up:** start with `css_trust_min_score 0` (kicking off) and just watch the
> admin notifications for a while to get a feel for the scores your population
> produces before you turn on auto-kick. The trust model is still **provisional**.

---

## ConVars

| ConVar | Default | Description |
|---|---|---|
| `css_trust_url` | `https://rep.csspanel.dev` | Base URL of the trust platform API. Point this at your own self-hosted Trust Network if you run one. |
| `css_trust_min_score` | `0` | Kick players whose trust score is **below** this (1–100). `0` disables score-based kicking. Example: `40` kicks anyone under 40. |
| `css_trust_kick_on_active_ban` | `false` | Kick any player who has **at least one ACTIVE ban** anywhere on the network, regardless of their score. |
| `css_trust_min_communities` | `0` | Only kick when **at least this many** communities returned data — avoids acting on thin/empty lookups. `0` = act regardless. |
| `css_trust_kick_message` | `You are not allowed to join this server.` | The reason shown to a kicked player. |
| `css_trust_admin_notify` | `true` | Broadcast the colored connect summary to online admins. |
| `css_trust_admin_flag` | `@css/generic` | Permission flag that defines an "admin" — who receives notifications **and** who may run the command. Use `*` for everyone. |
| `css_trust_immunity_flag` | `@css/ban` | Players holding this flag are **never** kicked by the trust check (keep your admins safe). |
| `css_trust_timeout` | `5` | How long (seconds, 1–30) to wait for the API to answer before giving up. On timeout the lookup is treated as "no data" and the player is **let in** (fail-open), so a slow/down API never blocks joins. Raise it if your host has high latency to the platform. |

> ConVars are read **live** — change them in the console any time and the next
> connect/lookup uses the new value. No reload needed.
>
> If `css_trust_admin_notify` is off **and** no kick rule is set
> (`css_trust_min_score 0` + `css_trust_kick_on_active_ban 0`), the plugin does
> nothing on connect and skips the API call entirely — so there's no separate
> on/off master switch to manage.

### Recommended setups

**Watch-only (no kicking) — good for the first week**
```cfg
css_trust_min_score 0
css_trust_kick_on_active_ban false
css_trust_admin_notify true
```

**Block obvious bad actors only**
```cfg
css_trust_min_score 0
css_trust_kick_on_active_ban true   // only kick players with an ACTIVE network ban
css_trust_min_communities 1         // ...and only if at least one community reported it
```

**Strict trust gate**
```cfg
css_trust_min_score 50
css_trust_kick_on_active_ban true
css_trust_kick_message "Your trust score is too low to play here. Appeal at discord.gg/yourserver"
```

---

## The lookup command

Available as **`!rep`**, **`!trust`**, **`/rep`**, **`/trust`** in chat, and
**`css_rep`** / **`css_trust`** in the console. Requires the `css_trust_admin_flag`
permission (default `@css/generic`).

```
!rep                     // look yourself up
!rep <name>              // partial, case-insensitive name match of a connected player
!rep #<userid>           // by userid (see `status` in console)
!rep 76561198869203626   // by raw SteamID64 — works even for offline players
```

The reply is a colored, multi-row block: trust score + level, Steam level / CS2
hours / FACEIT, Steam ban flags (VAC / game / community / FACEIT / economy), and the
cross-community totals (bans / mutes / reports across N communities), plus a few of
the most relevant active bans.

---

## What the admin connect message looks like

When a player connects (and `css_trust_admin_notify` is on), online admins see
something like:

```
[TrustNet] ShiNxz/> connected
[TrustNet] Trust 24/100 (RISKY) | Steam Lvl 12 | 340h CS2 | FACEIT Lvl 3
[TrustNet] Network: 1 bans (1 active), 5 mutes, 10 reports across 3 communities
[TrustNet] ⚑ Steam bans: VAC, Game ban
[TrustNet] → Kicked: trust below minimum (24 < 40)
```

Colors track the trust level — **green** (trusted), **lime** (neutral), **orange**
(caution), **red** (risky) — so admins can triage at a glance. The Steam-ban and
"Kicked" rows only appear when relevant.

---

## How it works

1. On `OnClientAuthorized` (when Steam validates the player) the plugin reads the
   SteamID64 and fires an **async** HTTP lookup to `{css_trust_url}/players/{steamid}`.
2. The networking happens off the game thread; the result is marshalled back via
   `Server.NextFrame` before anything touches the game.
3. If the score/ban rules say so — and the player isn't immune — they're kicked with
   `kickid`. Admins are then notified with the summary.
4. **Fail-open:** if the API is unreachable, times out, or returns no data, the
   player is **never** kicked. Reputation enforcement should never break joining.

The plugin is a thin client over the public API — no API key required. See the
[Trust Network API docs](https://github.com/CSSPanel/TrustNetwork) for the full
response schema and the trust-score model.

---

## Self-hosting the network

Want full control over which communities feed your server? Run your own Trust
Network instance (see the [main repo](https://github.com/CSSPanel/TrustNetwork) —
"Self-host with your own selected communities") and point the plugin at it:

```cfg
css_trust_url "https://rep.yourdomain.com"
```

The API contract is identical, so nothing else changes.

---

## Troubleshooting

| Symptom | Fix |
|---|---|
| Plugin won't load | Check `css_plugins list`; confirm your CounterStrikeSharp version matches the `CounterStrikeSharp.API` version in the csproj, then rebuild. |
| No admin messages | Make sure those admins hold `css_trust_admin_flag` (default `@css/generic`) in `addons/counterstrikesharp/configs/admins.json`, and `css_trust_admin_notify 1`. Use `*` to broadcast to everyone. |
| Nobody gets kicked | `css_trust_min_score` must be `> 0` (and the player's score below it), or enable `css_trust_kick_on_active_ban`. Remember admins with the immunity flag are skipped. |
| Admins getting kicked | Give them the `css_trust_immunity_flag` flag (default `@css/ban`). |
| Lookups feel slow / time out | Raise `css_trust_timeout` (e.g. `10`). Results are still cached ~12h by the platform, so repeat lookups are fast. |

---

## Project layout

```
  TrustNetwork.csproj          .NET 10 project, references CounterStrikeSharp.API
  TrustNetworkPlugin.cs        main plugin: convars, connect hook, kick, notify, command
  Models/TrustModels.cs        typed DTOs for the API response (+ aggregates)
  Services/
    TrustApiClient.cs          async HttpClient wrapper (fail-open)
    MessageFormatter.cs        colored multi-line chat blocks
```

## License

MIT.
