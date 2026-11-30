# RoR2CharacterHue 0.2.0 — Vanity colors (Commando first)

## Build
1. Install r2modman, create a profile, and launch Risk of Rain 2 once from it (this installs BepInEx).
2. Open `RoR2CharacterHue.csproj`; `GameManaged` is already set. Change `Default` in `BepInExCore` to your profile name.
3. `dotnet build -c Release`
4. Copy `bin/Release/netstandard2.1/RoR2CharacterHue.dll` to `<profile>/BepInEx/plugins/RoR2CharacterHue/`.

## Use
Open the palette from **character select** (PALETTE, bottom-left) or from the **pause menu during a run**.

- **COLORS view**: pick anything in the list, then edit it below with **Hue / Saturation / Brightness**.
  - PARTS: Suit, Bubble, Lights (glow), Weapons (guns, bows, arrows, blades).
  - ATTACKS: ALL ATTACKS, or a skill (Primary/Secondary/Utility/Special). Selecting a skill opens its
    layers: Muzzle, Projectile, Impact, Area. A layer overrides its skill; a skill overrides what it follows.
  - ITEM EFFECTS: items you own that have a known effect (missiles, on-kill, etc.), each with its own color.
  - CHANGED / NOT CHANGED switches the selected entry on or off.
- **MESHES view**: assign any mesh to Suit / Bubble / Weapon / Keep vanilla.

Settings: `BepInEx/config/com.kasai.ror2characterhue.cfg`. Logs (`BepInEx/LogOutput.log`) list each model's
meshes (`[Parts]`) and every effect that was recolored or skipped (`[FX]`).
