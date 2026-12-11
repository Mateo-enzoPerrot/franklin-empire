using System;
using System.Collections.Generic;
using GTA.Math;
using GTA.Native;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — the supply chain:
    ///  1. Franklin's labs produce; their crews deliver the product to the nearest of his hideouts (into its stock),
    ///     more often with the lab's "Livraisons" upgrade.
    ///  2. From a hideout's stock (or the phone), Franklin sends men to sell on a territory he picks:
    ///     on his own squares they bring dirty cash; on someone else's they also build influence to take the square.
    ///  3. When rival dealers sell on his turf, his men there go after them and take what they carried.
    /// </summary>
    public static class EmpireLogistics
    {
        private static int nextTick;

        /// <summary>minutes (real time) between two deliveries of a lab, by its "Livraisons" level</summary>
        public static int DeliveryMinutes(PlayerHideoutState s)
        {
            int lvl = System.Math.Max(1, s.equipmentLevel);
            return lvl >= 3 ? 5 : lvl == 2 ? 15 : 30;
        }

        public static void Tick(int now)
        {
            if (!EmpireCore.EmpireActive || HideoutManager.instance == null) return;
            if (now < nextTick) return;
            nextTick = now + 20000;

            Gang pg = GangManager.instance.PlayerGang;
            if (pg == null) return;
            DeliverFromLabs(pg);
            RepelRivalDealers(pg);
        }

        #region 1. labs -> hideouts

        private static void DeliverFromLabs(Gang pg)
        {
            bool changed = false;
            foreach (HideoutDef lab in EmpireLabs.LabsOf(pg))
            {
                PlayerHideoutState ls = EmpireCore.Data.GetPlayerHideout(lab.id);
                if (string.IsNullOrEmpty(ls.labDrug)) continue;
                EmpireDrugs.UpdateLab(lab, ls);
                if (ls.labStock <= 0) continue;
                long nowTicks = DateTime.UtcNow.Ticks;
                if (ls.labDeliveryTicks == 0) { ls.labDeliveryTicks = nowTicks; changed = true; continue; }
                if (TimeSpan.FromTicks(nowTicks - ls.labDeliveryTicks).TotalMinutes < DeliveryMinutes(ls)) continue;

                HideoutDef dest;
                PlayerHideoutState ds;
                int room;
                if (!NearestHideoutWithRoom(pg, lab.position, out dest, out ds, out room)) continue;
                int n = System.Math.Min(ls.labStock, room);
                if (n <= 0) continue;

                ls.labStock -= n; // first, so it can't be counted twice
                AddToStock(ds, ls.labDrug, n);
                ls.labDeliveryTicks = nowTicks;
                changed = true;
                ItemDef d = Items.Get(ls.labDrug);
                EmpireCore.Data.AddJournal("Livraison : " + d.label + " x" + n + " de " + lab.building + " à " + dest.building + ".");
                GTA.UI.Notification.Show("~o~Livraison~s~ : " + d.label + " x" + n + " de " + lab.building + " arrivée à ~g~" + dest.building + "~s~.");
            }
            if (changed) EmpireCore.Data.Save();
        }

        /// <summary>the closest of Franklin's hideouts (not a lab) that still has room in its stock</summary>
        public static bool NearestHideoutWithRoom(Gang pg, Vector3 from, out HideoutDef best, out PlayerHideoutState bestState, out int room)
        {
            best = null; bestState = null; room = 0;
            float bestD = float.MaxValue;
            foreach (HideoutDef h in HideoutManager.instance.Map.hideouts)
            {
                if (EmpireLabs.IsLab(h) || HideoutManager.instance.GetOwner(h) != pg) continue;
                PlayerHideoutState s = EmpireCore.Data.GetPlayerHideout(h.id);
                int free = EmpireCore.Capacity(h, s) - EmpireCore.Used(s);
                if (free <= 0) continue;
                float d = h.position.DistanceTo2D(from);
                if (d < bestD) { bestD = d; best = h; bestState = s; room = free; }
            }
            return best != null;
        }

        public static void AddToStock(PlayerHideoutState s, string itemId, int qty)
        {
            ItemStack existing = s.items.Find(i => i.itemId == itemId);
            if (existing != null) existing.qty += qty; else s.items.Add(new ItemStack(itemId, qty));
        }

        public static int TakeFromStock(PlayerHideoutState s, string itemId, int qty)
        {
            ItemStack existing = s.items.Find(i => i.itemId == itemId);
            if (existing == null) return 0;
            int n = System.Math.Min(qty, existing.qty);
            existing.qty -= n;
            if (existing.qty <= 0) s.items.Remove(existing);
            return n;
        }

        #endregion

        #region 2. sending dealers to a chosen territory

        /// <summary>the squares worth sending dealers to from a place: Franklin's own ones and the rivals' ones, nearest first</summary>
        public static List<GridTurfZone> SaleTargets(Vector3 from, int max)
        {
            var list = new List<GridTurfZone>();
            var ops = EmpireCore.Data.dealerOps;
            foreach (TurfZone z in ZoneManager.instance.zoneData.zoneList)
            {
                GridTurfZone c = z as GridTurfZone;
                if (c == null || c.ownerGangName == "none") continue;
                if (ops.Exists(o => o.cell == c.zoneName)) continue;
                list.Add(c);
            }
            list.Sort((a, b) => a.zoneBlipPosition.DistanceTo2D(from).CompareTo(b.zoneBlipPosition.DistanceTo2D(from)));
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }

        /// <summary>men leave with up to 25 doses of the drug taken from this stock and sell them on the square</summary>
        public static bool SendDealers(GridTurfZone cell, string drug, PlayerHideoutState from, out string message)
        {
            return SendDealers(cell, drug, from, 2 + (EmpireArmy.Current(GangManager.instance.PlayerGang) >= 60 ? 1 : 0), 25, out message);
        }

        /// <summary>a team of men leaves with this many doses of the drug, taken from this stock, and sells them on the square</summary>
        public static bool SendDealers(GridTurfZone cell, string drug, PlayerHideoutState from, int men, int doses, out string message)
        {
            Gang pg = GangManager.instance.PlayerGang;
            var ops = EmpireCore.Data.dealerOps;
            if (cell == null) { message = "Territoire inconnu."; return false; }
            if (ops.Exists(o => o.cell == cell.zoneName)) { message = "Des dealers vendent déjà à " + cell.zoneName + "."; return false; }
            if (ops.FindAll(o => o.gang == pg.name).Count >= EmpireDrugs.PLAYER_MAX_OPS) { message = "Tu as déjà " + EmpireDrugs.PLAYER_MAX_OPS + " équipes de dealers dehors."; return false; }
            if (EmpireArmy.Current(pg) < men + EmpireArmy.MIN_TO_ATTACK) { message = "Pas assez d'hommes (" + EmpireArmy.Describe(pg) + ")."; return false; }

            int stock = TakeFromStock(from, drug, System.Math.Max(5, doses));
            if (stock < 5)
            {
                if (stock > 0) AddToStock(from, drug, stock);
                message = "Il faut au moins 5 doses en stock.";
                return false;
            }
            bool home = cell.ownerGangName == pg.name;
            EmpireArmy.RegisterCasualties(pg, men); // out on the street, back when the operation ends
            ops.Add(new DealerOp { cell = cell.zoneName, gang = pg.name, drug = drug, men = men, stock = stock, home = home });
            EmpireCore.Data.AddJournal("Dealers envoyés à " + cell.zoneName + " (" + Items.Get(drug).label + " x" + stock + ").");
            EmpireCore.Data.Save();
            EmpireDrugs.RefreshBlips();
            message = men + " hommes partent vendre à ~y~" + cell.zoneName + "~s~ (" + Items.Get(drug).label + " x" + stock + ")" +
                (home ? ", chez toi : argent seulement." : " : argent + influence pour prendre le carré.");
            return true;
        }

        #endregion

        #region 3. Franklin's men chase rival dealers off his turf

        /// <summary>
        /// while Franklin is away, the men holding a square spot the rival dealers selling there sooner or later
        /// (sooner on a higher level square) and run them off, taking their goods to the nearest hideout.
        /// Near Franklin, his members on the spot attack them for real (EmpireDrugs spawns them).
        /// </summary>
        private static void RepelRivalDealers(Gang pg)
        {
            var rnd = RandoMath.CachedRandom;
            Vector3 player = Game.Player.Character.Position;
            foreach (DealerOp op in new List<DealerOp>(EmpireCore.Data.dealerOps))
            {
                if (op.gang == pg.name) continue;
                GridTurfZone cell = ZoneManager.instance.zoneData.zoneList.Find(z => z.zoneName == op.cell) as GridTurfZone;
                if (cell == null || cell.ownerGangName != pg.name) continue;
                if (player.DistanceTo2D(cell.zoneBlipPosition) < 320f) continue; // Franklin is there: the real fight happens
                if (rnd.Next(100) >= 6 + 4 * cell.value) continue;
                ChasedOff(op, pg, "Tes hommes ont repéré les dealers des ~r~" + op.gang + "~s~ à " + op.cell);
            }
        }

        /// <summary>the rival dealers are beaten: their men are lost, what they carried goes to Franklin's nearest hideout</summary>
        public static void ChasedOff(DealerOp op, Gang pg, string how)
        {
            Gang rival = GangManager.instance.GetGangByName(op.gang);
            GridTurfZone cell = ZoneManager.instance.zoneData.zoneList.Find(z => z.zoneName == op.cell) as GridTurfZone;
            int loot = 6 + RandoMath.CachedRandom.Next(10);
            string where = "";
            HideoutDef dest; PlayerHideoutState ds; int room;
            if (cell != null && NearestHideoutWithRoom(pg, cell.zoneBlipPosition, out dest, out ds, out room))
            {
                loot = System.Math.Min(loot, room);
                AddToStock(ds, op.drug, loot);
                where = " : " + Items.Get(op.drug).label + " x" + loot + " ramené(s) à " + dest.building;
            }
            else loot = 0;
            int cash = 500 + RandoMath.CachedRandom.Next(1500);
            EmpireMoney.AddDirty(cash, show: false);
            if (rival != null) EmpireArmy.RegisterCasualties(rival, op.men);
            op.men = 0;
            EmpireDrugs.EndRivalOp(op);
            EmpireWorld.Rumour(how + ", ils les ont chassés et pris leur marchandise" + where + " (+$" + cash + " sale).", notify: true);
            EmpireCore.Data.AddJournal("Dealers des " + op.gang + " chassés de " + op.cell + where + ".");
            EmpireCore.Data.Save();
        }

        #endregion
    }
}
