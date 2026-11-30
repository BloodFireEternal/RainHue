# RoR2CharacterHue 0.2.0 — Vanity colors (Commando first)

## Build
1. Install r2modman, create a profile, and launch Risk of Rain 2 once from it (this installs BepInEx).
2. Open `RoR2CharacterHue.csproj`; `GameManaged` is already set. Change `Default` in `BepInExCore` to your profile name.
3. `dotnet build -c Release`
4. Copy `bin/Release/netstandard2.1/RoR2CharacterHue.dll` to `<profile>/BepInEx/plugins/RoR2CharacterHue/`.

## Use
On the character select screen, click **PALETTE** (bottom-left) to open **VANITY**.

- **BODY tab**: three hue sliders.
  - PRIMARY = yellow suit, SECONDARY = blue extra parts, TERTIARY = edges and marks.
  - The slider color replaces that region's hue exactly. OFF keeps the original look.
- **PRIMARY / SECONDARY / UTILITY / SPECIAL tabs**: pick what that skill's FX follow:
  COLOR 1/2/3 (your body colors), ATTACK (separate attack color), or OFF.
  The ATTACK COLOR slider recolors every FX part (particles, trails, lines, lights, materials) of skills that follow it.

Settings are saved in `<profile>/BepInEx/config/com.kasai.ror2characterhue.cfg`.

## Tuning (expected on first run)
- Region bands are in `HueUtil.cs` (PrimaryMin/Max etc.). If a part lands in the wrong region, adjust them.
- Grey/black/white pixels are never recolored. If Commando's marks are grey, they need a mask (send a screenshot).
- Skill matching is guessed from effect names. With `Log FX names` on, every effect is logged to
  `BepInEx/LogOutput.log` as `[FX] name owner=... slot=...`. Send me that log and I'll fix the table.

## Not done yet
- Impact/hit effects (no owner on the effect), in-run vanity menu, multiplayer sync, other survivors.
