# ServoArm / 伺服臂植入物

RimWorld 1.7.5005 mod. Requires [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077).

## 中文

新增可植入躯体的伺服臂植入物，安装手术需要医疗 5 级。植入后，小人拥有原手持接口和四个伺服爪，共五个武器槽，近战、远程武器可任意搭配。

- 最多五把远程武器对同一目标并行攻击，各自保留原本的射程、预热、连发、冷却与命中规则；不同武器不保证在同一 tick 发射。
- 贴身时使用原版近战攻击选择，包括所有已装备武器的近战攻击。多把近战武器不会同时挥击。
- 手动专用武器仍需明确下令发射。
- 四个伺服爪显示其装备的武器，默认将武器贴图中心锁定于爪心，并绘制在爪部上方。
- 支持简体中文与英文。Simple Sidearms 会排除安装此植入物的小人，继续正常管理其他小人。

将整个 `ServoArm` 文件夹放入游戏的 `Mods` 目录，启用 Harmony 和本 mod，然后在游戏中完成植入手术并装备武器。满五槽时，新武器会替换最早装备的武器。移除植入物时，会保留一把武器，其余武器放下或转入库存。

## English

Adds a torso implant installed with a level 5 Medicine surgery. Four servo claws and the original hand provide five total weapon slots, accepting any mix of ranged and melee weapons.

- Up to five ranged weapons attack the same target in parallel, with independent original warmups, bursts, cooldowns, ranges and hit rules. Projectiles need not launch on the same tick.
- Contact combat uses original melee attack selection across all equipped weapons. Multiple melee weapons do not swing simultaneously.
- Manual-only weapons require an explicit firing order.
- Equipped weapons appear on the servo claws, centered over their grip sockets.
- Includes English and Simplified Chinese. Simple Sidearms excludes implanted pawns and continues managing other pawns normally.

Place the complete `ServoArm` folder in the game's `Mods` directory, enable Harmony and this mod, then install the implant and equip weapons. Equipping a sixth weapon replaces the oldest equipped weapon. Removing the implant keeps one weapon and drops or stores the others.

## Build / 编译

The repository includes the compiled mod in `Assemblies/`. Game and Harmony assemblies are not redistributed. Building the source requires a .NET 10 SDK or newer and the RimWorld 1.7.5005 managed assemblies.

```sh
dotnet build Source/ServoArmImplant/ServoArmImplant.csproj \
  -p:GameManagedDir="/path/to/RimWorld v1.7.5005" \
  -p:HarmonyAssemblyPath="/path/to/0Harmony.dll"
```

See [README.txt](README.txt) for detailed rendering and compatibility notes. This version has passed compilation and automated checks; in-game validation remains outstanding.
