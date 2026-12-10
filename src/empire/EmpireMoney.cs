using GTA.UI;
using System;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — dirty money and clean money.
    ///  - dirty money: cash grabbed in hideouts, drug sales, intercepted deliveries, goods sold, mission bonuses.
    ///    It is kept apart (EmpireData.dirtyMoney) and cannot be spent as is.
    ///  - clean money: Franklin's normal money (turf income and battle rewards stay clean, they come through the gang's fronts).
    ///  - laundering: from his headquarters, Franklin puts dirty money in the wash. It comes out clean little by little
    ///    (real time, even with the game closed), minus a 25 % cut.
    /// </summary>
    public static class EmpireMoney
    {
        public const float LAUNDER_CUT = 0.25f;
        public const int BASE_RATE_PER_HOUR = 20000;

        public static int Dirty { get { return EmpireCore.Data.dirtyMoney; } }
        public static int InWash { get { return EmpireCore.Data.launderQueue; } }

        public static void AddDirty(int amount, bool show = true)
        {
            if (amount <= 0) return;
            EmpireCore.Data.dirtyMoney += amount;
            EmpireCore.RequestSave();
            if (show) GTA.UI.Screen.ShowSubtitle("~o~+$" + amount + " d'argent sale~s~ (à blanchir)", 2500);
        }

        /// <summary>laundering speed: 20 000 $/h, +10 000 per storage level of the headquarters</summary>
        public static int RatePerHour()
        {
            int level = 1;
            foreach (HideoutDef h in HideoutManager.instance.Map.hideouts)
            {
                if (!h.isMain) continue;
                Gang owner = HideoutManager.instance.GetOwner(h);
                if (owner == null || !owner.isPlayerOwned) continue;
                level = System.Math.Max(level, EmpireCore.Data.GetPlayerHideout(h.id).storageLevel);
            }
            return BASE_RATE_PER_HOUR + 10000 * (level - 1);
        }

        /// <summary>puts all the dirty money in the wash</summary>
        public static int StartLaundering()
        {
            EmpireData d = EmpireCore.Data;
            int amount = d.dirtyMoney;
            if (amount <= 0) return 0;
            d.dirtyMoney = 0; // moved first, so it can never be counted twice
            d.launderQueue += amount;
            if (d.launderLastTicks == 0) d.launderLastTicks = DateTime.UtcNow.Ticks;
            d.AddJournal("$" + amount + " mis au blanchiment.");
            d.Save();
            return amount;
        }

        private static int nextTick = 0;

        /// <summary>every minute: what was washed since the last look comes out clean (75 %)</summary>
        public static void Tick(int now)
        {
            if (!EmpireCore.EmpireActive || now < nextTick) return;
            nextTick = now + 60000;
            EmpireData d = EmpireCore.Data;
            long t = DateTime.UtcNow.Ticks;
            if (d.launderQueue <= 0) { d.launderLastTicks = t; return; }
            if (d.launderLastTicks == 0) { d.launderLastTicks = t; return; }

            double hours = TimeSpan.FromTicks(t - d.launderLastTicks).TotalHours;
            d.launderProgress += hours * RatePerHour();
            d.launderLastTicks = t;
            int washed = (int)System.Math.Min(d.launderQueue, d.launderProgress);
            if (washed < 100) return;
            d.launderProgress -= washed;
            d.launderQueue -= washed;
            int clean = (int)(washed * (1f - LAUNDER_CUT));

            if (EmpireCore.PlayerIsBoss) Game.Player.Money += clean; else EmpireCore.StorePendingIncome(clean);
            d.Save();
            Notification.Show("~g~Blanchiment~s~ : $" + clean + " propres" + (d.launderQueue > 0 ? " (reste $" + d.launderQueue + " en cours)" : " — tout est lavé."));
        }

        public static string Describe()
        {
            return "sale $" + Dirty + (InWash > 0 ? " · au lavage $" + InWash : "");
        }
    }
}
