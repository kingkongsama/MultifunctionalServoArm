Servo arm directional sprites / 伺服臂四方向姿态贴图

Artwork: generated using the imagegen skill's bundled CLI, gpt-image-2,
through the user's explicitly selected Image API provider. Credential files
are stored outside this mod and must never be copied into a release.

Reference inputs: user-supplied ManipulationTail_east.png (flat style),
front/side red-line pawn sketches (pose/placement only), and the generated
FrontUpper image (matching the palette of subsequent poses).

The four *.prompt.txt files are the final prompts actually used.
The prompts request a solid green background. The skill's
remove_chroma_key.py was used to remove green and create real alpha;
sprites were subsequently downscaled to 512x512 RGBA without cropping.
anchors.json contains measured normalized top-left-origin root/claw points.
Runtime draw sizes and mirrored layouts are in ServoArmRendering.cs.
The default weapon grab point is the exact center of the weapon image. A
ServoWeaponGrip extension is only needed when a third-party weapon should be
held somewhere other than its image center.

servo-arm-textures-preview.png is an asset contact sheet, NOT a game screenshot.
Blue circles identify root attachment points; gold circles identify claw sockets.

武器绘制在手臂及爪部之后，并略高于爪部；武器中心覆盖爪心。

验证：已完成 RimWorld 1.7.5005 程序集编译，以及纯坐标/镜像/翻转/最终握持点断言。
这些测试不等于游戏内渲染测试。请在重启游戏后检查正面、背面、左右侧，
空手及四远程加一近战、不同装备顺序、不同枪支和射击时的后坐力效果。
没有改动手术、双语翻译、攻击选择或 Simple Sidearms 排除补丁。
本次不打 ZIP 包。
