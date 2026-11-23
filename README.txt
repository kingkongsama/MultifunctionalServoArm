Servo Arm Implant / 伺服臂植入物

RimWorld 1.7.5005

功能：
- 植入后共有 5 个武器接口，近战与远程武器可以任意搭配，总数不超过 5 把。
- 每把武器保留自己的原版 Verb、射程、伤害、弹药和特殊攻击。
- 远距离攻击同一目标时，所有射程和射线条件允许的远程武器会同时工作；每把武器独立使用自己的预热、连发和冷却。
- 进入贴身距离后，优先使用小人的原版近战攻击系统；若装备武器自身有近战 Verb，也会保留并参与选择。
- 装备容量达到上限时，新装备会替换最早装备的旧武器并将旧武器放下。
- 需要手动发射的武器不会被副枪自动射击触发，仍可使用原版武器指令明确下令发射。
- “同时开火”表示多把远程武器并行工作；不同武器的预热、射程、射线、连发和冷却不同，子弹不保证在同一 tick 发射。

显示：
- 使用四种独立透明贴图：FrontUpper（正面上臂）、FrontLower（正面下臂）、SideUpper（侧面上臂）、SideLower（侧面下臂）。不是旋转一张贴图凑出四种姿势。
- 正面和背面为左右各一条上臂、下臂；侧面为近侧上下臂和受身体遮挡的远侧上下臂，四个武器槽不会因转身而被直接删除。左右由镜像复用，上下不旋转混用。
- 每张贴图分别测量躯干连接点和爪内握持点，绘制贴图、左右镜像和武器位置使用同一套坐标；保留小人原有世界高度。
- 原手持接口优先保留第一把近战武器；没有近战武器时保留第一把远程武器。其余最多四把武器，不论近战或远程，都显示在四个伺服爪上。
- 武器绘制复用了原版的材质、颜色、贴图尺寸、装备角、翻转规则和后坐角度。默认将武器贴图正中心锁定在爪心；平移后坐力被取消，改为围绕爪心旋转，射击时武器中部不会脱离爪子。
- 绘制顺序为“手臂及爪部 → 武器”。武器贴图正中心与爪心重合，并位于爪部上方，不再抓住武器尾部。
- 特殊 mod 武器可通过 ServoWeaponGrip 扩展将抓取点从正中心微调到其他位置；不能保证任意第三方异形贴图都不需要配置。
- 当前自定义姿态用于站立时的世界显示，不用于头像缓存；躺卧时走原版装备显示。透明或死亡状态不绘制展开的伺服臂。
- 运行贴图位于 Textures/Things/ServoArm/；Source/Art/ 保存生成提示词、锚点记录和贴图预览。旧 ServoArmEast/West 图片保留但不再使用。

Features (English):
- Five total weapon interfaces, with any mix of ranged and melee weapons. There are no separate ranged or melee capacity limits.
- All eligible ranged weapons attack the same target in parallel with their own original warmup, burst, cooldown, range and line-of-sight rules. They do not have to emit projectiles on the exact same tick. Manual-only weapons require an explicit order.
- In contact range, original melee selection includes the melee attacks of all equipped weapons. Multiple melee weapons do not gain an independent simultaneous melee attack loop.
- Equipping a sixth weapon drops the oldest equipped weapon. Simple Sidearms excludes pawns with this implant.

Rendering (English):
- Four separately generated 512x512 RGBA sprites: FrontUpper, FrontLower, SideUpper, SideLower. Left/right use mirrored UVs, not rotated substitutes.
- Four stable weapon slots follow measured claw sockets and accept ranged or melee weapons. The original hand prefers the first melee weapon, otherwise the first gun. Side views retain far-side limbs behind the body instead of omitting two weapon slots.
- Original weapon materials, colors, draw sizes, equipped angles, flip rules and recoil angle are preserved. The weapon image center is locked to and rendered above the claw center, so the middle overlays the claw rather than the rear being gripped. Translation recoil is replaced by rotation around that center. Unusual third-party sprites can specify a ServoArmImplant.ServoWeaponGrip mod extension (gripOffset in normalized sprite coordinates).
- Standing world view only; lying pawns use vanilla equipment rendering. No image-based in-game test has been performed.

依赖：
- Harmony 1.7（packageId: brrainz.harmony）

Simple Sidearms 兼容：
- 未安装植入物的小人继续由 Simple Sidearms 正常管理。
- 安装伺服臂植入物的小人会被 Simple Sidearms 自动排除，不会被其副武器切换、拾取、记忆和战斗逻辑接管。
- 伺服臂植入者只使用本 mod 的 5 接口武器系统，近战与远程可任意搭配。

注意：需要在植入手术完成后再装备额外武器。移除植入物时会保留一把近战武器，其余超出原版装备栏的武器会被放下或转入库存。
