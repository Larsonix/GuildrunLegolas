# The Hoyoung Legolas Mod

Hoyoung becomes Legolas. I mean, what more did you expect honestly.

A cosmetic mod for the **Guildrun Demo**. It changes nothing about how he plays : same stats,
same abilities, same everything. It is a costume.

<p align="center">
  <img src="docs/media/hero-card.png" alt="The hero card, with the name and art replaced" height="380">
  <img src="docs/media/board.png" alt="The 3D model on the board" height="380">
</p>
<p align="center">
  <img src="docs/media/party-icon.png" alt="The party icon" height="150">
</p>

## What it changes

- **The 3D model on the board** : a new mesh and new textures, blond, in Mirkwood green and
  brown leather.
- **All the 2D art** : hero card, the frame-break layer over it, the screen where you draft,
  the compendium, and both icons. 23 sprite slots in total.
- **The name** : he is called Legolas everywhere the game prints a hero name.
- **The bow** : its glow goes from green to elven gold.

He is not more likely to appear than before. If Hoyoung was not going to show up in your run,
Legolas will not either.

## Install

You need MelonLoader first. If you already play with any of my other mods, you have it.

1. In Steam : right click Guildrun Demo > Manage > Browse local files.
2. Drag the `Mods` folder AND the `UserData` folder from the zip into that folder.
   If Windows asks to replace files, say yes.
3. Launch the game normally.

Never installed MelonLoader? Take the with-MelonLoader zip from
[the Targeting Mod](https://github.com/Larsonix/GuildrunTargetingMod) first, then come back.

## Turning pieces off

Everything is optional and separate. Open
`Guildrun Demo\UserData\MelonPreferences.cfg` in Notepad, find `[GuildrunLegolas]`, change
any `true` to `false`, save, restart the game.

| Setting | What it turns off |
| --- | --- |
| `Enabled` | the whole mod |
| `ReplaceModel` | the 3D model on the board |
| `ReplaceCardArt` | the card, the icons and the draft screen art |
| `RenameHero` | showing the name Legolas |
| `RecolourGlow` | the gold glow on the bow |

So if you like the card but not the model, set `ReplaceModel` to `false` and keep the rest.

## If something looks wrong

The mod is careful with your game. If anything it needs is missing or has moved, it writes
what happened and leaves the game exactly vanilla rather than half changed. So if Legolas
simply does not appear, the game is not broken, the mod stepped aside.

The report is in `Guildrun Demo\MelonLoader\Logs\`. Take the newest file, search it for
`GuildrunLegolas`, and send me the lines.

## Remove it

Delete `Mods\GuildrunLegolas.dll` and the `UserData\GuildrunLegolas\` folder. Your other
mods, MelonLoader, your settings and your progress are untouched. Hoyoung goes back to being
Hoyoung.

## Notes

No network access, no data collected, no gameplay data touched. It does not affect your
saves, your runs or your score, and it does not interact with the leaderboards at all.

The source is here so you can read what you are installing. The mesh and textures ship in the
release zip rather than in this repository, because they are repainted from the game's own
assets.

Questions or bugs : find me on the Guildrun Discord, or on https://guildrun.wiki

## Licence

MIT, see [LICENSE](LICENSE). Guildrun is by Leyline; this is an unofficial fan mod and is not
affiliated with or endorsed by them.
