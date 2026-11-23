using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ServoArmImplant
{
    [StaticConstructorOnStartup]
    public static class Bootstrap
    {
        static Bootstrap()
        {
            Harmony harmony = new Harmony("codex.servoarmimplant");
            harmony.PatchAll(typeof(Bootstrap).Assembly);
            SimpleSidearmsCompatibility.TryPatch(harmony);
        }
    }

    public sealed class HediffCompProperties_ServoArm : HediffCompProperties
    {
        public HediffCompProperties_ServoArm()
        {
            compClass = typeof(HediffComp_ServoArm);
        }
    }

    public sealed partial class HediffComp_ServoArm : HediffComp
    {
        public override void CompPostPostRemoved()
        {
            StopAuxiliaryFire();
            base.CompPostPostRemoved();
            ServoArmUtility.RestoreVanillaWeaponLimit(Pawn);
        }
    }

    internal static class ServoArmUtility
    {
        internal const int MaxWeapons = 5;

        private static HediffDef servoArmDef;

        internal static bool HasServoArm(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return false;
            }

            servoArmDef ??= DefDatabase<HediffDef>.GetNamedSilentFail("ServoArmImplantHediff");
            return servoArmDef != null && pawn.health.hediffSet.HasHediff(servoArmDef);
        }

        internal static HediffComp_ServoArm GetServoArmComp(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return null;
            }

            servoArmDef ??= DefDatabase<HediffDef>.GetNamedSilentFail("ServoArmImplantHediff");
            if (servoArmDef == null)
            {
                return null;
            }

            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i].def == servoArmDef)
                {
                    return hediffs[i].TryGetComp<HediffComp_ServoArm>();
                }
            }
            return null;
        }

        internal static bool IsSupportedWeapon(ThingWithComps weapon)
        {
            return weapon?.def != null && (weapon.def.IsRangedWeapon || weapon.def.IsMeleeWeapon);
        }

        internal static bool NeedsRoom(Pawn_EquipmentTracker tracker, ThingWithComps incoming)
        {
            List<ThingWithComps> weapons = tracker.AllEquipmentListForReading
                .Where(IsSupportedWeapon)
                .ToList();

            return weapons.Count >= MaxWeapons;
        }

        internal static ThingWithComps FindReplacement(Pawn_EquipmentTracker tracker, ThingWithComps incoming)
        {
            List<ThingWithComps> weapons = tracker.AllEquipmentListForReading
                .Where(IsSupportedWeapon)
                .ToList();
            // Only the total is limited. Replace the oldest weapon once all five slots are full.
            return weapons.FirstOrDefault();
        }

        internal static ThingWithComps HandWeapon(Pawn pawn)
        {
            List<ThingWithComps> equipment = pawn?.equipment?.AllEquipmentListForReading;
            if (equipment == null)
            {
                return null;
            }

            return equipment.FirstOrDefault(w => w.def.IsMeleeWeapon)
                ?? equipment.FirstOrDefault(w => w.def.IsRangedWeapon);
        }

        internal static List<ThingWithComps> ServoWeapons(Pawn pawn)
        {
            List<ThingWithComps> result = new List<ThingWithComps>(4);
            List<ThingWithComps> equipment = pawn?.equipment?.AllEquipmentListForReading;
            ThingWithComps hand = HandWeapon(pawn);
            if (equipment == null)
            {
                return result;
            }

            for (int i = 0; i < equipment.Count && result.Count < 4; i++)
            {
                ThingWithComps weapon = equipment[i];
                if (weapon != hand && IsSupportedWeapon(weapon))
                {
                    result.Add(weapon);
                }
            }
            return result;
        }

        internal static bool MakeRoom(Pawn_EquipmentTracker tracker, ThingWithComps incoming, out ThingWithComps dropped)
        {
            dropped = null;
            if (!NeedsRoom(tracker, incoming))
            {
                return true;
            }

            ThingWithComps replacement = FindReplacement(tracker, incoming);
            return replacement != null && tracker.TryDropEquipment(replacement, out dropped, tracker.pawn.Position);
        }

        internal static Verb SelectAttackVerb(Pawn pawn, Thing target, bool allowManualCastWeapons)
        {
            if (target != null && pawn.Position.AdjacentTo8WayOrInside(target.Position))
            {
                return pawn.meleeVerbs.TryGetMeleeVerb(target);
            }

            List<Verb> rangedVerbs = new List<Verb>();
            List<ThingWithComps> equipment = pawn.equipment.AllEquipmentListForReading;
            for (int i = 0; i < equipment.Count; i++)
            {
                ThingWithComps weapon = equipment[i];
                if (!weapon.def.IsRangedWeapon)
                {
                    continue;
                }

                CompEquippable equippable = weapon.GetComp<CompEquippable>();
                if (equippable == null)
                {
                    continue;
                }

                List<Verb> verbs = equippable.AllVerbs;
                for (int j = 0; j < verbs.Count; j++)
                {
                    Verb verb = verbs[j];
                    if (verb.IsMeleeAttack || !verb.verbProps.isPrimary || !verb.IsStillUsableBy(pawn))
                    {
                        continue;
                    }

                    if (verb.verbProps.onlyManualCast && pawn.CurJob?.def == JobDefOf.Wait_Combat && !allowManualCastWeapons)
                    {
                        continue;
                    }

                    rangedVerbs.Add(verb);
                }
            }

            if (rangedVerbs.Count == 0)
            {
                return pawn.meleeVerbs.TryGetMeleeVerb(target);
            }

            if (target != null)
            {
                Verb ready = rangedVerbs
                    .Where(v => v.CanHitTargetFrom(pawn.Position, target))
                    .FirstOrDefault();
                if (ready != null)
                {
                    return ready;
                }
            }

            return rangedVerbs
                .OrderByDescending(v => v.EffectiveRange)
                .First();
        }

        internal static void RestoreVanillaWeaponLimit(Pawn pawn)
        {
            if (pawn?.equipment == null)
            {
                return;
            }

            List<ThingWithComps> weapons = pawn.equipment.AllEquipmentListForReading
                .Where(IsSupportedWeapon)
                .ToList();
            if (weapons.Count <= 1)
            {
                return;
            }

            ThingWithComps keep = weapons.FirstOrDefault(w => w.def.IsMeleeWeapon) ?? weapons[0];
            for (int i = weapons.Count - 1; i >= 0; i--)
            {
                ThingWithComps weapon = weapons[i];
                if (weapon == keep)
                {
                    continue;
                }

                if (pawn.Spawned)
                {
                    pawn.equipment.TryDropEquipment(weapon, out _, pawn.Position);
                }
                else if (pawn.inventory != null)
                {
                    pawn.equipment.TryTransferEquipmentToContainer(weapon, pawn.inventory.innerContainer);
                }
            }
        }
    }

    internal static class SimpleSidearmsCompatibility
    {
        internal static void TryPatch(Harmony harmony)
        {
            Type extensions = AccessTools.TypeByName("PeteTimesSix.SimpleSidearms.Extensions");
            MethodInfo carrierCheck = extensions == null
                ? null
                : AccessTools.Method(extensions, "IsValidSidearmsCarrier", new[] { typeof(Pawn) });
            if (carrierCheck == null)
            {
                return;
            }

            harmony.Patch(
                carrierCheck,
                prefix: new HarmonyMethod(typeof(SimpleSidearmsCompatibility), nameof(IsValidSidearmsCarrierPrefix)));

            Type equipSidearmProvider = AccessTools.TypeByName("PeteTimesSix.SimpleSidearms.FloatMenuOptionProvider_EquipSidearm");
            MethodInfo sidearmMenu = equipSidearmProvider == null
                ? null
                : AccessTools.Method(equipSidearmProvider, "GetSingleOptionFor");
            if (sidearmMenu != null)
            {
                harmony.Patch(
                    sidearmMenu,
                    prefix: new HarmonyMethod(typeof(SimpleSidearmsCompatibility), nameof(EquipSidearmMenuPrefix)));
            }
        }

        private static bool IsValidSidearmsCarrierPrefix(Pawn pawn, ref bool __result)
        {
            if (!ServoArmUtility.HasServoArm(pawn))
            {
                return true;
            }

            __result = false;
            return false;
        }

        private static bool EquipSidearmMenuPrefix(Thing clickedThing, FloatMenuContext context, ref FloatMenuOption __result)
        {
            Pawn pawn = context?.FirstSelectedPawn;
            if (!ServoArmUtility.HasServoArm(pawn))
            {
                return true;
            }

            __result = null;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class Patch_MakeRoomFor
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(Pawn_EquipmentTracker),
                nameof(Pawn_EquipmentTracker.MakeRoomFor),
                new[] { typeof(ThingWithComps), typeof(ThingWithComps).MakeByRefType() });
        }

        private static bool Prefix(Pawn_EquipmentTracker __instance, ThingWithComps eq, ref ThingWithComps dropped)
        {
            if (!ServoArmUtility.HasServoArm(__instance.pawn) || !ServoArmUtility.IsSupportedWeapon(eq))
            {
                return true;
            }

            ServoArmUtility.MakeRoom(__instance, eq, out dropped);
            if (dropped != null)
            {
                dropped.SetForbidden(value: false);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.MakeRoomFor), new[] { typeof(ThingWithComps) })]
    internal static class Patch_MakeRoomForSingleArgument
    {
        private static bool Prefix(Pawn_EquipmentTracker __instance, ThingWithComps eq)
        {
            if (!ServoArmUtility.HasServoArm(__instance.pawn) || !ServoArmUtility.IsSupportedWeapon(eq))
            {
                return true;
            }

            if (ServoArmUtility.MakeRoom(__instance, eq, out ThingWithComps dropped) && dropped != null)
            {
                dropped.SetForbidden(value: false);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.AddEquipment))]
    internal static class Patch_AddEquipment
    {
        private static bool Prefix(Pawn_EquipmentTracker __instance, ThingWithComps newEq)
        {
            if (!ServoArmUtility.HasServoArm(__instance.pawn) || !ServoArmUtility.IsSupportedWeapon(newEq))
            {
                return true;
            }

            if (!ServoArmUtility.MakeRoom(__instance, newEq, out ThingWithComps dropped))
            {
                if (__instance.pawn.inventory != null)
                {
                    __instance.pawn.inventory.innerContainer.TryAddOrTransfer(newEq);
                }
                return false;
            }

            if (dropped != null)
            {
                dropped.SetForbidden(value: false);
            }

            if (__instance.GetDirectlyHeldThings().TryAdd(newEq) && newEq.def.equipmentType == EquipmentType.Primary)
            {
                __instance.pawn.mindState.droppedWeapon = null;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.TryGetAttackVerb))]
    internal static class Patch_TryGetAttackVerb
    {
        private static bool Prefix(Pawn __instance, Thing target, bool allowManualCastWeapons, ref Verb __result)
        {
            if (!ServoArmUtility.HasServoArm(__instance) || __instance.equipment == null)
            {
                return true;
            }

            __result = ServoArmUtility.SelectAttackVerb(__instance, target, allowManualCastWeapons);
            return false;
        }
    }

}
