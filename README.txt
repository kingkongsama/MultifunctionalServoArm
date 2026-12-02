Multifunctional Servo Arm / 多功能伺服臂

RimWorld 1.7.5005

功能：
- 完成“仿生学”研究后，可在高级制作台制作多功能伺服臂；安装手术需要医疗 5 级。
- 植入后共有 5 个武器接口，近战与远程武器可以任意搭配，总数不超过 5 把。
- 每把武器保留自己的原版 Verb、射程、伤害、弹药和特殊攻击。
- 关闭“独立瞄准”时，所有远程武器攻击同一目标；开启后，四个伺服臂优先选择不同目标，可用目标不足时允许集火。
- 进入贴身距离后，多把近战武器可并行挥击，远程武器使用原有的枪托等近战动作；每把武器独立选择一种原版动作，保留命中、闪避、伤害、特效与冷却。
- 原手持接口使用原版近战攻击流程，四个伺服槽位独立攻击同一目标；每把武器的多个攻击动作共享冷却，未命中也消耗冷却。目标超出贴身距离、倒地或消失后停止后续攻击（明确命令攻击倒地目标时除外），昏迷和社交斗殴不会触发额外攻击。
- 原版装备栏只保留主手武器。四个伺服武器使用独立固定槽位，通过选中小人后的“伺服臂装备”命令管理；替换或卸下的武器优先返回物品栏。
- 每个伺服槽的“卸下”旁提供“自动”开关，默认开启。开启时自动开火并隐藏技能栏武器按钮；关闭时停止自动开火并显示武器按钮，以便手动指定目标。设置按槽位随存档保存，替换武器后保留。手动专用武器需关闭开关后手动发射，此开关不影响近战攻击。
- 技能栏提供“独立瞄准”开关，默认关闭并随存档保存。每把武器独立使用原有的射程、预热、连发、冷却与命中规则。
- “同时开火”表示多把远程武器并行工作；不同武器的预热、射程、射线、连发和冷却不同，子弹不保证在同一 tick 发射。
- 植入后操作能力提高 35%，制造速度提高 15%，负重增加 75 kg。

显示：
- 使用四种独立透明贴图：FrontUpper（正面上臂）、FrontLower（正面下臂）、SideUpper（侧面上臂）、SideLower（侧面下臂）。不是旋转一张贴图凑出四种姿势。
- 正面和背面为左右各一条上臂、下臂；侧面为近侧上下臂和受身体遮挡的远侧上下臂，四个武器槽不会因转身而被直接删除。左右由镜像复用，上下不旋转混用。
- 每张贴图分别测量躯干连接点和爪内握持点，绘制贴图、左右镜像和武器位置使用同一套坐标；保留小人原有世界高度。
- 原手持接口使用原版主装备，另外四把武器按“左上、右上、左下、右下”固定槽位显示在伺服爪上，空槽不会改变其他武器所在的爪位。
- 武器绘制复用了原版的材质、颜色、贴图尺寸、装备角、翻转规则和后坐角度。默认将武器贴图正中心锁定在爪心；平移后坐力被取消，改为围绕爪心旋转，射击时武器中部不会脱离爪子。
- 绘制顺序为“手臂及爪部 → 武器”。武器贴图正中心与爪心重合，并位于爪部上方，不再抓住武器尾部。
- 贴身攻击时，每把武器独立显示预摆、挥击和回位角度；伺服武器围绕爪心旋转，不会因挥击脱离爪心。主攻击保留原版身体动作，副武器不会叠加多次身体前扑。
- 特殊 mod 武器可通过 ServoWeaponGrip 扩展将抓取点从正中心微调到其他位置；不能保证任意第三方异形贴图都不需要配置。
- 当前自定义姿态用于站立时的世界显示，不用于头像缓存；躺卧时走原版装备显示。透明或死亡状态不绘制展开的伺服臂。
- 运行贴图位于 Textures/Things/ServoArm/；Source/Art/ 保存生成提示词、锚点记录和贴图预览。旧 ServoArmEast/West 图片保留但不再使用。

Features (English):
- After installation, manipulation increases by 35%, general labor speed increases by 15%, and carrying capacity increases by 75 kg.
- The implant is crafted at a fabrication bench after completing Bionics research; installation surgery requires Medicine level 5.
- Five total weapon interfaces, with any mix of ranged and melee weapons. There are no separate ranged or melee capacity limits.
- With Independent targeting off, all eligible ranged weapons attack the same target. When enabled, the four servo arms prefer different targets and focus fire only when targets run out. Each weapon retains its original warmup, burst, cooldown, range and line-of-sight rules. Each servo slot has an Auto toggle beside Unequip, enabled by default and saved per slot. On: fire automatically and hide weapon buttons. Off: stop automatic fire and show weapon buttons for manual targeting, including manual-only weapons. Melee attacks are unaffected.
- In contact range, weapons attack in parallel using their original melee Verbs, including gun-butt attacks. Each weapon selects one original maneuver per cycle, with independent cooldown, hit/dodge, damage, special effects and swing animation. Misses also consume cooldown. Attacks stop when the victim leaves contact range, is downed (unless explicitly ordered), or disappears; stun and social fights suppress auxiliary attacks.
- The vanilla equipment tracker keeps only the primary weapon. Four independent fixed servo slots are managed through the Servo arm equipment command; replacing or unequipping a servo weapon returns it to inventory. Simple Sidearms excludes pawns with this implant.

Rendering (English):
- Four separately generated 512x512 RGBA sprites: FrontUpper, FrontLower, SideUpper, SideLower. Left/right use mirrored UVs, not rotated substitutes.
- Four stable weapon slots follow measured claw sockets and accept ranged or melee weapons. The original hand uses the vanilla primary weapon. Side views retain far-side limbs behind the body instead of omitting two weapon slots.
- Original weapon materials, colors, draw sizes, equipped angles, flip rules and recoil angle are preserved. The weapon image center is locked to and rendered above the claw center, so the middle overlays the claw rather than the rear being gripped. Translation recoil is replaced by rotation around that center. Unusual third-party sprites can specify a ServoArmImplant.ServoWeaponGrip mod extension (gripOffset in normalized sprite coordinates).
- Standing world view only; lying pawns use vanilla equipment rendering. No image-based in-game test has been performed.

依赖：
- Harmony 1.7（packageId: brrainz.harmony）

Simple Sidearms 兼容：
- 未安装植入物的小人继续由 Simple Sidearms 正常管理。
- 安装多功能伺服臂的小人会被 Simple Sidearms 自动排除，不会被其副武器切换、拾取、记忆和战斗逻辑接管。
- 伺服臂植入者只使用本 mod 的 5 接口武器系统，近战与远程可任意搭配。

注意：额外武器需先进入小人物品栏，再通过“伺服臂装备”窗口分配。旧版本存档里位于原版装备栏的额外武器会在读档时迁移到四个独立槽位；移除植入物时，这些武器会被放下或转入物品栏。
