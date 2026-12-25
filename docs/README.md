# TK Packages — Design Docs Index

`docs/specs` and `docs/plans` are the committed, referenceable home for all package design docs going forward, superseding the old gitignored `.superpowers/` location.

- **specs** — design records / feature specs (the "what" and "why").
- **plans** — step-by-step implementation plans (the "how").

Some packages have only a plan: for those, the plan *is* the design record (a separate retroactive spec was intentionally not written).

## Per-package docs

| Package | Spec | Plan |
| --- | --- | --- |
| core / toolbar | — (plan is the design record) | [`plans/2026-07-03-tk-packages-v1.md`](plans/2026-07-03-tk-packages-v1.md) |
| iap | — (plan is the design record) | [`plans/2026-07-04-tk-iap-v1.md`](plans/2026-07-04-tk-iap-v1.md) |
| ads | [`specs/2026-07-04-tk-ads-design.md`](specs/2026-07-04-tk-ads-design.md) | [`plans/2026-07-04-tk-ads-v1.md`](plans/2026-07-04-tk-ads-v1.md) |
| remoteconfig | [`specs/2026-07-05-tk-remoteconfig-design.md`](specs/2026-07-05-tk-remoteconfig-design.md) | [`plans/2026-07-05-tk-remoteconfig-v1.md`](plans/2026-07-05-tk-remoteconfig-v1.md) |
| maintenance / refresh pass | — | [`plans/2026-07-05-tk-refresh-pass.md`](plans/2026-07-05-tk-refresh-pass.md) |
| analytics | [`specs/2026-07-05-tk-analytics-design.md`](specs/2026-07-05-tk-analytics-design.md) | [`plans/2026-07-05-tk-analytics-v1.md`](plans/2026-07-05-tk-analytics-v1.md) |
| notification | [`specs/2026-07-05-tk-notification-design.md`](specs/2026-07-05-tk-notification-design.md) | [`plans/2026-07-05-tk-notification-v1.md`](plans/2026-07-05-tk-notification-v1.md) |
| localization | [`specs/2026-07-05-tk-localization-design.md`](specs/2026-07-05-tk-localization-design.md) | [`plans/2026-07-05-tk-localization-v1.md`](plans/2026-07-05-tk-localization-v1.md) |
| audio | [`specs/2026-07-07-tk-audio-design.md`](specs/2026-07-07-tk-audio-design.md) | [`plans/2026-07-07-tk-audio-v1.md`](plans/2026-07-07-tk-audio-v1.md) |
| core 0.3.0 (tab bar) | — (plan is the design record) | [`plans/2026-07-07-tk-core-tabbar-v0.3.0.md`](plans/2026-07-07-tk-core-tabbar-v0.3.0.md) |
| core 0.4.0 (animated tab presenter) | [`specs/2026-07-07-tk-core-animated-tab-presenter-design.md`](specs/2026-07-07-tk-core-animated-tab-presenter-design.md) | [`plans/2026-07-07-tk-core-v0.4.0-animated-presenter.md`](plans/2026-07-07-tk-core-v0.4.0-animated-presenter.md) |
| audio 0.2.0 (SFX control + editor authoring) | [`specs/2026-07-08-tk-audio-v0.2-design.md`](specs/2026-07-08-tk-audio-v0.2-design.md) | [`plans/2026-07-08-tk-audio-v0.2.md`](plans/2026-07-08-tk-audio-v0.2.md) |
| audio 0.3.0 (music/settings polish) | [`specs/2026-07-08-tk-audio-v0.3-design.md`](specs/2026-07-08-tk-audio-v0.3-design.md) | [`plans/2026-07-08-tk-audio-v0.3.md`](plans/2026-07-08-tk-audio-v0.3.md) |
| haptics | [`specs/2026-07-08-tk-haptics-design.md`](specs/2026-07-08-tk-haptics-design.md) | [`plans/2026-07-08-tk-haptics-v1.md`](plans/2026-07-08-tk-haptics-v1.md) |
| core 0.5.0 (startup settings) | [`specs/2026-07-22-tk-core-v0.5-startup-settings-design.md`](specs/2026-07-22-tk-core-v0.5-startup-settings-design.md) | [`plans/2026-07-22-tk-core-v0.5.md`](plans/2026-07-22-tk-core-v0.5.md) |
| haptics 0.1.1 (.androidlib / VIBRATE permission) | — (plan is the design record) | [`plans/2026-07-22-tk-haptics-v0.1.1.md`](plans/2026-07-22-tk-haptics-v0.1.1.md) |
| core 0.6.0 (transition curtain) | [`specs/2026-07-23-tk-core-v0.6-transition-curtain-design.md`](specs/2026-07-23-tk-core-v0.6-transition-curtain-design.md) | [`plans/2026-07-23-tk-core-v0.6.md`](plans/2026-07-23-tk-core-v0.6.md) |
| haptics 0.2.0 (usage classification) | [`specs/2026-07-23-tk-haptics-v0.2-design.md`](specs/2026-07-23-tk-haptics-v0.2-design.md) | [`plans/2026-07-23-tk-haptics-v0.2.md`](plans/2026-07-23-tk-haptics-v0.2.md) |
| core 0.7.0 (pre-covered boot) | [`specs/2026-07-24-tk-core-v0.7-pre-covered-boot-design.md`](specs/2026-07-24-tk-core-v0.7-pre-covered-boot-design.md) | [`plans/2026-07-24-tk-core-v0.7.md`](plans/2026-07-24-tk-core-v0.7.md) |
| energy | [`specs/2026-07-25-tk-energy-design.md`](specs/2026-07-25-tk-energy-design.md) | [`plans/2026-07-25-tk-energy-v0.1.md`](plans/2026-07-25-tk-energy-v0.1.md) |
| core 0.8.0 (what PuzzleHub needs) | [`specs/2026-11-03-tk-core-v0.8-design.md`](specs/2026-11-03-tk-core-v0.8-design.md) | [`plans/2026-11-03-tk-core-v0.8.md`](plans/2026-11-03-tk-core-v0.8.md) |
| core 0.9.0 (safe area fitter) | [`specs/2026-11-06-tk-core-v0.9-design.md`](specs/2026-11-06-tk-core-v0.9-design.md) | [`plans/2026-11-06-tk-core-v0.9.md`](plans/2026-11-06-tk-core-v0.9.md) |
| core 0.10.0 (view pool) | [`specs/2026-11-07-tk-core-v0.10-design.md`](specs/2026-11-07-tk-core-v0.10-design.md) | [`plans/2026-11-07-tk-core-v0.10.md`](plans/2026-11-07-tk-core-v0.10.md) |
| iap 0.1.3 (a product's items applied once) | — (plan is the design record) | [`plans/2026-12-10-tk-iap-v0.1.3.md`](plans/2026-12-10-tk-iap-v0.1.3.md) |
| audio 0.4.2 (music stops, pauses and ends as it says) | — (plan is the design record) | [`plans/2026-12-10-tk-audio-v0.4.2.md`](plans/2026-12-10-tk-audio-v0.4.2.md) |
| core 0.11.0 (review fixes: popups, logs, level loop) | — (plan is the design record) | [`plans/2026-12-10-tk-core-v0.11.md`](plans/2026-12-10-tk-core-v0.11.md) |
| ads 0.2.1 (a load gate that opens during the session) | — (plan is the design record) | [`plans/2026-12-10-tk-ads-v0.2.1.md`](plans/2026-12-10-tk-ads-v0.2.1.md) |
| ads 0.2.2 (a failed banner load retried without hiding a live banner) | — (plan is the design record) | [`plans/2026-12-10-tk-ads-v0.2.2.md`](plans/2026-12-10-tk-ads-v0.2.2.md) |
| localization 0.2.0 (direction from content, Unity's device language, RTLTMPro notice) | — (plan is the design record) | [`plans/2026-12-10-tk-localization-v0.2.md`](plans/2026-12-10-tk-localization-v0.2.md) |
| notification 0.2.1 (a bad quiet-hours window, one failing request, a UTC fire time) | — (plan is the design record) | [`plans/2026-12-10-tk-notification-v0.2.1.md`](plans/2026-12-10-tk-notification-v0.2.1.md) |
| toolbar 0.1.1 + energy 0.1.1 (no project save on Play exit; clock-back docs) | — (plan is the design record) | [`plans/2026-12-10-tk-toolbar-energy-v0.1.1.md`](plans/2026-12-10-tk-toolbar-energy-v0.1.1.md) |
| haptics 0.2.1 (iOS devices without haptics report it) | — (plan is the design record) | [`plans/2026-12-10-tk-haptics-v0.2.1.md`](plans/2026-12-10-tk-haptics-v0.2.1.md) |
| iap 0.2.0 (an event for a deferred purchase) | — (plan is the design record) | [`plans/2026-12-15-tk-iap-v0.2.0.md`](plans/2026-12-15-tk-iap-v0.2.0.md) |
| iap 0.2.1 (retry a failed initialization) | — (plan is the design record) | [`plans/2026-12-16-tk-iap-v0.2.1.md`](plans/2026-12-16-tk-iap-v0.2.1.md) |
| ads 0.2.3 (a bound on a full-screen show, a reward after hidden) | — (plan is the design record) | [`plans/2026-12-22-tk-ads-v0.2.3.md`](plans/2026-12-22-tk-ads-v0.2.3.md) |
| localization 0.3.0 (a change of language that can be awaited, back to the device's language) | — (plan is the design record) | [`plans/2026-12-22-tk-localization-v0.3.0.md`](plans/2026-12-22-tk-localization-v0.3.0.md) |
| localization 0.3.1 (an early `SetLocale` does not block the frame) | — (plan is the design record) | [`plans/2026-12-23-tk-localization-v0.3.1.md`](plans/2026-12-23-tk-localization-v0.3.1.md) |
| localization 0.4.0 (a language's fonts load and unload with it) | [`specs/2026-12-23-tk-localization-fonts-design.md`](specs/2026-12-23-tk-localization-fonts-design.md) | [`plans/2026-12-23-tk-localization-v0.4.0.md`](plans/2026-12-23-tk-localization-v0.4.0.md) |
| localization 0.4.1 (a copy that was never shown changes with the language) | — (plan is the design record) | [`plans/2026-12-23-tk-localization-v0.4.1.md`](plans/2026-12-23-tk-localization-v0.4.1.md) |
| analytics 0.2.0 (the player's consent reaches the backends themselves) | — (plan is the design record) | [`plans/2026-12-23-tk-analytics-v0.2.0.md`](plans/2026-12-23-tk-analytics-v0.2.0.md) |
| analytics 0.2.1 (a number reads the same on every phone) | — (plan is the design record) | [`plans/2026-12-23-tk-analytics-v0.2.1.md`](plans/2026-12-23-tk-analytics-v0.2.1.md) |
| remoteconfig 0.1.1 (a config value reads the same on every phone) | — (plan is the design record) | [`plans/2026-12-23-tk-remoteconfig-v0.1.1.md`](plans/2026-12-23-tk-remoteconfig-v0.1.1.md) |
| localization 0.5.0 (a language's marks go where its font says) | — (plan is the design record) | [`plans/2026-12-25-tk-localization-v0.5.0.md`](plans/2026-12-25-tk-localization-v0.5.0.md) |

## Dependency versions

**`NEWTONSOFT_TARGET` = `3.2.2`** (`com.unity.nuget.newtonsoft-json`, wraps Json.NET 13.0.2).

Discovered 2026-07-05 from Unity's default package registry (`https://packages.unity.com/com.unity.nuget.newtonsoft-json`): `3.2.2` is both `dist-tags.latest` and the highest published stable (X.Y.Z, no preview/pre/beta) version — the only newer entries are `2.0.x-preview` builds, and the 3.x line tops out at `3.2.2`. The host `packages-lock.json` independently resolves the same `3.2.2` from that registry.

**Decision: keep `3.2.2`.** Since the newest stable equals the currently-pinned version across core + remoteconfig, no bump is needed; the Newtonsoft-alignment task (refresh-pass Task 2) is a no-op. All packages that declare or transitively rely on Newtonsoft must use exactly `3.2.2` (one version everywhere) — a version split would break resolution in a multi-TK-package project.
