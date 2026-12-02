using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ServoArmImplant
{
    public sealed partial class HediffComp_ServoArm
    {
        private List<ServoWeaponFireState> fireStates = new List<ServoWeaponFireState>();
        private Job activeAttackJob;
        private LocalTargetInfo sharedTarget = LocalTargetInfo.Invalid;
        private ThingWithComps leadWeapon;
        private bool fireIdleClean;
        private readonly List<Thing> claimedIndependentTargets = new List<Thing>(5);

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            TickServoEquipment();
            EnsureEquipmentCache();
            TickAuxiliaryFire();
            TickAuxiliaryMelee();
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            ExposeEquipmentData();
            ExposeMeleeData();
            Scribe_Collections.Look(ref fireStates, "servoWeaponFireStates", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ServoArmUtility.RegisterServoArmComp(Pawn, this);
                equipmentCacheReady = false;
                fireStatesDirty = meleeStatesDirty = true;
                fireIdleClean = meleeIdleClean = false;
                fireStates ??= new List<ServoWeaponFireState>();
                // Equipment Verbs are loaded independently. Reattach the auxiliary callbacks
                // before the first vanilla equipment tick can advance a saved burst.
                foreach (ServoWeaponFireState state in fireStates)
                {
                    if (state == null) continue;
                    state.RestoreAfterLoad(Pawn);
                    if (!AllowsAutomaticFire(state.Weapon)) state.DisableAutoFire(Pawn);
                }
            }
        }

        internal void NotifyLeadAttack(Verb verb, LocalTargetInfo target)
        {
            if (verb?.IsMeleeAttack == true)
            {
                NotifyLeadMelee(verb, target);
                return;
            }
            if (verb?.EquipmentSource == null || !verb.EquipmentSource.def.IsRangedWeapon
                || verb.IsMeleeAttack)
                return;

            activeAttackJob = Pawn.CurJob;
            sharedTarget = target;
            leadWeapon = verb.EquipmentSource;
            fireIdleClean = false;
        }

        internal void StopAuxiliaryFire()
        {
            StopAuxiliaryMelee();
            activeAttackJob = null;
            sharedTarget = LocalTargetInfo.Invalid;
            leadWeapon = null;
            if (fireStates == null) return;
            foreach (ServoWeaponFireState state in fireStates)
            {
                state?.Stop();
                state?.UnregisterRuntime();
            }
        }

        private void RestartAuxiliaryRangedFire()
        {
            activeAttackJob = null;
            sharedTarget = LocalTargetInfo.Invalid;
            leadWeapon = null;
            fireIdleClean = false;
            if (fireStates == null) return;
            foreach (ServoWeaponFireState state in fireStates) state?.ResetTargeting();
        }

        private void TickAuxiliaryFire()
        {
            Pawn pawn = Pawn;
            if (pawn?.equipment == null || pawn.Dead || pawn.Downed || !pawn.Spawned)
            {
                StopAuxiliaryFire();
                return;
            }

            SyncFireStates(pawn);
            Stance_Busy stance = pawn.stances?.curStance as Stance_Busy;
            Verb stanceVerb = stance?.verb;
            if (stance != null && stance.focusTarg.IsValid && stanceVerb?.EquipmentSource != null
                && !stanceVerb.IsMeleeAttack && stanceVerb.EquipmentSource.def.IsRangedWeapon)
                NotifyLeadAttack(stanceVerb, stance.focusTarg);

            if (activeAttackJob == null)
            {
                // A loaded auxiliary burst may have no surviving lead stance. Stop it once
                // before entering the allocation-free idle path.
                if (!fireIdleClean)
                    foreach (ServoWeaponFireState state in fireStates) state?.Stop();
                fireIdleClean = true;
                return;
            }

            bool sameAttackJob = activeAttackJob != null && pawn.CurJob == activeAttackJob;
            bool closeTarget = sharedTarget.IsValid
                && pawn.Position.AdjacentTo8WayOrInside(sharedTarget.Cell);
            bool validTarget = sharedTarget.IsValid && (!sharedTarget.HasThing
                || (!sharedTarget.Thing.Destroyed && sharedTarget.Thing.Spawned
                    && sharedTarget.Thing.Map == pawn.Map
                    && !(sharedTarget.Thing is Pawn victim && (victim.Dead
                        || victim.Downed && pawn.CurJob?.def != JobDefOf.AttackStatic))));
            bool hasRangedAttack = sameAttackJob && validTarget && !closeTarget
                && pawn.pather?.Moving != true && stanceVerb?.IsMeleeAttack != true
                && pawn.stances?.stunner.Stunned != true
                && !pawn.WorkTagIsDisabled(WorkTags.Violent | WorkTags.Shooting)
                && (pawn.CurJob?.def != JobDefOf.Wait_Combat || pawn.drafter?.FireAtWill != false);

            bool independentSearchAvailable = true;
            claimedIndependentTargets.Clear();
            if (IndependentTargeting && sharedTarget.HasThing)
                claimedIndependentTargets.Add(sharedTarget.Thing);

            for (int i = 0; i < fireStates.Count; i++)
            {
                ServoWeaponFireState state = fireStates[i];
                if (state.Weapon == leadWeapon) continue;
                if (!hasRangedAttack)
                {
                    state.Stop();
                    continue;
                }

                if (IndependentTargeting)
                    state.TickIndependent(this, claimedIndependentTargets,
                        ref independentSearchAvailable);
                else
                    state.Tick(this, sharedTarget);
            }

            if (!sameAttackJob || !validTarget || closeTarget)
            {
                activeAttackJob = null;
                sharedTarget = LocalTargetInfo.Invalid;
                leadWeapon = null;
            }
        }

        private void SyncFireStates(Pawn pawn)
        {
            if (!fireStatesDirty) return;
            fireStates ??= new List<ServoWeaponFireState>();
            List<ThingWithComps> equipment = cachedWeapons;
            for (int i = fireStates.Count - 1; i >= 0; i--)
            {
                ServoWeaponFireState state = fireStates[i];
                if (state?.Weapon == null || state.Weapon.Destroyed || !equipment.Contains(state.Weapon)
                    || !state.Weapon.def.IsRangedWeapon)
                {
                    state?.Stop();
                    state?.UnregisterRuntime();
                    fireStates.RemoveAt(i);
                }
            }

            for (int i = 0; i < equipment.Count; i++)
            {
                ThingWithComps weapon = equipment[i];
                if (!weapon.def.IsRangedWeapon) continue;
                bool exists = false;
                for (int j = 0; j < fireStates.Count; j++)
                    if (fireStates[j].Weapon == weapon) { exists = true; break; }
                if (!exists) fireStates.Add(new ServoWeaponFireState(weapon));
            }
            fireStatesDirty = false;
        }
    }

    public sealed class ServoWeaponFireState : IExposable
    {
        private ThingWithComps weapon;
        private LocalTargetInfo currentTarget = LocalTargetInfo.Invalid;
        private int warmupTicksLeft;
        private int nextFireTick;
        private bool auxiliaryActive;
        private Verb verb;
        private Action castCompleteCallback;
        private Action previousCastCompleteCallback;
        private bool runtimeRegistered;
        private Thing independentTarget;
        private int nextIndependentTargetSearchTick;
        private Predicate<Thing> independentTargetValidator;
        private Pawn independentSearchPawn;
        private List<Thing> independentSearchClaims;
        internal bool StartingAuxiliaryCast { get; private set; }

        public ServoWeaponFireState() { }
        internal ServoWeaponFireState(ThingWithComps weapon) { this.weapon = weapon; }
        internal ThingWithComps Weapon => weapon;
        internal Pawn Pawn => verb?.CasterPawn;

        internal void TickIndependent(HediffComp_ServoArm comp, List<Thing> claimedTargets,
            ref bool searchAvailable)
        {
            Pawn pawn = comp.Pawn;
            if (!comp.AllowsAutomaticFire(weapon)
                || !ResolveVerb(pawn) || verb.verbProps.onlyManualCast)
            {
                Stop();
                return;
            }

            Thing fallbackTarget = IsIndependentTargetUsable(pawn, independentTarget, false)
                ? independentTarget : null;
            if (fallbackTarget != null && !claimedTargets.Contains(fallbackTarget))
            {
                claimedTargets.Add(fallbackTarget);
                if (!TickResolved(pawn, fallbackTarget, false))
                {
                    independentTarget = null;
                    nextIndependentTargetSearchTick = 0;
                }
                return;
            }

            int ticks = Find.TickManager.TicksGame;
            bool targetValidated = false;
            bool searchedThisTick = false;
            if (searchAvailable && ticks >= nextIndependentTargetSearchTick)
            {
                searchAvailable = false;
                searchedThisTick = true;
                nextIndependentTargetSearchTick = ticks + 30;
                independentSearchPawn = pawn;
                independentSearchClaims = claimedTargets;
                independentTargetValidator ??= IsUnclaimedIndependentTarget;
                try
                {
                    IAttackTarget target = AttackTargetFinder.BestAttackTarget(
                        pawn,
                        TargetScanFlags.NeedThreat | TargetScanFlags.NeedAutoTargetable,
                        independentTargetValidator,
                        0f,
                        verb.EffectiveRange);
                    independentTarget = target?.Thing;
                }
                finally
                {
                    independentSearchPawn = null;
                    independentSearchClaims = null;
                }

                if (independentTarget != null)
                {
                    targetValidated = true;
                    claimedTargets.Add(independentTarget);
                }
            }

            if (independentTarget == null)
            {
                for (int i = 0; i < claimedTargets.Count; i++)
                {
                    Thing claimedTarget = claimedTargets[i];
                    if (!IsIndependentTargetUsable(pawn, claimedTarget, true)) continue;
                    independentTarget = claimedTarget;
                    targetValidated = true;
                    break;
                }
            }

            if (!TickResolved(pawn,
                    independentTarget == null ? LocalTargetInfo.Invalid : independentTarget,
                    targetValidated))
            {
                independentTarget = null;
                if (!searchedThisTick) nextIndependentTargetSearchTick = 0;
            }
        }

        private bool IsUnclaimedIndependentTarget(Thing target)
        {
            return IsIndependentTargetUsable(independentSearchPawn, target, true)
                && !independentSearchClaims.Contains(target);
        }

        private bool IsIndependentTargetUsable(Pawn pawn, Thing target, bool requireLineOfSight)
        {
            if (pawn == null || target == null || target.Destroyed || !target.Spawned
                || target.Map != pawn.Map
                || target == pawn || !target.HostileTo(pawn))
                return false;
            if (target is Pawn victim && (victim.Dead || victim.Downed)) return false;
            return !requireLineOfSight || verb.CanHitTargetFrom(pawn.Position, target);
        }

        internal void Tick(HediffComp_ServoArm comp, LocalTargetInfo target)
        {
            Pawn pawn = comp.Pawn;
            // Manual-only attacks still require an explicit player order.
            if (!comp.AllowsAutomaticFire(weapon)
                || !ResolveVerb(pawn) || verb.verbProps.onlyManualCast)
            {
                Stop();
                return;
            }

            TickResolved(pawn, target, false);
        }

        private bool TickResolved(Pawn pawn, LocalTargetInfo target, bool targetValidated)
        {
            RegisterRuntime();
            // Every equipped Verb already advances once in EquipmentTrackerTick / CompEquippable.
            // Only advance the independent warmup here; never double-tick a burst.
            if (verb.state == VerbState.Bursting) return true;
            int ticks = Find.TickManager.TicksGame;
            // After a shot, warmup remains untouched throughout cooldown. Defer LOS until
            // it can advance. Keep the zero-warmup retry path's visibility/reset behavior.
            if (ticks < nextFireTick && warmupTicksLeft > 0) return true;
            if (!target.IsValid)
            {
                ClearWarmup();
                return false;
            }
            if (verb.ApparelPreventsShooting())
            {
                ClearWarmup();
                return true;
            }
            if (!targetValidated && !verb.CanHitTargetFrom(pawn.Position, target))
            {
                ClearWarmup();
                return false;
            }

            if (!SameTarget(currentTarget, target))
            {
                currentTarget = target;
                warmupTicksLeft = WarmupTicks(pawn);
            }

            if (!AdvanceWarmup(ticks)) return true;

            StartingAuxiliaryCast = true;
            try
            {
                LocalTargetInfo castTarget = verb.verbProps.ai_RangedAlawaysShootGroundBelowTarget
                    ? (LocalTargetInfo)target.Cell : target;
                if (verb.TryStartCastOn(castTarget, false, true, pawn.CurJob?.preventFriendlyFire == true, true))
                    warmupTicksLeft = WarmupTicks(pawn);
                else
                    nextFireTick = ticks + 10;
            }
            finally
            {
                StartingAuxiliaryCast = false;
            }
            return true;
        }

        internal bool AdvanceWarmup(int ticks)
        {
            if (ticks < nextFireTick) return false;
            if (warmupTicksLeft > 0) warmupTicksLeft--;
            return warmupTicksLeft <= 0;
        }

        private void ClearWarmup()
        {
            currentTarget = LocalTargetInfo.Invalid;
            warmupTicksLeft = 0;
        }

        internal void Stop(bool includeLeadCast = false)
        {
            // Do not reset a Verb that belongs to the pawn's original attack stance.
            if ((runtimeRegistered || includeLeadCast) && verb != null && verb.state == VerbState.Bursting)
            {
                nextFireTick = Math.Max(nextFireTick, Find.TickManager.TicksGame
                    + Math.Max(1, verb.verbProps.AdjustedCooldownTicks(verb, Pawn)));
                verb.Reset();
            }
            independentTarget = null;
            nextIndependentTargetSearchTick = 0;
            ClearWarmup();
        }

        internal void ResetTargeting()
        {
            Stop();
        }

        internal void DisableAutoFire(Pawn pawn)
        {
            // A servo weapon can also lead vanilla's attack. Cancel that warmup/burst
            // immediately, retaining cooldown so toggling cannot accelerate firing.
            ResolveVerb(pawn, restoring: true);
            Stop(includeLeadCast: true);
            if (pawn.stances?.curStance is Stance_Warmup warmup
                && warmup.verb?.EquipmentSource == weapon)
                pawn.stances.CancelBusyStanceSoft();
        }

        internal bool PrepareForVanillaCast()
        {
            if (verb?.state == VerbState.Bursting || Find.TickManager.TicksGame < nextFireTick)
                return false;
            UnregisterRuntime();
            ClearWarmup();
            return true;
        }

        internal void UnregisterRuntime()
        {
            if (runtimeRegistered && verb != null)
                ServoAuxiliaryRegistry.Unregister(verb);
            runtimeRegistered = false;
            auxiliaryActive = false;
            if (verb != null && castCompleteCallback != null && verb.castCompleteCallback == castCompleteCallback)
                verb.castCompleteCallback = previousCastCompleteCallback;
        }

        private bool ResolveVerb(Pawn pawn, bool restoring = false)
        {
            if (weapon == null || weapon.Destroyed) return false;
            List<Verb> verbs = weapon.GetComp<CompEquippable>()?.AllVerbs;
            Verb resolved = null;
            if (verbs != null)
            {
                foreach (Verb candidate in verbs)
                {
                    if (!candidate.IsMeleeAttack && candidate.verbProps.isPrimary
                        && (restoring || candidate.IsStillUsableBy(pawn)))
                    {
                        resolved = candidate;
                        break;
                    }
                }
            }
            if (resolved == null) return false;
            if (verb != resolved)
            {
                UnregisterRuntime();
                verb = resolved;
                castCompleteCallback = HandleCastComplete;
                previousCastCompleteCallback = verb.castCompleteCallback;
            }
            verb.caster = pawn;
            return true;
        }

        private void RegisterRuntime()
        {
            if (!runtimeRegistered && verb != null)
            {
                previousCastCompleteCallback = verb.castCompleteCallback;
                ServoAuxiliaryRegistry.Register(verb, this);
                runtimeRegistered = true;
                auxiliaryActive = true;
            }
            if (verb != null && verb.castCompleteCallback != castCompleteCallback)
                verb.castCompleteCallback = castCompleteCallback;
        }

        private void HandleCastComplete()
        {
            if (verb != null && Pawn != null)
                nextFireTick = Find.TickManager.TicksGame
                    + Math.Max(1, verb.verbProps.AdjustedCooldownTicks(verb, Pawn));
            previousCastCompleteCallback?.Invoke();
        }

        private int WarmupTicks(Pawn pawn)
        {
            if (verb.WarmupTime <= 0f) return 0;
            return Math.Max(0, GenTicks.SecondsToTicks(verb.WarmupTime * pawn.GetStatValue(StatDefOf.AimingDelayFactor)));
        }

        private static bool SameTarget(LocalTargetInfo left, LocalTargetInfo right)
        {
            return left.HasThing || right.HasThing ? left.Thing == right.Thing : left.Cell == right.Cell;
        }

        internal void RestoreAfterLoad(Pawn pawn)
        {
            bool restoreAuxiliary = auxiliaryActive;
            if (restoreAuxiliary && ResolveVerb(pawn, true)) RegisterRuntime();
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref weapon, "weapon");
            Scribe_Values.Look(ref warmupTicksLeft, "warmupTicksLeft", 0);
            Scribe_Values.Look(ref nextFireTick, "nextFireTick", 0);
            Scribe_Values.Look(ref auxiliaryActive, "auxiliaryActive", false);
            Scribe_TargetInfo.Look(ref currentTarget, "currentTarget");
        }
    }

    internal static class ServoAuxiliaryRegistry
    {
        private static readonly ConditionalWeakTable<Verb, ServoWeaponFireState> ActiveVerbs =
            new ConditionalWeakTable<Verb, ServoWeaponFireState>();

        internal static void Register(Verb verb, ServoWeaponFireState state)
        {
            ActiveVerbs.Remove(verb);
            ActiveVerbs.Add(verb, state);
        }

        internal static void Unregister(Verb verb)
        {
            if (verb != null) ActiveVerbs.Remove(verb);
        }

        internal static bool TryGet(Verb verb, out ServoWeaponFireState state)
        {
            state = null;
            return verb != null && ActiveVerbs.TryGetValue(verb, out state);
        }
    }

    internal static class ServoVerbUtility
    {
        internal static bool CasterIsPawnOutsideAuxiliaryFire(Verb verb)
        {
            return verb != null && verb.CasterIsPawn && !ServoAuxiliaryRegistry.TryGet(verb, out _)
                && !ServoMeleeRuntime.TryGet(verb, out _);
        }

        internal static IEnumerable<CodeInstruction> ReplaceCasterIsPawn(
            IEnumerable<CodeInstruction> instructions, int matchesToSkip = 0)
        {
            MethodInfo getter = AccessTools.PropertyGetter(typeof(Verb), nameof(Verb.CasterIsPawn));
            MethodInfo replacement = AccessTools.Method(typeof(ServoVerbUtility), nameof(CasterIsPawnOutsideAuxiliaryFire));
            int match = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(getter))
                {
                    if (match >= matchesToSkip)
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = replacement;
                    }
                    match++;
                }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch]
    internal static class Patch_AuxiliaryVerbPawnStance
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Verb), nameof(Verb.TryStartCastOn), new[]
            {
                typeof(LocalTargetInfo), typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool)
            });
            yield return AccessTools.Method(typeof(Verb), nameof(Verb.Notify_EquipmentLost));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            return ServoVerbUtility.ReplaceCasterIsPawn(instructions);
        }
    }

    [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn), new[]
    {
        typeof(LocalTargetInfo), typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool)
    })]
    internal static class Patch_ServoLeadCast
    {
        private static bool Prefix(Verb __instance, ref bool __result)
        {
            if (!__instance.IsMeleeAttack
                && __instance.EquipmentSource?.def.IsRangedWeapon == true
                && ServoArmUtility.GetServoArmComp(__instance.CasterPawn)
                    ?.AllowsAutomaticFire(__instance.EquipmentSource) == false
                && !ServoArmUtility.IsManualFireOrder(__instance))
            {
                __result = false;
                return false;
            }
            if (__instance.IsMeleeAttack && !ServoMeleeRuntime.TryGet(__instance, out _))
            {
                HediffComp_ServoArm comp = ServoArmUtility.GetServoArmComp(__instance.CasterPawn);
                if (comp != null && !comp.CanStartLeadMelee(__instance))
                {
                    __result = false;
                    return false;
                }
            }
            if (!ServoAuxiliaryRegistry.TryGet(__instance, out ServoWeaponFireState state)
                || state.StartingAuxiliaryCast) return true;
            if (state.PrepareForVanillaCast()) return true;
            __result = false;
            return false;
        }

        private static void Postfix(Verb __instance, LocalTargetInfo castTarg, bool __result)
        {
            if (!__result || ServoAuxiliaryRegistry.TryGet(__instance, out _)
                || ServoMeleeRuntime.TryGet(__instance, out _)) return;
            ServoArmUtility.GetServoArmComp(__instance.CasterPawn)?.NotifyLeadAttack(__instance, castTarg);
        }
    }

    [HarmonyPatch(typeof(Verb), "TryCastNextBurstShot")]
    internal static class Patch_AuxiliaryVerbBurst
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            // Keep pawn-specific shot notifications, suppress only shared stance writes.
            return ServoVerbUtility.ReplaceCasterIsPawn(instructions, 1);
        }
    }

    [HarmonyPatch(typeof(Projectile), "Launch", new[]
    {
        typeof(Thing), typeof(Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
        typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef)
    })]
    internal static class Patch_AuxiliaryProjectileOrigin
    {
        private static void Prefix(Thing launcher, Thing equipment, ref Vector3 origin)
        {
            if (launcher is Pawn pawn && equipment is ThingWithComps weapon
                && ServoArmRenderingUtility.TryGetClawPosition(pawn, weapon, out Vector3 claw))
                origin = claw;
        }
    }
}
