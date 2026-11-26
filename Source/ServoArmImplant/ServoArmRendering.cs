using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ServoArmImplant
{
    // UVs are measured from the exported 512-square PNGs, with (0,0) at top left.
    // A sprite's attachment and its weapon socket share one transform, including mirroring.
    internal sealed class ServoArmSprite
    {
        internal readonly string Texture;
        internal readonly Vector2 RootUV;
        internal readonly Vector2 ClawUV;
        internal readonly float DrawSize;
        private Graphic graphic;

        internal ServoArmSprite(string name, Vector2 rootUV, Vector2 clawUV, float drawSize)
        {
            Texture = "Things/ServoArm/" + name;
            RootUV = rootUV;
            ClawUV = clawUV;
            DrawSize = drawSize;
        }

        internal Material Material => (graphic ??= GraphicDatabase.Get<Graphic_Single>(
            Texture, ShaderDatabase.Cutout, Vector2.one, Color.white)).MatSingle;

        internal Vector3 OffsetFromCenter(Vector2 uv, bool mirror, float scale)
        {
            return new Vector3((uv.x - 0.5f) * (mirror ? -1f : 1f), 0f, 0.5f - uv.y)
                * DrawSize * scale;
        }
    }

    internal readonly struct ServoArmSlot
    {
        internal readonly ServoArmSprite Sprite;
        internal readonly Vector3 RootOffset;
        internal readonly bool Mirror;
        internal readonly float Layer;

        internal ServoArmSlot(ServoArmSprite sprite, Vector3 rootOffset, bool mirror, float layer)
        {
            Sprite = sprite;
            RootOffset = rootOffset;
            Mirror = mirror;
            Layer = layer;
        }

        internal Vector3 Center(Vector3 bodyOrigin, float scale)
        {
            Vector3 center = bodyOrigin + RootOffset * scale
                - Sprite.OffsetFromCenter(Sprite.RootUV, Mirror, scale);
            center.y = bodyOrigin.y + PawnRenderUtility.AltitudeForLayer(Layer);
            return center;
        }

        internal Vector3 Claw(Vector3 bodyOrigin, float scale)
        {
            return Center(bodyOrigin, scale) + Sprite.OffsetFromCenter(Sprite.ClawUV, Mirror, scale);
        }
    }

    internal static class ServoArmLayout
    {
        private static readonly ServoArmSprite FrontUpper = new ServoArmSprite("FrontUpper",
            new Vector2(.400f, .820f), new Vector2(.645f, .144f), .75f);
        private static readonly ServoArmSprite FrontLower = new ServoArmSprite("FrontLower",
            new Vector2(.320f, .235f), new Vector2(.710f, .795f), .60f);
        private static readonly ServoArmSprite SideUpper = new ServoArmSprite("SideUpper",
            new Vector2(.616f, .775f), new Vector2(.735f, .185f), .80f);
        private static readonly ServoArmSprite SideLower = new ServoArmSprite("SideLower",
            new Vector2(.409f, .191f), new Vector2(.695f, .773f), .58f);

        // Stable weapon-to-limb order: anatomical left upper, right upper, left lower, right lower.
        private static readonly ServoArmSlot[][] Layouts = BuildLayouts();

        internal static ServoArmSlot[] For(Rot4 facing) => Layouts[facing.AsInt];

        private static ServoArmSlot[][] BuildLayouts()
        {
            ServoArmSlot[][] layouts = new ServoArmSlot[4][];
            for (int facing = 0; facing < 4; facing++)
            {
                ServoArmSlot[] slots = new ServoArmSlot[4];
                for (int i = 0; i < 4; i++)
                {
                    bool upper = i < 2;
                    bool left = i % 2 == 0;
                    if (facing == 0 || facing == 2)
                    {
                        bool screenRight = facing == 2 ? left : !left;
                        float sign = screenRight ? 1f : -1f;
                        slots[i] = new ServoArmSlot(upper ? FrontUpper : FrontLower,
                            new Vector3(sign * (upper ? .19f : .17f), 0f, upper ? .01f : -.14f),
                            !screenRight, facing == 0 ? -7f + i * .1f : 92f + i * .1f);
                    }
                    else
                    {
                        bool east = facing == 1;
                        bool farSide = east ? left : !left;
                        float sign = east ? 1f : -1f;
                        // Separate the two otherwise coincident side-view claws. Their
                        // weapons run horizontally, so a modest vertical stagger keeps
                        // the far-side weapon visible without moving it off its claw.
                        float sideSeparation = farSide ? (upper ? .28f : -.28f) : 0f;
                        slots[i] = new ServoArmSlot(upper ? SideUpper : SideLower,
                            new Vector3(sign * (farSide ? -.005f : .03f), 0f,
                                (upper ? .02f : -.17f) + (farSide ? .018f : 0f) + sideSeparation),
                            !east, farSide ? -8f + i * .1f : 92f + i * .1f);
                    }
                }
                layouts[facing] = slots;
            }
            return layouts;
        }
    }

    internal static class ServoArmRenderingUtility
    {
        internal static bool TryGetClawPosition(Pawn pawn, ThingWithComps weapon, out Vector3 claw)
        {
            claw = default;
            if (pawn == null || weapon == null || !pawn.Rotation.IsValid)
            {
                return false;
            }

            HediffComp_ServoArm comp = ServoArmUtility.GetServoArmComp(pawn);
            if (comp == null) return false;
            comp.EnsureEquipmentCache();
            var servoWeapons = comp.CachedServoWeapons;
            int index = servoWeapons.IndexOf(weapon);
            if (index < 0 || index >= 4)
            {
                return false;
            }

            float scale = pawn.ageTracker.CurLifeStage.equipmentDrawDistanceFactor;
            claw = ServoArmLayout.For(pawn.Rotation)[index].Claw(pawn.DrawPos, scale);
            claw.y += Patch_DrawServoEquipment.WeaponLayerOffset;
            return true;
        }
    }

    // Optional per-weapon tuning for unusual modded textures. Values are fractions of drawSize;
    // x is along the unflipped sprite, y is up the sprite. The default grabs the image center.
    public sealed class ServoWeaponGrip : DefModExtension
    {
        public Vector2 gripOffset = Vector2.zero;
    }

    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAndApparelExtras))]
    internal static class Patch_DrawServoEquipment
    {
        internal const float WeaponLayerOffset = .00015f;

        private static bool Prefix(Pawn pawn, Vector3 drawPos, Rot4 facing, PawnRenderFlags flags)
        {
            HediffComp_ServoArm servoComp = ServoArmUtility.GetServoArmComp(pawn);
            if (servoComp == null || pawn.equipment == null || !facing.IsValid
                || pawn.GetPosture() != PawnPosture.Standing)
            {
                return true;
            }

            // This function is also called while baking the body atlas. Keep moving equipment
            // out of that atlas; the outer world draw calls us once more for the cached pawn.
            if (!pawn.Dead && !flags.HasFlag(PawnRenderFlags.Invisible)
                && !flags.HasFlag(PawnRenderFlags.Cache) && !flags.HasFlag(PawnRenderFlags.Portrait))
            {
                Draw(pawn, drawPos, facing, flags, servoComp);
            }
            if (pawn.apparel != null)
            {
                foreach (Apparel apparel in pawn.apparel.WornApparel)
                {
                    apparel.DrawWornExtras();
                }
            }
            return false;
        }

        private static void Draw(Pawn pawn, Vector3 drawPos, Rot4 facing, PawnRenderFlags flags,
            HediffComp_ServoArm servoComp)
        {
            // Preserve the caller's world altitude (including raised/airborne pawn positions).
            Vector3 bodyOrigin = drawPos;
            bodyOrigin.y -= PawnRenderUtility.AltitudeForLayer(facing == Rot4.North ? -10f : 90f);
            float scale = pawn.ageTracker.CurLifeStage.equipmentDrawDistanceFactor;
            ServoArmSlot[] slots = ServoArmLayout.For(facing);
            bool showWeapons = pawn.CurJob?.def?.neverShowWeapon != true;
            bool hasAim = TryAimAngle(pawn, flags, out float aimedAngle);
            float aimAngle = hasAim ? aimedAngle : facing.AsAngle;
            servoComp.EnsureEquipmentCache();
            var servoWeapons = servoComp.CachedServoWeapons;
            ThingWithComps handWeapon = servoComp.CachedHandWeapon;
            // Without an aiming stance every weapon uses the facing angle (or its own
            // swing animation). No combat selection is needed for that idle rendering.
            Verb effectiveVerb = hasAim ? (pawn.stances?.curStance as Stance_Busy)?.verb : null;

            for (int i = 0; i < slots.Length; i++)
            {
                ServoArmSlot slot = slots[i];
                float size = slot.Sprite.DrawSize * scale;
                Matrix4x4 matrix = Matrix4x4.TRS(slot.Center(bodyOrigin, scale), Quaternion.identity,
                    new Vector3(size, 1f, size));
                // No facing rotation: these are independent projections, not one rotated sprite.
                GenDraw.DrawMeshNowOrLater(slot.Mirror ? MeshPool.plane10Flip : MeshPool.plane10,
                    matrix, slot.Sprite.Material, flags.HasFlag(PawnRenderFlags.DrawNow));
            }

            // Draw every arm first. Weapons are submitted afterwards at a slightly higher
            // altitude, so their centers visibly sit over the claw sockets as requested.

            for (int i = 0; i < servoWeapons.Count && i < slots.Length; i++)
            {
                ThingWithComps weapon = servoWeapons[i];
                if (weapon == null) continue;
                ServoArmSlot slot = slots[i];
                if (showWeapons)
                {
                    Vector3 claw = slot.Claw(bodyOrigin, scale);
                    claw.y += WeaponLayerOffset;
                    float weaponAngle = aimAngle;
                    if (weapon.def.IsMeleeWeapon
                        && (effectiveVerb?.IsMeleeAttack != true || effectiveVerb.EquipmentSource != weapon))
                    {
                        weaponAngle = facing.AsAngle;
                    }
                    if (!flags.HasFlag(PawnRenderFlags.NeverAimWeapon) && servoComp != null
                        && servoComp.TryGetMeleeAnimation(weapon, out float swingAngle, out float swingOffset))
                        weaponAngle = swingAngle + swingOffset * (slot.Mirror ? -1f : 1f);
                    DrawAtClaw(weapon, claw, weaponAngle, flags.HasFlag(PawnRenderFlags.DrawNow));
                }
            }

            // The fifth interface is the pawn's vanilla primary weapon. The four dedicated
            // trackers above retain stable claw assignments even when another slot is empty.
            if (showWeapons && handWeapon != null)
            {
                if (!flags.HasFlag(PawnRenderFlags.NeverAimWeapon) && servoComp != null
                    && servoComp.TryGetMeleeAnimation(handWeapon, out float handSwingAngle, out float handSwingOffset))
                {
                    float angle = handSwingAngle + handSwingOffset;
                    Vector3 hand = drawPos + new Vector3(0f, 0f, .4f + handWeapon.def.equippedDistanceOffset)
                        .RotatedBy(handSwingAngle) * scale;
                    PawnRenderUtility.DrawEquipmentAiming(handWeapon, hand, angle);
                }
                else if (hasAim
                    && (effectiveVerb?.EquipmentSource == handWeapon
                        || handWeapon.def.IsRangedWeapon && effectiveVerb?.IsMeleeAttack == false))
                {
                    Vector3 hand = drawPos + new Vector3(0f, 0f, .4f + handWeapon.def.equippedDistanceOffset)
                        .RotatedBy(aimedAngle) * scale;
                    PawnRenderUtility.DrawEquipmentAiming(handWeapon, hand, aimedAngle);
                }
                else if (PawnRenderUtility.CarryWeaponOpenly(pawn))
                {
                    PawnRenderUtility.DrawCarriedWeapon(handWeapon, drawPos, facing, scale);
                }
            }
        }

        internal static Vector3 GripDisplacement(Vector2 drawSize, Vector2 grip, float rotation, bool flip)
        {
            Vector3 point = new Vector3(grip.x * drawSize.x * (flip ? -1f : 1f), 0f, grip.y * drawSize.y);
            return point.RotatedBy(rotation % 360f);
        }

        private static void DrawAtClaw(ThingWithComps weapon, Vector3 claw, float aimAngle, bool drawNow)
        {
            Graphic graphic = weapon.Graphic;
            if (graphic == null)
            {
                return;
            }
            bool flip = aimAngle > 200f && aimAngle < 340f;
            float rotation = aimAngle - 90f;
            Mesh mesh = flip ? MeshPool.plane10Flip : MeshPool.plane10;
            rotation += flip ? -180f - weapon.def.equippedAngleOffset : weapon.def.equippedAngleOffset;
            CompEquippable equippable = weapon.GetComp<CompEquippable>();
            if (equippable != null && weapon.def.recoilPower > 0f)
            {
                // Translational recoil would detach the grip from a static claw. Retain the
                // original recoil angle, but pivot it around the grip socket instead.
                Verb_LaunchProjectile recoilVerb = EquipmentUtility.GetRecoilVerb(equippable.AllVerbs);
                if (recoilVerb != null
                    && Find.TickManager.TicksGame - recoilVerb.LastShotTick < weapon.def.recoilRelaxation)
                {
                    EquipmentUtility.Recoil(weapon.def, recoilVerb, out _, out float recoilAngle, aimAngle);
                    rotation += recoilAngle;
                }
            }
            Vector2 grip = weapon.def.GetModExtension<ServoWeaponGrip>()?.gripOffset
                ?? Vector2.zero;
            Vector3 center = claw - GripDisplacement(graphic.drawSize, grip, rotation, flip);
            Material material = graphic is Graphic_StackCount stack
                ? stack.SubGraphicForStackCount(1, weapon.def).MatSingleFor(weapon)
                : graphic.MatSingleFor(weapon);
            Matrix4x4 matrix = Matrix4x4.TRS(center, Quaternion.AngleAxis(rotation % 360f, Vector3.up),
                new Vector3(graphic.drawSize.x, 0f, graphic.drawSize.y));
            GenDraw.DrawMeshNowOrLater(mesh, matrix, material, drawNow);
        }

        private static bool TryAimAngle(Pawn pawn, PawnRenderFlags flags, out float angle)
        {
            angle = 0f;
            if (flags.HasFlag(PawnRenderFlags.NeverAimWeapon)
                || !(pawn.stances?.curStance is Stance_Busy stance)
                || stance.neverAimWeapon || !stance.focusTarg.IsValid)
            {
                return false;
            }
            Vector3 target = stance.focusTarg.HasThing ? stance.focusTarg.Thing.DrawPos : stance.focusTarg.Cell.ToVector3Shifted();
            Vector3 direction = target - pawn.DrawPos;
            angle = stance.verb?.AimAngleOverride
                ?? (direction.MagnitudeHorizontalSquared() > .001f ? direction.AngleFlat() : pawn.Rotation.AsAngle);
            return true;
        }
    }
}
