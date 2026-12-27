# Third-party parts

| Part | Used for | License | In this repository | In the downloads |
|---|---|---|---|---|
| [Nun Massacre Multiplayer 0.6.4](https://github.com/Solendor-S/Nun-Massacre-Multiplayer), Solendor-S | the mod this one is based on | MIT, see [LICENSE](LICENSE) | yes | yes |
| [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx), with HarmonyX, MonoMod, Mono.Cecil and Doorstop | loads the mod | LGPL-2.1 (BepInEx, Doorstop), MIT (HarmonyX, MonoMod, Cecil) | no | yes, unchanged; on the Mac, the Intel part of Doorstop is built again from the unchanged [4.6.0 source](https://github.com/NeighTools/UnityDoorstop/tree/v4.6.0) with [tools/doorstop.sh](tools/doorstop.sh) |
| [Steamworks.NET 2025.165.0](https://github.com/rlabrecque/Steamworks.NET) | hosting through Steam (optional) | MIT | no | yes, unchanged |
| Steamworks API library, Valve | the same | Steamworks SDK terms | no | yes, unchanged |
| [Concentus 1.2](https://github.com/lostromb/concentus) | voice (Opus) | BSD, see [tools/concentus/LICENSE](tools/concentus/LICENSE) | build recipe only | yes |
| [MakeHuman](http://www.makehumancommunity.org/) base mesh and asset packs | the characters in `src/people/` were made from them | CC0 | the finished models | yes |

Nothing from Nun Massacre or any other game is included.
