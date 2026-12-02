using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ServoArmImplant
{
    public sealed partial class HediffComp_ServoArm
    {
        private Pawn_EquipmentTracker servoSlot0;
        private Pawn_EquipmentTracker servoSlot1;
        private Pawn_EquipmentTracker servoSlot2;
        private Pawn_EquipmentTracker servoSlot3;
        private int equipmentStorageVersion = 1;
        private int autoFireDisabledSlots;
        private bool independentTargeting;

        private readonly List<ThingWithComps> cachedWeapons = new List<ThingWithComps>(5);
        private readonly List<ThingWithComps> cachedServoWeapons = new List<ThingWithComps>(4);
        private ThingWithComps cachedHandWeapon;
        private bool equipmentCacheReady;
        private bool fireStatesDirty = true;
        private bool meleeStatesDirty = true;

        private void ExposeEquipmentData()
        {
            EnsureServoSlots();
            Scribe_Deep.Look(ref servoSlot0, "servoArmSlot0", Pawn);
            Scribe_Deep.Look(ref servoSlot1, "servoArmSlot1", Pawn);
            Scribe_Deep.Look(ref servoSlot2, "servoArmSlot2", Pawn);
            Scribe_Deep.Look(ref servoSlot3, "servoArmSlot3", Pawn);
            Scribe_Values.Look(ref equipmentStorageVersion, "servoArmEquipmentVersion", 0);
            Scribe_Values.Look(ref autoFireDisabledSlots, "servoArmAutoFireDisabledSlots", 0);
            Scribe_Values.Look(ref independentTargeting, "servoArmIndependentTargeting", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                EnsureServoSlots();
                MarkEquipmentDirty();
                if (equipmentStorageVersion < 1)
                {
                    MigrateLegacyEquipment();
                    equipmentStorageVersion = 1;
                }
            }
        }

        private void EnsureServoSlots()
        {
            Pawn pawn = Pawn;
            if (pawn == null) return;
            servoSlot0 ??= new Pawn_EquipmentTracker(pawn);
            servoSlot1 ??= new Pawn_EquipmentTracker(pawn);
            servoSlot2 ??= new Pawn_EquipmentTracker(pawn);
            servoSlot3 ??= new Pawn_EquipmentTracker(pawn);
        }

        private Pawn_EquipmentTracker SlotTracker(int index)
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
            return SlotTracker(index)?.Primary;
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
            if (servoSlot0?.Primary == weapon) return 0;
            if (servoSlot1?.Primary == weapon) return 1;
            if (servoSlot2?.Primary == weapon) return 2;
            if (servoSlot3?.Primary == weapon) return 3;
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
            Pawn_EquipmentTracker target = SlotTracker(index);
            if (target == null || !ServoArmUtility.IsSupportedWeapon(weapon)
                || weapon.Destroyed || target.Primary == weapon)
                return target?.Primary == weapon;

            if (target.Primary != null && !TryUnequipServoWeapon(index)) return false;

            bool added = target.GetDirectlyHeldThings().TryAddOrTransfer(
                weapon, canMergeWithExistingStacks: false);
            MarkEquipmentDirty();
            if (added && !ServoAutoFireEnabled(index)) StopServoAutomaticFire(index);
            return added;
        }

        internal bool TryUnequipServoWeapon(int index, bool preferDrop = false)
        {
            Pawn_EquipmentTracker slot = SlotTracker(index);
            ThingWithComps weapon = slot?.Primary;
            if (slot == null || weapon == null) return true;

            Pawn pawn = Pawn;
            bool removed = false;
            if (preferDrop && pawn?.MapHeld != null && pawn.PositionHeld.IsValid)
                removed = slot.TryDropEquipment(weapon, out _, pawn.PositionHeld, forbid: false);
            if (!removed && pawn?.inventory != null)
                removed = slot.TryTransferEquipmentToContainer(weapon, pawn.inventory.innerContainer);
            if (!removed && pawn?.MapHeld != null && pawn.PositionHeld.IsValid)
                removed = slot.TryDropEquipment(weapon, out _, pawn.PositionHeld, forbid: false);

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
            TickServoSlot(servoSlot0);
            TickServoSlot(servoSlot1);
            TickServoSlot(servoSlot2);
            TickServoSlot(servoSlot3);
        }

        private static void TickServoSlot(Pawn_EquipmentTracker slot)
        {
            if (slot?.HasAnything() != true) return;
            slot.GetDirectlyHeldThings().DoTick();
            slot.EquipmentTrackerTick();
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
                    weapon, SlotTracker(slotIndex).GetDirectlyHeldThings());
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

        private static ThingWithComps ValidSlotWeapon(Pawn_EquipmentTracker slot)
        {
            ThingWithComps weapon = slot?.Primary;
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
    }

    [HarmonyPatch(typeof(CompEquippable), "Verse.IVerbOwner.VerbsStillUsableBy")]
    internal static class Patch_ServoEquipmentUsability
    {
        private static void Postfix(CompEquippable __instance, Pawn p, ref bool __result)
        {
            if (__result) return;
            HediffComp_ServoArm comp = ServoArmUtility.GetServoArmComp(p);
            if (comp == null) return;

            // Dedicated servo trackers are equipped weapons too. Patch only ownership:
            // Verb.IsStillUsableBy must retain its availability and damage checks.
            __result = comp.ServoWeaponSlot(__instance.parent) >= 0;
        }
    }
}
