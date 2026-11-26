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
        private List<ServoWeaponMeleeState> meleeStates = new List<ServoWeaponMeleeState>();
        private Job activeMeleeJob;
        private LocalTargetInfo meleeTarget = LocalTargetInfo.Invalid;
        private ThingWithComps leadMeleeWeapon;
        private bool restoreMeleeStanceAfterLoad;
        private bool meleeIdleClean;

        private void ExposeMeleeData()
        {
            Scribe_Collections.Look(ref meleeStates, "servoWeaponMeleeStates", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                meleeStates ??= new List<ServoWeaponMeleeState>();
                restoreMeleeStanceAfterLoad = true;
                foreach (ServoWeaponMeleeState state in meleeStates) state?.RestoreAfterLoad(Pawn);
            }
        }

        internal bool CanStartLeadMelee(Verb verb)
        {
            ThingWithComps weapon = verb.EquipmentSource;
            ServoWeaponMeleeState state = weapon == null ? null : GetMeleeState(weapon);
            return state == null || state.Ready(Find.TickManager.TicksGame);
        }

        internal void NotifyLeadMelee(Verb verb, LocalTargetInfo target)
        {
            AdoptMeleeTarget(verb, target);
            if (verb.EquipmentSource != null)
                GetMeleeState(verb.EquipmentSource)?.RecordSwing(Pawn, target, verb,
                    Find.TickManager.TicksGame, verb.verbProps.AdjustedCooldownTicks(verb, Pawn));
        }

        private void AdoptMeleeTarget(Verb verb, LocalTargetInfo target)
        {
            activeMeleeJob = Pawn.CurJob;
            meleeTarget = target;
            leadMeleeWeapon = verb.EquipmentSource;
            meleeIdleClean = false;
        }

        internal bool TryGetMeleeAnimation(ThingWithComps weapon, out float angle, out float offset)
        {
            angle = offset = 0f;
            ServoWeaponMeleeState state = FindMeleeState(weapon);
            return state != null && state.TryAnimation(Find.TickManager.TicksGame, out angle, out offset);
        }

        private ServoWeaponMeleeState GetMeleeState(ThingWithComps weapon)
        {
            if (!ServoArmUtility.IsSupportedWeapon(weapon) || !ContainsWeapon(weapon))
                return null;
            meleeStates ??= new List<ServoWeaponMeleeState>();
            ServoWeaponMeleeState state = FindMeleeState(weapon);
            if (state == null)
            {
                state = new ServoWeaponMeleeState(weapon);
                meleeStates.Add(state);
            }
            return state;
        }

        private ServoWeaponMeleeState FindMeleeState(ThingWithComps weapon)
        {
            if (meleeStates != null)
                for (int i = 0; i < meleeStates.Count; i++)
                    if (meleeStates[i]?.Weapon == weapon) return meleeStates[i];
            return null;
        }

        private void SyncMeleeStates()
        {
            if (!meleeStatesDirty) return;
            meleeStates ??= new List<ServoWeaponMeleeState>();
            for (int i = meleeStates.Count - 1; i >= 0; i--)
            {
                ServoWeaponMeleeState state = meleeStates[i];
                if (state?.Weapon == null || !cachedWeapons.Contains(state.Weapon))
                {
                    state?.Stop();
                    meleeStates.RemoveAt(i);
                }
            }
            for (int i = 0; i < cachedWeapons.Count; i++)
                GetMeleeState(cachedWeapons[i]);
            meleeStatesDirty = false;
        }

        private void TickAuxiliaryMelee()
        {
            Pawn pawn = Pawn;
            if (pawn?.equipment == null || !pawn.Spawned || pawn.Dead || pawn.Downed)
            {
                StopAuxiliaryMelee();
                return;
            }

            SyncMeleeStates();

            // Reconstruct the active target from vanilla's saved stance, without restarting
            // a lead weapon's cooldown on every tick.
            Stance_Busy stance = pawn.stances?.curStance as Stance_Busy;
            if (restoreMeleeStanceAfterLoad && stance?.verb?.IsMeleeAttack == true && stance.focusTarg.HasThing)
            {
                AdoptMeleeTarget(stance.verb, stance.focusTarg);
            }
            restoreMeleeStanceAfterLoad = false;
            if (activeMeleeJob == null)
            {
                if (!meleeIdleClean)
                    foreach (ServoWeaponMeleeState state in meleeStates) state?.Stop();
                meleeIdleClean = true;
                return;
            }
            if (activeMeleeJob != null && pawn.CurJob == activeMeleeJob
                && stance?.verb?.IsMeleeAttack == true && stance.verb.EquipmentSource == leadMeleeWeapon)
                GetMeleeState(leadMeleeWeapon)?.ObserveLeadStance(stance);

            bool allowed = activeMeleeJob != null && pawn.CurJob == activeMeleeJob
                && pawn.stances?.stunner.Stunned != true && pawn.pather?.Moving != true
                && !pawn.WorkTagIsDisabled(WorkTags.Violent)
                && pawn.MentalStateDef != MentalStateDefOf.SocialFighting
                && (stance == null || stance.verb?.IsMeleeAttack == true);
            bool targetInReach = ServoMeleeRuntime.ValidContactTarget(pawn, meleeTarget);
            if (allowed && targetInReach)
            {
                int now = Find.TickManager.TicksGame;
                bool revalidateTarget = false;
                foreach (ServoWeaponMeleeState state in meleeStates)
                {
                    if (state.Weapon == leadMeleeWeapon || !state.Ready(now)) continue;
                    // Only a weapon that actually started a cast can have changed the victim.
                    // Cooldown states therefore do no target/map/health work.
                    if (revalidateTarget)
                    {
                        targetInReach = pawn.CurJob == activeMeleeJob
                            && ServoMeleeRuntime.ValidContactTarget(pawn, meleeTarget);
                        if (!targetInReach) break;
                    }
                    revalidateTarget = state.TickReady(pawn, meleeTarget, now);
                }
            }
            else
            {
                foreach (ServoWeaponMeleeState state in meleeStates)
                    if (state.Weapon != leadMeleeWeapon) state.Stop();
            }
            if (!allowed || !targetInReach)
            {
                activeMeleeJob = null;
                meleeTarget = LocalTargetInfo.Invalid;
                leadMeleeWeapon = null;
            }
        }

        private void StopAuxiliaryMelee()
        {
            activeMeleeJob = null;
            meleeTarget = LocalTargetInfo.Invalid;
            leadMeleeWeapon = null;
            if (meleeStates == null) return;
            foreach (ServoWeaponMeleeState state in meleeStates) state?.Stop();
        }
    }

    public sealed class ServoWeaponMeleeState : IExposable
    {
        // Separate scratch buffers for nested selections (modded stat/verb callbacks can
        // reenter selection). Return them in finally and never retain pawns or targets.
        [ThreadStatic] private static MeleeSelectionBuffer freeSelectionBuffers;

        private sealed class MeleeSelectionBuffer
        {
            internal readonly List<Verb> Usable = new List<Verb>(8);
            internal readonly List<VerbEntry> Entries = new List<VerbEntry>(8);
            internal readonly List<float> InitialWeights = new List<float>(8);
            internal readonly List<VerbSelectionCategory> Categories = new List<VerbSelectionCategory>(8);
            internal readonly Func<VerbEntry, float> Weight;
            internal Thing Target;
            internal MeleeSelectionBuffer Next;

            internal MeleeSelectionBuffer() { Weight = SelectionWeight; }
            private float SelectionWeight(VerbEntry entry) => entry.GetSelectionWeight(Target);
        }

        private ThingWithComps weapon;
        private int nextMeleeTick;
        private int lastSwingTick = -99999;
        private int swingDuration = 18;
        private float swingAimAngle;
        private Verb activeVerb;
        private Action previousCallback;
        private Action completionCallback;
        private static bool? useCompatibilityWeightPath;

        public ServoWeaponMeleeState() { }
        internal ServoWeaponMeleeState(ThingWithComps weapon) { this.weapon = weapon; }
        internal ThingWithComps Weapon => weapon;
        internal bool Ready(int tick) => tick >= nextMeleeTick && activeVerb?.state != VerbState.Bursting;

        internal void Tick(Pawn pawn, LocalTargetInfo target)
        {
            int now = Find.TickManager.TicksGame;
            if (!Ready(now) || !ServoMeleeRuntime.ValidContactTarget(pawn, target)) return;
            TickReady(pawn, target, now);
        }

        // The scheduler has already checked contact and cooldown. Return true only when a
        // cast started, so the next ready weapon knows that the victim may have changed.
        internal bool TickReady(Pawn pawn, LocalTargetInfo target, int now)
        {
            Verb verb = SelectVerb(weapon, pawn, target.Thing);
            if (verb == null || !verb.CanHitTargetFrom(pawn.Position, target)) return false;

            int cooldown = Math.Max(1, verb.verbProps.AdjustedCooldownTicks(verb, pawn));
            // All maneuvers on this weapon share this timer, including misses and dodges.
            float aim = (target.Cell - pawn.Position).AngleFlat;
            Attach(verb);
            try
            {
                bool started = verb.TryStartCastOn(target, false, true, false, true);
                if (started)
                {
                    RecordSwing(pawn, target, verb, now, cooldown);
                    swingAimAngle = aim;
                    return true;
                }
                else
                    nextMeleeTick = Math.Max(nextMeleeTick, now + 10);
            }
            finally
            {
                if (activeVerb?.state != VerbState.Bursting) Detach();
            }
            return false;
        }

        internal static Verb SelectVerb(ThingWithComps weapon, Pawn pawn, Thing target)
        {
            List<Verb> verbs = weapon?.GetComp<CompEquippable>()?.AllVerbs;
            if (verbs == null) return null;
            if (target == null)
            {
                foreach (Verb verb in verbs)
                    if (verb.IsMeleeAttack && verb.IsStillUsableBy(pawn) && verb.IsUsableOn(null)) return verb;
                return null;
            }
            MeleeSelectionBuffer buffer = freeSelectionBuffers;
            if (buffer == null) buffer = new MeleeSelectionBuffer();
            else freeSelectionBuffers = buffer.Next;
            buffer.Next = null;
            buffer.Target = target;
            try
            {
                List<Verb> usable = buffer.Usable;
                foreach (Verb verb in verbs)
                    if (verb.IsMeleeAttack && verb.IsStillUsableBy(pawn) && verb.IsUsableOn(target))
                        usable.Add(verb);
                if (usable.Count == 0) return null;
                if (usable.Count == 1) return usable[0];

                List<VerbEntry> entries = buffer.Entries;
                if (UseCompatibilityWeightPath())
                {
                    float highest = 0f;
                    foreach (Verb verb in usable)
                        highest = Math.Max(highest, VerbUtility.InitialVerbWeight(verb, pawn));
                    foreach (Verb verb in usable) entries.Add(new VerbEntry(verb, pawn, usable, highest));
                }
                else
                {
                    // This is the 1.7 Pawn_MeleeVerbs algorithm: calculate each dynamic
                    // initial weight once, classify once, then construct final weights.
                    List<float> weights = buffer.InitialWeights;
                    float highest = 0f;
                    foreach (Verb verb in usable)
                    {
                        float weight = VerbUtility.InitialVerbWeight(verb, pawn);
                        weights.Add(weight);
                        if (weight > highest) highest = weight;
                    }
                    List<VerbSelectionCategory> categories = buffer.Categories;
                    int bestCount = 0;
                    int midCount = 0;
                    for (int i = 0; i < weights.Count; i++)
                    {
                        VerbSelectionCategory category =
                            VerbUtility.SelectionCategoryForWeight(weights[i], highest);
                        categories.Add(category);
                        if (category == VerbSelectionCategory.Best) bestCount++;
                        else if (category == VerbSelectionCategory.Mid) midCount++;
                    }
                    for (int i = 0; i < usable.Count; i++)
                    {
                        VerbSelectionCategory category = categories[i];
                        int count = category == VerbSelectionCategory.Best ? bestCount : midCount;
                        entries.Add(new VerbEntry(usable[i],
                            VerbUtility.FinalSelectionWeightFor(category, count)));
                    }
                }
                return entries.TryRandomElementByWeight(buffer.Weight, out VerbEntry selected) ? selected.verb : null;
            }
            finally
            {
                buffer.Target = null;
                buffer.Usable.Clear();
                buffer.Entries.Clear();
                buffer.InitialWeights.Clear();
                buffer.Categories.Clear();
                buffer.Next = freeSelectionBuffers;
                freeSelectionBuffers = buffer;
            }
        }

        private static bool UseCompatibilityWeightPath()
        {
            if (!useCompatibilityWeightPath.HasValue)
            {
                MethodInfo finalWeight = AccessTools.Method(typeof(VerbUtility),
                    nameof(VerbUtility.FinalSelectionWeight));
                MethodInfo getCategory = AccessTools.Method(typeof(VerbUtility),
                    nameof(VerbUtility.GetSelectionCategory));
                useCompatibilityWeightPath = Harmony.GetPatchInfo(finalWeight) != null
                    || Harmony.GetPatchInfo(getCategory) != null;
            }
            return useCompatibilityWeightPath.Value;
        }

        internal void RecordSwing(Pawn pawn, LocalTargetInfo target, Verb verb, int now, int cooldown)
        {
            nextMeleeTick = Math.Max(nextMeleeTick, now + Math.Max(1, cooldown));
            lastSwingTick = now;
            swingDuration = Math.Min(24, Math.Max(8, cooldown / 2));
            swingAimAngle = target.IsValid ? (target.Cell - pawn.Position).AngleFlat : pawn.Rotation.AsAngle;
        }

        internal void ObserveLeadStance(Stance_Busy stance)
        {
            if (lastSwingTick < stance.startedTick)
            {
                lastSwingTick = stance.startedTick;
                swingDuration = Math.Min(24, Math.Max(8, stance.ticksLeft / 2));
                swingAimAngle = (stance.focusTarg.Cell - stance.verb.CasterPawn.Position).AngleFlat;
            }
            nextMeleeTick = Math.Max(nextMeleeTick, Find.TickManager.TicksGame + stance.ticksLeft);
        }

        internal bool TryAnimation(int now, out float angle, out float offset)
        {
            angle = swingAimAngle;
            offset = 0f;
            int elapsed = now - lastSwingTick;
            if (elapsed < 0 || elapsed >= swingDuration) return false;
            offset = SwingOffset((float)elapsed / swingDuration);
            return true;
        }

        internal static float SwingOffset(float progress)
        {
            if (progress <= 0f || progress >= 1f) return 0f;
            return -Mathf.Sin(progress * Mathf.PI * 2f) * 40f;
        }

        private void Attach(Verb verb)
        {
            Detach();
            activeVerb = verb;
            previousCallback = verb.castCompleteCallback;
            completionCallback ??= Completed;
            verb.castCompleteCallback = completionCallback;
            ServoMeleeRuntime.Register(verb, this);
        }

        private void Completed()
        {
            if (activeVerb != null)
                nextMeleeTick = Math.Max(nextMeleeTick, Find.TickManager.TicksGame
                    + Math.Max(1, activeVerb.verbProps.AdjustedCooldownTicks(activeVerb, activeVerb.CasterPawn)));
            previousCallback?.Invoke();
        }

        private void Detach()
        {
            if (activeVerb == null) return;
            ServoMeleeRuntime.Unregister(activeVerb);
            if (activeVerb.castCompleteCallback == completionCallback)
                activeVerb.castCompleteCallback = previousCallback;
            activeVerb = null;
            previousCallback = null;
        }

        internal void Stop()
        {
            if (activeVerb?.state == VerbState.Bursting)
            {
                Completed();
                activeVerb.Reset();
            }
            Detach();
        }

        internal void RestoreAfterLoad(Pawn pawn)
        {
            if (activeVerb != null && activeVerb.EquipmentSource == weapon)
            {
                activeVerb.caster = pawn;
                Verb savedVerb = activeVerb;
                activeVerb = null;
                Attach(savedVerb);
            }
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref weapon, "weapon");
            Scribe_References.Look(ref activeVerb, "activeVerb");
            Scribe_Values.Look(ref nextMeleeTick, "nextMeleeTick", 0);
            Scribe_Values.Look(ref lastSwingTick, "lastSwingTick", -99999);
            Scribe_Values.Look(ref swingDuration, "swingDuration", 18);
            Scribe_Values.Look(ref swingAimAngle, "swingAimAngle", 0f);
        }
    }

    internal static class ServoMeleeRuntime
    {
        private static readonly ConditionalWeakTable<Verb, ServoWeaponMeleeState> Active =
            new ConditionalWeakTable<Verb, ServoWeaponMeleeState>();
        [ThreadStatic] internal static Verb Executing;

        internal static void Register(Verb verb, ServoWeaponMeleeState state)
        {
            Active.Remove(verb);
            Active.Add(verb, state);
        }
        internal static void Unregister(Verb verb) => Active.Remove(verb);
        internal static bool TryGet(Verb verb, out ServoWeaponMeleeState state)
        {
            state = null;
            return verb != null && Active.TryGetValue(verb, out state);
        }

        internal static bool ValidContactTarget(Pawn pawn, LocalTargetInfo target)
        {
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed
                || pawn.stances?.stunner.Stunned == true
                || !target.HasThing || target.Thing.Destroyed || !target.Thing.Spawned
                || target.Thing.Map != pawn.Map || !pawn.Position.AdjacentTo8WayOrInside(target.Cell)) return false;
            if (target.Thing is Pawn victim && (victim.Dead
                || victim.Downed && pawn.CurJob?.killIncappedTarget != true)) return false;
            return true;
        }

        internal static bool FullBodyBusyForMelee(Pawn_StanceTracker tracker)
        {
            if (Executing?.CasterPawn?.stances == tracker && TryGet(Executing, out _))
                return tracker.stunner.Stunned;
            return tracker.FullBodyBusy;
        }

        internal static void NotifyMeleeAnimation(Pawn_DrawTracker drawer, Thing target)
        {
            // The lead retains vanilla body jitter. Each servo weapon animates separately,
            // rather than stacking five body lunges into the pawn's shared drawer.
            if (Executing != null && TryGet(Executing, out _)) return;
            drawer.Notify_MeleeAttackOn(target);
        }
    }

    [HarmonyPatch(typeof(Verb_MeleeAttack), "TryCastShot")]
    internal static class Patch_ServoMeleeShot
    {
        private static void Prefix(Verb __instance, out Verb __state)
        {
            __state = ServoMeleeRuntime.Executing;
            ServoMeleeRuntime.Executing = ServoMeleeRuntime.TryGet(__instance, out _) ? __instance : null;
        }
        private static void Finalizer(Verb __state) => ServoMeleeRuntime.Executing = __state;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo busy = AccessTools.PropertyGetter(typeof(Pawn_StanceTracker), nameof(Pawn_StanceTracker.FullBodyBusy));
            MethodInfo notify = AccessTools.Method(typeof(Pawn_DrawTracker), nameof(Pawn_DrawTracker.Notify_MeleeAttackOn));
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(busy))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(ServoMeleeRuntime), nameof(ServoMeleeRuntime.FullBodyBusyForMelee));
                }
                else if (instruction.Calls(notify))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(ServoMeleeRuntime), nameof(ServoMeleeRuntime.NotifyMeleeAnimation));
                }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_MeleeVerbs), nameof(Pawn_MeleeVerbs.TryGetMeleeVerb))]
    internal static class Patch_ServoHandMeleeVerb
    {
        private static bool Prefix(Pawn_MeleeVerbs __instance, Thing target, ref Verb __result)
        {
            Pawn pawn = __instance.Pawn;
            if (!ServoArmUtility.HasServoArm(pawn) || pawn.MentalStateDef == MentalStateDefOf.SocialFighting) return true;
            ThingWithComps hand = ServoArmUtility.HandWeapon(pawn);
            Verb verb = ServoWeaponMeleeState.SelectVerb(hand, pawn, target);
            if (verb == null) return true;
            __result = verb;
            return false;
        }
    }
}
