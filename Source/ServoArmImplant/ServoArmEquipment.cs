using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ServoArmImplant
{
    public sealed partial class HediffComp_ServoArm
    {
        private ServoWeaponSlot servoSlot0;
        private ServoWeaponSlot servoSlot1;
        private ServoWeaponSlot servoSlot2;
        private ServoWeaponSlot servoSlot3;

        // Version 1 saves used Pawn_EquipmentTracker for these slots. Keep the old fields
        // only long enough to move their contents into notification-free containers.
        private Pawn_EquipmentTracker legacyServoSlot0;
        private Pawn_EquipmentTracker legacyServoSlot1;
        private Pawn_EquipmentTracker legacyServoSlot2;
        private Pawn_EquipmentTracker legacyServoSlot3;
        private int equipmentStorageVersion = 2;
        private int autoFireDisabledSlots;
        private bool independentTargeting;

        [ThreadStatic] private static bool suppressLegacyEquipmentRemoval;

        private readonly List<ThingWithComps> cachedWeapons = new List<ThingWithComps>(5);
        private readonly List<ThingWithComps> cachedServoWeapons = new List<ThingWithComps>(4);
        private ThingWithComps cachedHandWeapon;
        private bool equipmentCacheReady;
        private bool fireStatesDirty = true;
        private bool meleeStatesDirty = true;

        private void ExposeEquipmentData()
        {
            if (Scribe.mode != LoadSaveMode.Saving)
            {
                Scribe_Deep.Look(ref legacyServoSlot0, "servoArmSlot0", Pawn);
                Scribe_Deep.Look(ref legacyServoSlot1, "servoArmSlot1", Pawn);
                Scribe_Deep.Look(ref legacyServoSlot2, "servoArmSlot2", Pawn);
                Scribe_Deep.Look(ref legacyServoSlot3, "servoArmSlot3", Pawn);
            }

            EnsureServoSlots();
            Scribe_Deep.Look(ref servoSlot0, "servoArmWeaponSlot0", Pawn);
            Scribe_Deep.Look(ref servoSlot1, "servoArmWeaponSlot1", Pawn);
            Scribe_Deep.Look(ref servoSlot2, "servoArmWeaponSlot2", Pawn);
            Scribe_Deep.Look(ref servoSlot3, "servoArmWeaponSlot3", Pawn);
            Scribe_Values.Look(ref equipmentStorageVersion, "servoArmEquipmentVersion", 0);
            Scribe_Values.Look(ref autoFireDisabledSlots, "servoArmAutoFireDisabledSlots", 0);
            Scribe_Values.Look(ref independentTargeting, "servoArmIndependentTargeting", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                EnsureServoSlots();
                if (equipmentStorageVersion < 2)
                {
                    MigrateLegacyServoSlot(legacyServoSlot0, 0);
                    MigrateLegacyServoSlot(legacyServoSlot1, 1);
                    MigrateLegacyServoSlot(legacyServoSlot2, 2);
                    MigrateLegacyServoSlot(legacyServoSlot3, 3);
                    if (equipmentStorageVersion < 1) MigrateLegacyEquipment();
                    equipmentStorageVersion = 2;
                }
                legacyServoSlot0 = legacyServoSlot1 = legacyServoSlot2 = legacyServoSlot3 = null;
                MarkEquipmentDirty();
            }
        }

        private void EnsureServoSlots()
        {
            Pawn pawn = Pawn;
            if (pawn == null) return;
            servoSlot0 ??= new ServoWeaponSlot(pawn);
            servoSlot1 ??= new ServoWeaponSlot(pawn);
            servoSlot2 ??= new ServoWeaponSlot(pawn);
            servoSlot3 ??= new ServoWeaponSlot(pawn);
        }

        private ServoWeaponSlot Slot(int index)
        {
            EnsureServoSlots();
            switch (index)
            {
                case 0: return servoSlot0;
                case 1: return servoSlot1;
                case 2: return servoSlot2;
                case 3: return servoSlot3;
                default: return null;
            }
        }

        internal ThingWithComps ServoWeaponAt(int index)
        {
            return Slot(index)?.Weapon;
        }

        internal bool ServoAutoFireEnabled(int index)
        {
            return index >= 0 && index < 4 && (autoFireDisabledSlots & (1 << index)) == 0;
        }

        internal bool IndependentTargeting => independentTargeting;

        internal void SetIndependentTargeting(bool enabled)
        {
            if (independentTargeting == enabled) return;
            independentTargeting = enabled;
            RestartAuxiliaryRangedFire();
        }

        internal bool AllowsAutomaticFire(ThingWithComps weapon)
        {
            if (weapon == null) return false;
            if (autoFireDisabledSlots == 0) return true;
            int index = ServoWeaponSlot(weapon);
            return index < 0 || ServoAutoFireEnabled(index);
        }

        internal int ServoWeaponSlot(ThingWithComps weapon)
        {
            if (!ServoArmUtility.IsSupportedWeapon(weapon) || weapon.Destroyed) return -1;
            // Query live slot contents without refreshing all five cached weapons. This
            // also observes transfers by other mods before the next equipment tick.
            if (servoSlot0?.Weapon == weapon) return 0;
            if (servoSlot1?.Weapon == weapon) return 1;
            if (servoSlot2?.Weapon == weapon) return 2;
            if (servoSlot3?.Weapon == weapon) return 3;
            return -1;
        }

        internal void SetServoAutoFire(int index, bool enabled)
        {
            if (index < 0 || index >= 4 || ServoAutoFireEnabled(index) == enabled) return;
            if (enabled) autoFireDisabledSlots &= ~(1 << index);
            else autoFireDisabledSlots |= 1 << index;
            if (enabled) return;
            StopServoAutomaticFire(index);
        }

        private void StopServoAutomaticFire(int index)
        {
            EnsureEquipmentCache();
            SyncFireStates(Pawn);
            ThingWithComps weapon = ServoWeaponAt(index);
            foreach (ServoWeaponFireState state in fireStates)
                if (state.Weapon == weapon) state.DisableAutoFire(Pawn);
        }

        internal bool ContainsWeapon(ThingWithComps weapon)
        {
            if (weapon == null) return false;
            EnsureEquipmentCache();
            return cachedWeapons.Contains(weapon);
        }

        internal bool TryEquipServoWeapon(int index, ThingWithComps weapon)
        {
            ServoWeaponSlot target = Slot(index);
            if (target == null || !ServoArmUtility.IsSupportedWeapon(weapon)
                || weapon.Destroyed || target.Weapon == weapon)
                return target?.Weapon == weapon;

            if (target.Weapon != null && !TryUnequipServoWeapon(index)) return false;

            bool added = target.Container.TryAddOrTransfer(
                weapon, canMergeWithExistingStacks: false);
            MarkEquipmentDirty();
            if (added && !ServoAutoFireEnabled(index)) StopServoAutomaticFire(index);
            return added;
        }

        internal bool TryUnequipServoWeapon(int index, bool preferDrop = false)
        {
            ServoWeaponSlot slot = Slot(index);
            ThingWithComps weapon = slot?.Weapon;
            if (slot == null || weapon == null) return true;

            Pawn pawn = Pawn;
            bool removed = false;
            if (preferDrop && pawn?.MapHeld != null && pawn.PositionHeld.IsValid)
                removed = slot.Container.TryDrop(weapon, pawn.PositionHeld, pawn.MapHeld,
                    ThingPlaceMode.Near, out ThingWithComps _);
            if (!removed && pawn?.inventory != null)
                removed = slot.Container.TryTransferToContainer(weapon, pawn.inventory.innerContainer);
            if (!removed && pawn?.MapHeld != null && pawn.PositionHeld.IsValid)
                removed = slot.Container.TryDrop(weapon, pawn.PositionHeld, pawn.MapHeld,
                    ThingPlaceMode.Near, out ThingWithComps _);

            if (removed) MarkEquipmentDirty();
            return removed;
        }

        internal void ReleaseServoWeapons(bool preferDrop)
        {
            for (int i = 3; i >= 0; i--) TryUnequipServoWeapon(i, preferDrop);
        }

        internal IEnumerable<ThingWithComps> EquipCandidates(int targetSlot)
        {
            Pawn pawn = Pawn;
            ThingWithComps hand = pawn?.equipment?.Primary;
            if (ServoArmUtility.IsSupportedWeapon(hand) && hand != ServoWeaponAt(targetSlot))
                yield return hand;

            List<Thing> inventory = pawn?.inventory?.innerContainer?.InnerListForReading;
            if (inventory != null)
            {
                for (int i = 0; i < inventory.Count; i++)
                    if (inventory[i] is ThingWithComps weapon
                        && ServoArmUtility.IsSupportedWeapon(weapon) && !weapon.Destroyed)
                        yield return weapon;
            }

            for (int i = 0; i < 4; i++)
            {
                ThingWithComps weapon = ServoWeaponAt(i);
                if (i != targetSlot && weapon != null) yield return weapon;
            }
        }

        internal string CandidateSource(ThingWithComps weapon)
        {
            if (Pawn?.equipment?.Contains(weapon) == true)
                return "ServoArmImplant.SourceHand".Translate();
            if (Pawn?.inventory?.innerContainer?.Contains(weapon) == true)
                return "ServoArmImplant.SourceInventory".Translate();
            return "ServoArmImplant.SourceServo".Translate();
        }

        private void TickServoEquipment()
        {
            EnsureServoSlots();
            servoSlot0.Tick();
            servoSlot1.Tick();
            servoSlot2.Tick();
            servoSlot3.Tick();
        }

        private void MigrateLegacyServoSlot(Pawn_EquipmentTracker legacySlot, int index)
        {
            ThingWithComps weapon = legacySlot?.Primary;
            if (weapon == null) return;

            ServoWeaponSlot destination = Slot(index);
            if (destination.Weapon != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    ServoWeaponSlot candidate = Slot(i);
                    if (candidate.Weapon == null)
                    {
                        destination = candidate;
                        break;
                    }
                }
            }
            if (destination.Weapon != null) return;

            suppressLegacyEquipmentRemoval = true;
            try
            {
                legacySlot.GetDirectlyHeldThings().TryTransferToContainer(
                    weapon, destination.Container, canMergeWithExistingStacks: false);
            }
            finally
            {
                suppressLegacyEquipmentRemoval = false;
            }
        }

        internal void MigrateLegacyEquipment()
        {
            Pawn pawn = Pawn;
            List<ThingWithComps> equipment = pawn?.equipment?.AllEquipmentListForReading;
            if (equipment == null) return;

            List<ThingWithComps> legacy = new List<ThingWithComps>(equipment.Count);
            for (int i = 0; i < equipment.Count; i++)
                if (ServoArmUtility.IsSupportedWeapon(equipment[i])) legacy.Add(equipment[i]);
            if (legacy.Count <= 1) return;

            ThingWithComps hand = null;
            for (int i = 0; i < legacy.Count; i++)
            {
                if (!legacy[i].def.IsMeleeWeapon) continue;
                hand = legacy[i];
                break;
            }
            hand ??= legacy[0];

            int slotIndex = 0;
            for (int i = 0; i < legacy.Count; i++)
            {
                ThingWithComps weapon = legacy[i];
                if (weapon == hand) continue;
                while (slotIndex < 4 && ServoWeaponAt(slotIndex) != null) slotIndex++;
                if (slotIndex >= 4) break;
                pawn.equipment.TryTransferEquipmentToContainer(
                    weapon, Slot(slotIndex).Container);
                slotIndex++;
            }
            MarkEquipmentDirty();
        }

        internal void MarkEquipmentDirty()
        {
            equipmentCacheReady = false;
            fireStatesDirty = meleeStatesDirty = true;
        }

        internal void EnsureEquipmentCache()
        {
            EnsureServoSlots();
            ThingWithComps hand = Pawn?.equipment?.Primary;
            if (!ServoArmUtility.IsSupportedWeapon(hand) || hand.Destroyed) hand = null;
            ThingWithComps slot0 = ValidSlotWeapon(servoSlot0);
            ThingWithComps slot1 = ValidSlotWeapon(servoSlot1);
            ThingWithComps slot2 = ValidSlotWeapon(servoSlot2);
            ThingWithComps slot3 = ValidSlotWeapon(servoSlot3);
            if (equipmentCacheReady && cachedHandWeapon == hand && cachedServoWeapons.Count == 4)
            {
                if (cachedServoWeapons[0] == slot0 && cachedServoWeapons[1] == slot1
                    && cachedServoWeapons[2] == slot2 && cachedServoWeapons[3] == slot3)
                    return;
            }
            RebuildEquipmentCache(hand, slot0, slot1, slot2, slot3);
        }

        private static ThingWithComps ValidSlotWeapon(ServoWeaponSlot slot)
        {
            ThingWithComps weapon = slot?.Weapon;
            return ServoArmUtility.IsSupportedWeapon(weapon) && !weapon.Destroyed ? weapon : null;
        }

        private void RebuildEquipmentCache(ThingWithComps hand, ThingWithComps slot0,
            ThingWithComps slot1, ThingWithComps slot2, ThingWithComps slot3)
        {
            cachedWeapons.Clear();
            cachedServoWeapons.Clear();
            cachedHandWeapon = hand;
            if (hand != null) cachedWeapons.Add(hand);
            AddServoWeapon(slot0);
            AddServoWeapon(slot1);
            AddServoWeapon(slot2);
            AddServoWeapon(slot3);
            equipmentCacheReady = true;
            fireStatesDirty = meleeStatesDirty = true;
        }

        private void AddServoWeapon(ThingWithComps weapon)
        {
            cachedServoWeapons.Add(weapon);
            if (weapon != null) cachedWeapons.Add(weapon);
        }

        internal List<ThingWithComps> CachedWeapons => cachedWeapons;
        internal List<ThingWithComps> CachedServoWeapons => cachedServoWeapons;
        internal ThingWithComps CachedHandWeapon => cachedHandWeapon;

        internal static bool SuppressLegacyEquipmentRemoval => suppressLegacyEquipmentRemoval;
    }

    internal sealed class ServoWeaponSlot : IThingHolder, IExposable
    {
        private Pawn pawn;
        private ServoWeaponOwner container;

        internal ThingWithComps Weapon => container?.Count > 0 ? container[0] : null;
        internal ServoWeaponOwner Container => container;
        public IThingHolder ParentHolder => pawn;

        public ServoWeaponSlot() { }

        public ServoWeaponSlot(Pawn pawn)
        {
            this.pawn = pawn;
            container = new ServoWeaponOwner(this);
        }

        public void ExposeData()
        {
            Scribe_Deep.Look(ref container, "weapon", this);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                container ??= new ServoWeaponOwner(this);
                BindVerbs(Weapon, notifyPickedUp: false);
            }
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return container;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, container);
        }

        internal void NotifyItemAdded(ThingWithComps item)
        {
            BindVerbs(item, notifyPickedUp: true);
        }

        internal void Tick()
        {
            ThingWithComps weapon = Weapon;
            if (weapon == null) return;
            container.DoTick();
            if (!weapon.Destroyed && weapon.def.tickerType != TickerType.Normal)
                weapon.GetComp<CompEquippable>()?.verbTracker.VerbsTick();
        }

        private void BindVerbs(ThingWithComps weapon, bool notifyPickedUp)
        {
            List<Verb> verbs = weapon?.GetComp<CompEquippable>()?.AllVerbs;
            if (verbs == null) return;
            for (int i = 0; i < verbs.Count; i++)
            {
                verbs[i].caster = pawn;
                if (notifyPickedUp) verbs[i].Notify_PickedUp();
            }
        }
    }

    internal sealed class ServoWeaponOwner : ThingOwner<ThingWithComps>
    {
        public ServoWeaponOwner() { }

        public ServoWeaponOwner(ServoWeaponSlot owner)
            : base(owner, oneStackOnly: true) { }

        protected override void NotifyAdded(Thing item)
        {
            (owner as ServoWeaponSlot)?.NotifyItemAdded(item as ThingWithComps);
        }

        protected override void NotifyRemoved(Thing item) { }
    }

    [HarmonyPatch(typeof(ThingOwner), "NotifyRemoved")]
    internal static class Patch_LegacyServoContainerRemoval
    {
        private static bool Prefix()
        {
            return !HediffComp_ServoArm.SuppressLegacyEquipmentRemoval;
        }
    }

    [HarmonyPatch(typeof(CompEquippable), "Verse.IVerbOwner.VerbsStillUsableBy")]
    internal static class Patch_ServoEquipmentUsability
    {
        private static void Postfix(CompEquippable __instance, Pawn p, ref bool __result)
        {
            if (__result) return;
            HediffComp_ServoArm comp = ServoArmUtility.GetServoArmComp(p);
            if (comp == null) return;

            // Dedicated servo containers hold usable weapons without invoking the main-hand
            // equipment lifecycle. Patch only ownership:
            // Verb.IsStillUsableBy must retain its availability and damage checks.
            __result = comp.ServoWeaponSlot(__instance.parent) >= 0;
        }
    }
}
