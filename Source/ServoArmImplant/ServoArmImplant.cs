using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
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
        public override void CompPostMake()
        {
            base.CompPostMake();
            EnsureServoSlots();
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            ServoArmUtility.RegisterServoArmComp(Pawn, this);
            EnsureServoSlots();
        }

        public override void CompPostPostRemoved()
        {
            StopAuxiliaryFire();
            ReleaseServoWeapons(preferDrop: Pawn?.Spawned == true);
            base.CompPostPostRemoved();
            // Releasing slot contents can invoke other equipment patches. Invalidate last
            // so none of those callbacks can leave the removed comp cached afterwards.
            ServoArmUtility.InvalidateServoArmCache(Pawn);
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            ReleaseServoWeapons(preferDrop: true);
        }
    }

    internal static class ServoArmUtility
    {
        internal const int MaxWeapons = 5;

        private static HediffDef servoArmDef;
        private static readonly ConditionalWeakTable<Pawn, ServoArmCacheEntry> ServoArmCache =
            new ConditionalWeakTable<Pawn, ServoArmCacheEntry>();

        private sealed class ServoArmCacheEntry
        {
            internal HediffSet HediffSet;
            internal int HediffCount = -1;
            internal bool HasImplant;
            internal HediffComp_ServoArm Comp;
        }

        internal static bool HasServoArm(Pawn pawn)
        {
            return GetServoArmCache(pawn)?.HasImplant == true;
        }

        internal static HediffComp_ServoArm GetServoArmComp(Pawn pawn)
        {
            return GetServoArmCache(pawn)?.Comp;
        }

        private static ServoArmCacheEntry GetServoArmCache(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null) return null;

            servoArmDef ??= DefDatabase<HediffDef>.GetNamedSilentFail("ServoArmImplantHediff");
            if (servoArmDef == null) return null;

            List<Hediff> hediffs = hediffSet.hediffs;
            ServoArmCacheEntry cache = ServoArmCache.GetOrCreateValue(pawn);
            if (cache.HediffSet == hediffSet && cache.HediffCount == hediffs.Count)
                return cache;

            cache.HediffSet = hediffSet;
            cache.HediffCount = hediffs.Count;
            cache.HasImplant = false;
            cache.Comp = null;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i].def != servoArmDef) continue;
                cache.HasImplant = true;
                cache.Comp = hediffs[i].TryGetComp<HediffComp_ServoArm>();
                break;
            }
            return cache;
        }

        internal static void RegisterServoArmComp(Pawn pawn, HediffComp_ServoArm comp)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null || comp == null) return;
            ServoArmCacheEntry cache = ServoArmCache.GetOrCreateValue(pawn);
            cache.HediffSet = hediffSet;
            cache.HediffCount = hediffSet.hediffs.Count;
            cache.HasImplant = true;
            cache.Comp = comp;
        }

        internal static void InvalidateServoArmCache(Pawn pawn)
        {
            if (pawn != null) ServoArmCache.Remove(pawn);
        }

        internal static bool IsSupportedWeapon(ThingWithComps weapon)
        {
            return weapon?.def != null && (weapon.def.IsRangedWeapon || weapon.def.IsMeleeWeapon);
        }

        internal static ThingWithComps HandWeapon(Pawn pawn)
        {
            ThingWithComps weapon = pawn?.equipment?.Primary;
            return IsSupportedWeapon(weapon) ? weapon : null;
        }

        internal static Verb SelectAttackVerb(Pawn pawn, Thing target, bool allowManualCastWeapons)
        {
            HediffComp_ServoArm comp = GetServoArmComp(pawn);
            if (comp == null) return pawn.meleeVerbs.TryGetMeleeVerb(target);
            comp.EnsureEquipmentCache();
            bool targetCanBeChecked = pawn.Spawned && target?.Destroyed == false
                && target.Spawned && target.Map == pawn.Map;
            Verb orderedVerb = pawn.CurJob?.verbToUse;
            if (orderedVerb?.IsMeleeAttack == false && IsManualFireOrder(orderedVerb)
                && comp.CachedWeapons.Contains(orderedVerb.EquipmentSource))
            {
                // AttackStatic asks TryGetAttackVerb again on every shot. Keep an explicit
                // weapon order on that weapon, including slots with automatic fire off.
                return orderedVerb.IsStillUsableBy(pawn) ? orderedVerb : null;
            }

            if (targetCanBeChecked && pawn.Position.AdjacentTo8WayOrInside(target.Position))
            {
                return pawn.meleeVerbs.TryGetMeleeVerb(target);
            }

            Verb longestRangeVerb = null;
            float longestRange = 0f;
            List<ThingWithComps> equipment = comp.CachedWeapons;
            for (int i = 0; i < equipment.Count; i++)
            {
                ThingWithComps weapon = equipment[i];
                if (!weapon.def.IsRangedWeapon || !comp.AllowsAutomaticFire(weapon))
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
                    if (verb.caster != pawn) verb.caster = pawn;
                    if (verb.IsMeleeAttack || !verb.verbProps.isPrimary || !verb.IsStillUsableBy(pawn))
                    {
                        continue;
                    }

                    if (verb.verbProps.onlyManualCast && pawn.CurJob?.def == JobDefOf.Wait_Combat && !allowManualCastWeapons)
                    {
                        continue;
                    }

                    if (targetCanBeChecked && verb.CanHitTargetFrom(pawn.Position, target)) return verb;
                    float range = verb.EffectiveRange;
                    if (longestRangeVerb == null || range.CompareTo(longestRange) > 0)
                    {
                        longestRangeVerb = verb;
                        longestRange = range;
                    }
                }
            }

            return longestRangeVerb ?? pawn.meleeVerbs.TryGetMeleeVerb(target);
        }

        internal static bool IsManualFireOrder(Verb verb)
        {
            Job job = verb?.CasterPawn?.CurJob;
            return job?.playerForced == true && job.verbToUse == verb;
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
