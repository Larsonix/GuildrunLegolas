# Changelog

## v1.0.0 - 2026-08-27

First release. Hoyoung becomes Legolas.

- **3D board model.** The body mesh is rebuilt and reskinned : golden blond hair, Mirkwood
  green, brown leather. The mesh is authored against the game's own 109-bone rig, so the
  animations, the cloth on the hair and the ragdoll all keep working untouched.
- **All 23 2D sprite slots.** Hero card portrait, the frame-break layer drawn over it, the
  draft picker background, the compendium and end screen art, the medium portrait, and both
  the round and square icons, across all four ranks.
- **The name.** He reads as Legolas everywhere the game prints a hero name.
- **The bow's glow** goes from green to elven gold, on the model and on the card art.
- **Five switches** in `UserData\MelonPreferences.cfg` under `[GuildrunLegolas]` :
  `Enabled`, `ReplaceModel`, `ReplaceCardArt`, `RenameHero`, `RecolourGlow`. Any piece can be
  turned off on its own without touching the others.

Safety

- If an asset is missing, or a binding the mod needs has moved in a future patch, it logs
  what it found and leaves the game vanilla rather than half changed.
- Everything it replaces is snapshotted first and restored when the mod unloads.
- No network access, no data collected, no gameplay values touched, no interaction with
  scores or leaderboards.

Tested on Guildrun Demo 0.5.6 with MelonLoader 0.7.3.
