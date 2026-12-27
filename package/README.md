# GapCloser

Fixes and speed-ups for Valheim and the mods I play with. Every fix can be switched off on its own in `BepInEx/config/onononoki.GapCloser.cfg`.

## The game

- **Fast portals.** A short fade, and you arrive as soon as the destination has loaded.
- **Occlusion culling.** Building pieces fully hidden behind walls are not drawn. Their shadows stay. Needs DirectX 11.
- **Hidden lights.** Fires and lamps hidden behind walls go dark until you can see them.
- **Merged distant buildings.** Far buildings are drawn as a few merged meshes.
- **Smoother loading and unloading** near big bases, a few objects at a time, nearest first.
- **Unchanged chests are not rebuilt.**
- **Building effects pause off screen.** Fires, smoke and portals go on where they stopped when you see them again.
- **Clean-up behind a black screen.** The game's hourly memory clean-up freezes it for about half a second. It now runs while you teleport or stand still.
- **Steadier frames in place.** The game redraws its reflections every 3 seconds and a look from above for rain and snow every second. While you stay in one place both rest.
- **Rock support view.** The ore rock you look at is tinted by what breaking each part does. Blue drops other parts, green drops itself, red and yellow are held. Shift+O hides it.
- **Wishbone forge warning.** With the Wishbone equipped, the Forge of Potential warns you before an upgrade that would destroy the item.
- **Dundr impact.** Logs and creatures thrown by Dundr hit whatever they crash into like a flying log.
- **Smoke off** by default for more FPS. `Smoke = Normal` brings it back.
- **Less work and less log spam** around recipes and damage areas.

## Other mods

- **AzuCraftyBoxes:**
  - A faster hammer menu, inventory and crafting near many chests.
  - The Forge of Potential no longer teaches every recipe.
  - `gapcloser_fixrecipes` removes recipes it taught.
- **ValheimPlus:** chest counts without garbage, its hover and breeding errors guarded, and its spawn protection reaching every crafting station.
- **ExtraSlots:** slot lookups without garbage.
- **ValheimCommunityPatch:** smoother loading and unloading inside its own loops, and occlusion culling next to its building merging.

## Good to know

- Client side. Other players don't need it.
- Each fix checks the code it relies on at startup. If a game or mod update changes that code, the fix stays off and the log names the changed method.
- Works next to ValheimCommunityPatch 0.52, ValheimPlus 10.4, ExtraSlots 1.2, AzuCraftyBoxes 1.8, ValheimArmory and Jotunn.
- Teleport mods such as QuickTeleport take over teleport timing, and GapCloser steps aside for them.
- Two mods must not merge the same buildings. GapCloser stands down for ValheimCommunityPatch by itself. With another one (for example ValheimBuildOptimization) turn `PieceBatching` off.

## Credits

- The rock support idea is from [Ore Support](https://thunderstore.io/c/valheim/p/JereKuusela/Ore_Support/) by JereKuusela.
- Hidden lights and building merging were inspired by [ValheimBuildOptimization](https://thunderstore.io/c/valheim/p/RockBreaker/ValheimBuildOptimization/) by RockBreaker.

Bugs and ideas go to [GitHub](https://github.com/Ononononoki/GapCloser/issues).

Made with the help of AI tools.
