# Multifunctional Servo Arm / 多功能伺服臂

RimWorld 1.7.5005 mod. Requires [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077).

<img width="652" height="413" alt="4e9123dc-0da0-4a99-bf1e-0e549c7d6918" src="https://github.com/user-attachments/assets/bf35a8e3-cbde-409d-940a-ab90b0a65f45" />



## 中文

新增可植入躯体的多功能伺服臂，完成“仿生学”研究后可在高级制作台制作，安装手术需要医疗 5 级。植入后，小人拥有原手持接口和四个伺服爪，共五个武器槽，近战、远程武器可任意搭配。

- 关闭“独立瞄准”时，最多五把远程武器对同一目标并行攻击；开启后，四个伺服爪优先选择不同目标，可用目标不足时允许集火。
- 植入后操作能力提高 35%，制造速度提高 15%，负重增加 75 kg。
- 贴身时，多把近战武器可并行挥击，远程武器则使用原有枪托攻击。每把武器独立选择一种原版近战动作，并保留各自的命中、闪避、伤害和冷却。
- 每个伺服槽的“卸下”旁提供“自动”开关，默认开启。开启时自动开火并隐藏技能栏武器按钮；关闭时停止自动开火并显示武器按钮，以便手动指定目标。设置按槽位随存档保存，替换武器后保留。手动专用武器需关闭开关后手动发射，此开关不影响近战攻击。
- 技能栏提供“独立瞄准”开关，默认关闭并随存档保存。各武器始终保留原本的射程、预热、连发、冷却与命中规则。
- 四个伺服爪显示其装备的武器，默认将武器贴图中心锁定于爪心，并绘制在爪部上方；近战时各武器围绕爪心显示独立挥击动作。
- 原版装备栏只管理主手武器。选中小人后使用“伺服臂装备”命令，在独立窗口中管理四个固定伺服槽位；可从主手、物品栏或其他伺服槽移动武器。
- 支持简体中文与英文。Simple Sidearms 会排除安装此植入物的小人，继续正常管理其他小人。

将整个 `ServoArm` 文件夹放入游戏的 `Mods` 目录，启用 Harmony 和本 mod，然后完成植入手术。额外武器应先放入小人物品栏，再通过“伺服臂装备”窗口装入对应槽位。替换或卸下的伺服武器会进入物品栏；移除植入物时，伺服武器会放下或转入物品栏。旧版本存档中位于原版装备栏的额外武器会在读档时迁移到独立槽位。

## English

Adds a torso implant crafted at a fabrication bench after completing Bionics research and installed with a level 5 Medicine surgery. Four servo claws and the original hand provide five total weapon slots, accepting any mix of ranged and melee weapons.

- With Independent targeting off, up to five ranged weapons attack the same target in parallel. When enabled, the four servo claws prefer different targets and focus fire only when targets run out.
- After installation, manipulation increases by 35%, general labor speed increases by 15%, and carrying capacity increases by 75 kg.
- In contact combat, melee weapons swing in parallel and ranged weapons use their original melee attacks. Each weapon chooses one original maneuver and retains its own hit, dodge, damage and cooldown rules.
- Each servo slot has an Auto toggle beside Unequip, enabled by default. On: fire automatically and hide weapon action-bar buttons. Off: stop automatic fire and show weapon buttons for manual targeting. Settings are saved per slot and retained when replacing weapons. Turn off to control manual-only weapons. Melee attacks are unaffected.
- The action bar includes an Independent targeting toggle, disabled by default and saved with the game. Every weapon retains its original warmup, burst, cooldown, range and hit rules.
- Equipped weapons appear on the servo claws, centered over their grip sockets, with independent melee swing animations around each claw.
- The vanilla gear tracker manages only the primary weapon. Select the pawn and use the Servo arm equipment command to manage four fixed servo slots in a separate window; weapons can be moved from the primary slot, inventory, or another servo slot.
- Includes English and Simplified Chinese. Simple Sidearms excludes implanted pawns and continues managing other pawns normally.

Place the complete `ServoArm` folder in the game's `Mods` directory, enable Harmony and this mod, then install the implant. Put extra weapons in the pawn's inventory and assign them through the Servo arm equipment window. Replaced or unequipped servo weapons return to inventory; removing the implant drops or stores all servo weapons. Extra weapons stored in the vanilla tracker by an older version migrate to the independent slots when that save is loaded.

## Build / 编译

The repository includes the compiled mod in `Assemblies/`. Game and Harmony assemblies are not redistributed. Building the source requires a .NET 10 SDK or newer and the RimWorld 1.7.5005 managed assemblies.

```sh
dotnet build Source/ServoArmImplant/ServoArmImplant.csproj \
  -p:GameManagedDir="/path/to/RimWorld v1.7.5005" \
  -p:HarmonyAssemblyPath="/path/to/0Harmony.dll"
```

See [README.txt](README.txt) for detailed rendering and compatibility notes. This version has passed compilation and automated checks; in-game validation remains outstanding.

性能：装备槽位和战斗状态在装备变化时更新；植入状态在安装、移除和读档时刷新缓存。自动开火开关、武器归属和弹丸起点直接查询当前槽位，避免逐武器重复校验整套装备缓存，同时立即识别外部换装；全部自动开启时直接通过开关检查，辅助远程调度复用已有植入组件。独立瞄准会持续复用有效目标，每把武器每 tick 只解析一次攻击方式，冷却期间跳过射界检查；仅在目标失效或冲突时调用原版目标筛选，每个植入者每 tick 最多搜索一次，失败后每把武器最多每 30 tick 重试一次，且复用目标筛选委托。绘制读取现有瞄准姿态，不再触发攻击方式选择。空闲调度、动画查询及近战动作选择复用存储，减少临时对象分配；近战选择按原版 1.7 的算法对每个动态权重只计算一次，并为修改原版最终权重方法的其他 mod 保留兼容路径。冷却中的近战武器跳过逐武器目标验证，已开始攻击后仍会在下一把可攻击武器前重新验证目标。主手有可用近战动作时直接返回，省去随后会被覆盖的原版选择；无可用动作、社交斗殴和未安装植入物时保留原版流程。远程工作限制合并查询，冷却期间减少射界检查，预热阶段仍逐 tick 验证射界，并保留动态武器可用性检查。尚未测量游戏内 FPS/TPS。

Performance: weapon slots and combat states are refreshed when equipment changes; implant presence is cached and refreshed on installation, removal and loading. Automatic-fire permissions, weapon ownership and projectile origins query live slots directly, avoiding repeated full equipment-cache validation while immediately observing external transfers. The all-auto mode bypasses slot lookup for permission checks, and auxiliary ranged scheduling reuses its implant component. Independent targeting reuses valid targets, resolves each weapon's attack once per tick, and skips line-of-sight checks during cooldown. It invokes vanilla target selection only when a target becomes invalid or conflicts, permits at most one search per implanted pawn per tick, limits failed retries for each weapon to once per 30 ticks, and reuses the target predicate. Rendering reads the existing aiming stance without triggering attack selection. Idle scheduling, animation lookup and melee selection reuse storage. The RimWorld 1.7 melee algorithm evaluates each dynamic initial weight once, with a compatibility path when another mod patches the game's final weight methods. Cooling melee weapons skip per-weapon target validation; targets are still revalidated between ready weapons after a cast starts. A usable hand melee attack bypasses the original selection that would otherwise be overwritten; unavailable hand attacks, social fighting and unimplanted pawns retain the original path. Ranged work restrictions use one query, cooldowns skip unnecessary line-of-sight checks, and warmups still validate visibility every tick. Dynamic weapon availability remains checked. In-game FPS/TPS has not been measured.
