using System;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>who owns a lab right now (saved; the map only holds the starting owner)</summary>
    public class LabOwner
    {
        public string id;
        public string gang;
    }

    /// <summary>
    /// Franklin : L'Empire — drug labs spread over the countryside. A lab belongs to a gang whatever the territory around it.
    /// Rival labs bring money to their gang every minute. Franklin can raid one and, once its guards are down, take it:
    /// it then produces for him like a lab installed in one of his hideouts.
    /// </summary>
    public static class EmpireLabs
    {
        public const int AI_INCOME_PER_MINUTE = 250;
        private static int nextIncome = 0;

        public static bool IsLab(HideoutDef h) { return h != null && h.kind == "labo"; }

        public static string OwnerName(HideoutDef h)
        {
            LabOwner o = EmpireCore.Data.labOwners.Find(x => x.id == h.id);
            return o != null ? o.gang : h.gangAtStart;
        }

        public static Gang Owner(HideoutDef h)
        {
            string name = OwnerName(h);
            return name == "none" ? null : GangManager.instance.GetGangByName(name);
        }

        public static void SetOwner(HideoutDef h, string gang)
        {
            LabOwner o = EmpireCore.Data.labOwners.Find(x => x.id == h.id);
            if (o == null) { o = new LabOwner { id = h.id }; EmpireCore.Data.labOwners.Add(o); }
            o.gang = gang;
        }

        public static List<HideoutDef> LabsOf(Gang g)
        {
            return HideoutManager.instance.Map.hideouts.FindAll(h => IsLab(h) && Owner(h) == g);
        }

        /// <summary>rival labs feed their gang; labs of a gang that no longer exists become abandoned</summary>
        public static void Tick(int now)
        {
            if (!EmpireCore.EmpireActive || HideoutManager.instance == null) return;
            if (now < nextIncome) return;
            nextIncome = now + 60000;

            bool changed = false;
            foreach (HideoutDef h in HideoutManager.instance.Map.hideouts)
            {
                if (!IsLab(h)) continue;
                string name = OwnerName(h);
                if (name == "none") continue;
                Gang g = GangManager.instance.GetGangByName(name);
                if (g == null) { SetOwner(h, "none"); changed = true; continue; }
                if (!g.isPlayerOwned) g.AddMoney(AI_INCOME_PER_MINUTE);
            }
            if (changed) EmpireCore.RequestSave();
        }

        /// <summary>Franklin takes a lab whose guards are down: it becomes his and starts producing for him</summary>
        public static void Capture(HideoutDef h)
        {
            Gang pg = GangManager.instance.PlayerGang;
            Gang previous = Owner(h);
            SetOwner(h, pg.name);

            PlayerHideoutState s = EmpireCore.Data.GetPlayerHideout(h.id);
            s.labDrug = string.IsNullOrEmpty(h.drug) ? "meth" : h.drug;
            if (s.labLevel < 1) s.labLevel = 1;
            s.labLastTicks = DateTime.UtcNow.Ticks;

            if (!EmpireCore.Data.discoveredHideouts.Contains(h.id)) EmpireCore.Data.discoveredHideouts.Add(h.id);
            EmpireCore.Data.zonesConquered++;
            EmpireCore.Data.AddJournal(h.building + " pris" + (previous != null ? " aux " + previous.name : "") + ".");
            EmpireCore.Data.Save();
            HideoutManager.instance.RefreshBlips();

            GTA.Native.Function.Call(GTA.Native.Hash.PLAY_SOUND_FRONTEND, -1, "PROPERTY_PURCHASE", "HUD_AWARDS", false);
            GTA.UI.Notification.Show(GTA.UI.NotificationIcon.Lamar, "Lamar", "Labo pris",
                "~g~" + h.building + "~s~ est à nous. Il produit du " + Items.Get(s.labDrug).label.ToLower() + " ; récolte depuis son bureau.");
            if (previous != null) EmpireWorld.Rumour("Les ~r~" + previous.name + "~s~ ont perdu leur labo : " + h.building + ".", notify: false);
        }
    }
}
