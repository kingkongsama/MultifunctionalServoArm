using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ServoArmImplant
{
    [StaticConstructorOnStartup]
    internal static class ServoArmEquipmentUI
    {
        internal static readonly Texture2D ManageIcon = ContentFinder<Texture2D>.Get(
            "Things/ServoArm/FrontUpper");

        internal static string SlotLabel(int index)
        {
            switch (index)
            {
                case 0: return "ServoArmImplant.SlotUpperLeft".Translate();
                case 1: return "ServoArmImplant.SlotUpperRight".Translate();
                case 2: return "ServoArmImplant.SlotLowerLeft".Translate();
                default: return "ServoArmImplant.SlotLowerRight".Translate();
            }
        }
    }

    public sealed partial class HediffComp_ServoArm
    {
        private Command_Action manageEquipmentCommand;
        private Command_Toggle independentTargetingCommand;

        public override IEnumerable<Gizmo> CompGetGizmos()
        {
            if (manageEquipmentCommand == null)
            {
                manageEquipmentCommand = new Command_Action
                {
                    defaultLabel = "ServoArmImplant.Manage".Translate(),
                    defaultDesc = "ServoArmImplant.ManageDesc".Translate(),
                    icon = ServoArmEquipmentUI.ManageIcon,
                    action = delegate { Find.WindowStack.Add(new Dialog_ServoArmEquipment(this)); }
                };
            }
            yield return manageEquipmentCommand;

            if (independentTargetingCommand == null)
            {
                independentTargetingCommand = new Command_Toggle
                {
                    defaultLabel = "ServoArmImplant.IndependentTargeting".Translate(),
                    defaultDesc = "ServoArmImplant.IndependentTargetingDesc".Translate(),
                    icon = TexCommand.Attack,
                    isActive = () => IndependentTargeting,
                    toggleAction = () => SetIndependentTargeting(!IndependentTargeting)
                };
            }
            yield return independentTargetingCommand;

            bool showAttackGizmos = PawnAttackGizmoUtility.CanShowEquipmentGizmos();
            for (int i = 0; i < 4; i++)
            {
                ThingWithComps weapon = ServoWeaponAt(i);
                if (weapon?.def.IsRangedWeapon != true || ServoAutoFireEnabled(i)) continue;
                CompEquippable equippable = weapon.GetComp<CompEquippable>();
                if (equippable == null) continue;
                foreach (Gizmo gizmo in equippable.CompGetEquippedGizmosExtra())
                    yield return gizmo;
                if (!showAttackGizmos) continue;
                foreach (Command command in equippable.GetVerbsCommands())
                    yield return command;
            }
        }
    }

    internal sealed class Dialog_ServoArmEquipment : Window
    {
        private readonly HediffComp_ServoArm comp;

        public override Vector2 InitialSize => new Vector2(750f, 390f);

        internal Dialog_ServoArmEquipment(HediffComp_ServoArm comp)
        {
            this.comp = comp;
            doCloseX = true;
            closeOnAccept = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 32f),
                "ServoArmImplant.WindowTitle".Translate(comp.Pawn.LabelShortCap));
            Text.Font = GameFont.Small;

            float y = 48f;
            for (int i = 0; i < 4; i++)
            {
                DrawSlot(new Rect(0f, y, inRect.width, 58f), i);
                y += 64f;
            }
        }

        private void DrawSlot(Rect row, int index)
        {
            if (index % 2 == 1) Widgets.DrawLightHighlight(row);
            Widgets.DrawHighlightIfMouseover(row);

            ThingWithComps weapon = comp.ServoWeaponAt(index);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(row.x + 8f, row.y, 116f, row.height),
                ServoArmEquipmentUI.SlotLabel(index));

            Rect iconRect = new Rect(row.x + 128f, row.y + 9f, 40f, 40f);
            if (weapon != null) Widgets.ThingIcon(iconRect, weapon, stackOfOne: true);

            Rect nameRect = new Rect(row.x + 178f, row.y, 236f, row.height);
            Widgets.Label(nameRect, weapon?.LabelCap ?? "ServoArmImplant.Empty".Translate());
            if (weapon != null)
                Widgets.InfoCardButton(row.x + 418f, row.y + 17f, weapon);

            string equipLabel = (weapon == null
                ? "ServoArmImplant.Equip" : "ServoArmImplant.Replace").Translate();
            if (Widgets.ButtonText(new Rect(row.xMax - 266f, row.y + 11f, 82f, 36f), equipLabel))
                OpenEquipMenu(index);

            bool active = weapon != null;
            if (Widgets.ButtonText(new Rect(row.xMax - 178f, row.y + 11f, 82f, 36f),
                    "ServoArmImplant.Unequip".Translate(), active: active) && active)
                comp.TryUnequipServoWeapon(index);

            Rect autoRect = new Rect(row.xMax - 90f, row.y + 11f, 82f, 36f);
            bool canAutoFire = weapon?.def.IsRangedWeapon == true;
            bool autoFire = comp.ServoAutoFireEnabled(index);
            string autoLabel = !canAutoFire ? "ServoArmImplant.AutoFire"
                : autoFire ? "ServoArmImplant.AutoFireOn" : "ServoArmImplant.AutoFireOff";
            if (Widgets.ButtonText(autoRect, autoLabel.Translate(), active: canAutoFire) && canAutoFire)
                comp.SetServoAutoFire(index, !autoFire);
            TooltipHandler.TipRegion(autoRect, (canAutoFire
                ? "ServoArmImplant.AutoFireDesc" : "ServoArmImplant.AutoFireUnavailable").Translate());

            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void OpenEquipMenu(int index)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (ThingWithComps item in comp.EquipCandidates(index))
            {
                ThingWithComps weapon = item;
                string source = comp.CandidateSource(weapon);
                options.Add(new FloatMenuOption(
                    "ServoArmImplant.EquipOption".Translate(weapon.LabelCap, source),
                    delegate
                    {
                        if (!comp.TryEquipServoWeapon(index, weapon))
                            Messages.Message("ServoArmImplant.EquipFailed".Translate(),
                                MessageTypeDefOf.RejectInput, historical: false);
                    }, weapon, Color.white));
            }
            if (options.Count == 0)
            {
                Messages.Message("ServoArmImplant.NoWeapons".Translate(),
                    MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }
    }
}
