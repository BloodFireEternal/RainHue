# RoR2CharacterHue 0.2.0 — Vanity colors (Commando first)

## Build
1. Install r2modman, create a profile, and launch Risk of Rain 2 once from it (this installs BepInEx).
2. Open `RoR2CharacterHue.csproj`; `GameManaged` is already set. Change `Default` in `BepInExCore` to your profile name.
3. `dotnet build -c Release`
4. Copy `bin/Release/netstandard2.1/RoR2CharacterHue.dll` to `<profile>/BepInEx/plugins/RoR2CharacterHue/`.

## Use
On the character select screen, click **PALETTE** (bottom-left) to open **VANITY**.

- **BODY tab**: four sliders: **SUIT**, **BUBBLE** (visor/glass), **LIGHTS** (all glowing parts), **GUNS**.
  A slider sets that part to exactly the color shown. OFF keeps the original look.
- **PRIMARY / SECONDARY / UTILITY / SPECIAL tabs**: pick what that skill's FX follow:
  SUIT, BUBBLE, LIGHTS, GUNS, ATTACK (a separate attack color) or OFF.

All 16 vanilla survivors are included. Settings: `BepInEx/config/com.kasai.ror2characterhue.cfg`.

## Tuning
Parts are detected from renderer, mesh and material names. The first time each survivor's model loads, the log
(`BepInEx/LogOutput.log`) lists every renderer as `[Parts] ... -> Suit/Bubble/Guns`. Wrong ones can be fixed in
`PartClassifier` (HueUtil.cs). Skill matching for FX is logged as `[FX] ...`.
