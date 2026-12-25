# GapCloser

Fixes and speed-ups for Valheim and the mods I play with: fast portals, occlusion culling and merged buildings for big bases, a rock support view for ore deposits, a Wishbone forge warning, and faster crafting near many chests with AzuCraftyBoxes.

Each fix checks the code it relies on at startup and stays off when a game or mod update changed that code.

A Valheim mod by Onononoki. Get it on Thunderstore: https://thunderstore.io/c/valheim/p/Onononoki/GapCloser/

The full description, settings and changelog are in [package/README.md](package/README.md) and [package/CHANGELOG.md](package/CHANGELOG.md).

The rock support view has a configurable range, linger time, and refresh interval. It stays highlighted for five seconds after looking away by default. Set `ShowSeconds = 0` for immediate hiding. The hover tooltip shows the configured toggle key.

The Wishbone forge warning pulses and pings while the selected item's next upgrade at the Forge of Potential will destroy it. `WishboneForgeWarning` switches it off, `WishboneForgeWarningSound` only its sound.

## Bug reports and suggestions

Bug reports and suggestions for gaps to close: open an issue at https://github.com/Ononononoki/GapCloser/issues. If something breaks, please add your mod list and the BepInEx log (`BepInEx/LogOutput.log`).

## Building

Needs the .NET SDK, Valheim and a mod manager profile with BepInEx.

```
dotnet build -c Release -p:GamePath="<Valheim folder>" -p:ProfilePath="<mod manager profile folder>"
```

The dll is built into `bin/Release/net472` and copied to `package/`.

## License

MIT, see [LICENSE](LICENSE).
