# RoR2EnemyHue
Gives enemies a random hue (bosses, Void and Lunar optional).

Compatible with Stage Aesthetic / Cooler Stages: those change lighting, fog, post-processing and stage materials; this
mod only swaps materials on enemy character models.

Config (`BepInEx/config/com.kasai.ror2enemyhue.cfg`): Mode (PerType / PerSpawn / PerStage), hue range, saturation and
brightness variation, bosses/void/lunar toggles, excluded bodies.

Stage matching: enemies take their hue from the stage's live lighting/fog color (so it follows Stage Aesthetic's variant). `Stage match` = Off / Match / Analogous / Complement; bosses can use the exact stage color.
