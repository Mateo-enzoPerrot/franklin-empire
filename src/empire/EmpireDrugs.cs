using GTA.Math;
using GTA.Native;
using GTA.UI;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace GTA.GangAndTurfMod
{
    /// <summary>a drug-selling operation on one square (Franklin's dealers, or a rival gang's on Franklin's turf)</summary>
    public class DealerOp
    {
        public string cell;
        public string gang;
        public string drug = "cannabis";
        public int men;
        public int stock;
        public int influence;
        public bool warned;
        /// <summary>Franklin's dealers selling on one of his own squares: cash only, no influence, no takeover</summary>
        public bool home;
    }

    /// <summary>
    /// Franklin : L'Empire — the drug trade.
    ///  - every gang has a signature drug (from the story); its hideouts keep it
    ///  - Franklin can install a lab in his hideouts; it produces over real time
    ///  - dealers take squares without a war: selling builds influence, at 100 % the square changes hands.
    ///    Franklin can send his dealers on other squares; rival gangs send theirs on his.
    ///  - after a battle the police may come: survive the wave in the area to keep the square, or it goes neutral
    /// </summary>
    public static class EmpireDrugs
    {
        public static readonly Dictionary<string, string> Signature = new Dictionary<string, string>
        {
            { "Families", "cannabis" }, { "Ballas", "crack" }, { "Vagos", "cocaine" }, { "Marabunta Grande", "heroine" },
            { "The Lost MC", "meth" }, { "Rednecks", "meth" }, { "Kkangpae", "ecstasy" }, { "Mafia arménienne", "cocaine" },
        };

        public static string SignatureOf(Gang g)
        {
            string d;
            return g != null && Signature.TryGetValue(g.name, out d) ? d : "cannabis";
        }

        #region labs (Franklin's hideouts)

        public class LabType
        {
            public string drug, label; public int price; public bool smallOk;
            public LabType(string drug, string label, int price, bool smallOk) { this.drug = drug; this.label = label; this.price = price; this.smallOk = smallOk; }
        }

        public static readonly LabType[] Labs =
        {
            new LabType("cannabis", "Ferme de cannabis", 15000, true),
            new LabType("crack", "Cuisine à crack", 30000, true),
            new LabType("meth", "Labo de meth", 40000, false),
            new LabType("ecstasy", "Labo d'ecstasy", 45000, false),
            new LabType("heroine", "Labo d'héroïne", 50000, false),
            new LabType("cocaine", "Atelier de cocaïne", 60000, false),
        };

        public static int LabRatePerHour(HideoutDef h, PlayerHideoutState s)
        {
            int baseRate = h.size == HideoutSize.large ? 14 : h.size == HideoutSize.medium ? 8 : 4;
            ItemDef d = Items.Get(s.labDrug);
            if (d != null && d.value >= 800) baseRate = System.Math.Max(2, baseRate / 2); // expensive drugs come slower
            return baseRate * System.Math.Max(1, s.labLevel);
        }

        public static int LabCapacity(PlayerHideoutState s) { return 40 * System.Math.Max(1, s.storageLevel); } // the lab's "Capacité" upgrade

        /// <summary>adds what the lab produced since the last look (real time, so it keeps working while the game is closed)</summary>
        public static void UpdateLab(HideoutDef h, PlayerHideoutState s)
        {
            if (string.IsNullOrEmpty(s.labDrug)) return;
            long now = DateTime.UtcNow.Ticks;
            if (s.labLastTicks == 0) { s.labLastTicks = now; return; }
            double hours = TimeSpan.FromTicks(now - s.labLastTicks).TotalHours;
            s.labProgress += hours * LabRatePerHour(h, s);
            int whole = (int)s.labProgress;
            if (whole > 0)
            {
                s.labStock = System.Math.Min(LabCapacity(s), s.labStock + whole);
                s.labProgress -= whole;
            }
            s.labLastTicks = now;
        }

        #endregion

        #region dealers

        public const int TICK_MS = 60000;
        public const int PLAYER_MAX_OPS = 3, AI_MAX_OPS = 2;
        private static int nextTick = 0;
        private static readonly Dictionary<string, Blip> opBlips = new Dictionary<string, Blip>();
        private static readonly Dictionary<string, List<Ped>> opPeds = new Dictionary<string, List<Ped>>();

        private static GridTurfZone Cell(string name)
        {
            return ZoneManager.instance.zoneData.zoneList.Find(z => z.zoneName == name) as GridTurfZone;
        }

        /// <summary>Franklin sends dealers onto the square he stands in</summary>
        public static bool StartPlayerOp(out string message)
        {
            Gang pg = GangManager.instance.PlayerGang;
            GridTurfZone cell = EmpireGrid.CellAt(Game.Player.Character.Position);
            var ops = EmpireCore.Data.dealerOps;
            if (cell == null) { message = "Tu n'es dans aucun territoire."; return false; }
            if (cell.ownerGangName == pg.name) { message = "Ce carré est déjà à toi. Va vendre chez les autres."; return false; }
            if (ops.Exists(o => o.cell == cell.zoneName)) { message = "Des dealers vendent déjà ici."; return false; }
            if (ops.FindAll(o => o.gang == pg.name).Count >= PLAYER_MAX_OPS) { message = "Tu as déjà " + PLAYER_MAX_OPS + " équipes de dealers dehors."; return false; }
            if (EmpireArmy.Current(pg) < 2 + EmpireArmy.MIN_TO_ATTACK) { message = "Pas assez d'hommes (" + EmpireArmy.Describe(pg) + ")."; return false; }

            // the drug Franklin has the most of
            string best = null; int bestQty = 0;
            foreach (ItemDef d in Items.All)
            {
                if (d.category != ItemCategory.drogue) continue;
                int q = EmpireCore.Data.CountInBag(d.id);
                if (q > bestQty) { bestQty = q; best = d.id; }
            }
            if (best == null || bestQty < 5) { message = "Il te faut au moins 5 doses de drogue dans ton sac."; return false; }

            int stock = EmpireCore.Data.TakeFromBag(best, System.Math.Min(bestQty, 25));
            int men = 2 + (EmpireArmy.Current(pg) >= 60 ? 1 : 0);
            EmpireArmy.RegisterCasualties(pg, men); // out on the street, back when the operation ends
            ops.Add(new DealerOp { cell = cell.zoneName, gang = pg.name, drug = best, men = men, stock = stock });
            EmpireCore.Data.AddJournal("Dealers envoyés à " + cell.zoneName + " (" + Items.Get(best).label + " x" + stock + ").");
            EmpireCore.Data.Save();
            RefreshBlips();
            message = men + " dealers vendent maintenant à ~y~" + cell.zoneName + "~s~ (" + Items.Get(best).label + " x" + stock + ").";
            return true;
        }

        /// <summary>a rival gang starts selling on one of Franklin's squares (preferably next to its own turf)</summary>
        public static bool StartAiOp(Gang g)
        {
            Gang pg = GangManager.instance.PlayerGang;
            var ops = EmpireCore.Data.dealerOps;
            if (ops.FindAll(o => o.gang != pg.name).Count >= AI_MAX_OPS || EmpireArmy.Current(g) < 2 + EmpireArmy.MIN_TO_ATTACK) return false;

            var mine = ZoneManager.instance.GetZonesControlledByGang(pg.name).ConvertAll(z => z as GridTurfZone).FindAll(c => c != null && !ops.Exists(o => o.cell == c.zoneName));
            if (mine.Count == 0) return false;
            var border = mine.FindAll(c => EmpireGrid.Neighbours(c).Exists(n => n.ownerGangName == g.name));
            GridTurfZone target = RandoMath.RandomElement(border.Count > 0 ? border : mine);

            EmpireArmy.RegisterCasualties(g, 2);
            ops.Add(new DealerOp { cell = target.zoneName, gang = g.name, drug = SignatureOf(g), men = 2, stock = 999 });
            EmpireCore.RequestSave();
            RefreshBlips();
            EmpireWorld.Rumour("Les ~r~" + g.name + "~s~ vendent du " + Items.Get(SignatureOf(g)).label.ToLower() + " sur ton territoire à ~y~" + target.zoneName + "~s~. Chasse leurs dealers !");
            return true;
        }

        public static void Tick(int now)
        {
            if (!EmpireCore.EmpireActive || !EmpireGrid.Active) return;
            TickOpPeds();
            TickPolice(now);
            if (now < nextTick) return;
            nextTick = now + TICK_MS;

            Gang pg = GangManager.instance.PlayerGang;
            var ops = EmpireCore.Data.dealerOps;
            var rnd = RandoMath.CachedRandom;

            foreach (DealerOp op in new List<DealerOp>(ops))
            {
                GridTurfZone cell = Cell(op.cell);
                Gang gang = GangManager.instance.GetGangByName(op.gang);
                if (cell == null || gang == null || (cell.ownerGangName == op.gang) != op.home) { EndOp(op, returnMen: true); continue; }
                Gang owner = GangManager.instance.GetGangByName(cell.ownerGangName);

                if (gang.isPlayerOwned)
                {
                    if (op.stock <= 0)
                    {
                        EmpireWorld.Rumour("Tes dealers de " + op.cell + " n'ont plus rien à vendre. Ils rentrent.", notify: true);
                        EndOp(op, returnMen: true);
                        continue;
                    }
                    int sold = System.Math.Min(op.stock, 1 + op.men / 2 + rnd.Next(2));
                    op.stock -= sold;
                    int cash = (int)(sold * Items.Get(op.drug).value * 0.8f);
                    EmpireMoney.AddDirty(cash, show: false); // street sales are dirty money
                    if (op.home) continue; // on his own square: just business
                    op.influence = System.Math.Min(100, op.influence + 5 + sold * 2);

                    // the owner may spot them
                    if (owner != null && rnd.Next(100) < 12 + 3 * cell.value)
                    {
                        int dead = System.Math.Max(1, op.men / 2);
                        EmpireArmy.Recruit(pg, op.men - dead);
                        EmpireArmy.RegisterCasualties(owner, 1);
                        EmpireWorld.Rumour("Les ~r~" + owner.name + "~s~ ont repéré tes dealers à " + op.cell + " : " + dead + " tué(s), le reste a fui.");
                        EmpireCore.Data.AddJournal("Dealers chassés de " + op.cell + " par les " + owner.name + ".");
                        op.men = 0;
                        EndOp(op, returnMen: false);
                        continue;
                    }
                }
                else
                {
                    // a rival selling on Franklin's square; a higher level square resists better
                    op.influence = System.Math.Min(100, op.influence + System.Math.Max(2, 7 - cell.value));
                    if (op.influence >= 50 && !op.warned)
                    {
                        op.warned = true;
                        EmpireWorld.Rumour("~y~" + op.cell + "~s~ passe sous l'influence des ~r~" + op.gang + "~s~ (" + op.influence + " %).");
                    }
                }

                if (op.influence >= 100) TakeOverByTrade(op, cell, gang, owner);
            }

            RefreshBlips();
            EmpireCore.RequestSave();
        }

        private static void TakeOverByTrade(DealerOp op, GridTurfZone cell, Gang winner, Gang loser)
        {
            cell.ownerGangName = winner.name;
            cell.ChangeValue(1);
            ZoneManager.instance.RefreshZoneBlips();
            ZoneManager.instance.SaveZoneData(false);
            if (loser != null) EmpireArmy.RegisterCasualties(loser, 2);

            if (winner.isPlayerOwned)
            {
                EmpireWorld.Rumour("Tes dealers tiennent ~g~" + cell.zoneName + "~s~ : le carré est à toi" + (loser != null ? ", pris aux " + loser.name : "") + ".");
                EmpireCore.Data.AddJournal(cell.zoneName + " pris par la vente.");
                EmpireCore.Data.zonesConquered++;
            }
            else
            {
                EmpireWorld.Rumour("Les ~r~" + winner.name + "~s~ ont pris ~y~" + cell.zoneName + "~s~ par la vente.");
                EmpireCore.Data.AddJournal(cell.zoneName + " perdu face aux dealers des " + winner.name + ".");
            }
            EndOp(op, returnMen: true);
        }

        /// <summary>rival dealers beaten by Franklin's men: their men are lost</summary>
        public static void EndRivalOp(DealerOp op) { EndOp(op, returnMen: false); }

        private static void EndOp(DealerOp op, bool returnMen)
        {
            EmpireCore.Data.dealerOps.Remove(op);
            Gang g = GangManager.instance.GetGangByName(op.gang);
            if (returnMen && g != null && op.men > 0) EmpireArmy.Recruit(g, op.men);
            if (g != null && g.isPlayerOwned && op.stock > 0) EmpireCore.Data.AddToBag(new ItemStack(op.drug, op.stock));

            Blip b;
            if (opBlips.TryGetValue(op.cell, out b)) { if (b != null && b.Exists()) b.Delete(); opBlips.Remove(op.cell); }
            DeletePeds(op.cell);
            EmpireCore.RequestSave();
        }

        public static void RefreshBlips()
        {
            Gang pg = GangManager.instance.PlayerGang;
            foreach (DealerOp op in EmpireCore.Data.dealerOps)
            {
                GridTurfZone cell = Cell(op.cell);
                Gang g = GangManager.instance.GetGangByName(op.gang);
                if (cell == null || g == null) continue;
                Blip b;
                if (!opBlips.TryGetValue(op.cell, out b) || b == null || !b.Exists())
                {
                    b = World.CreateBlip(cell.zoneBlipPosition + new Vector3(40f, 40f, 0));
                    b.Sprite = BlipSprite.Drugs;
                    b.IsShortRange = false;
                    opBlips[op.cell] = b;
                }
                Function.Call(Hash.SET_BLIP_COLOUR, b.Handle, g.blipColor);
                b.IsFlashing = !g.isPlayerOwned && op.influence >= 50;
                b.Name = (g == pg ? "Tes dealers" : "Dealers des " + g.name) + " (influence " + op.influence + " %)";
            }
        }

        /// <summary>dealers are visible when Franklin is close: a rival's dealers can be chased (killing them ends the operation)</summary>
        private static void TickOpPeds()
        {
            Ped player = Game.Player.Character;
            foreach (DealerOp op in new List<DealerOp>(EmpireCore.Data.dealerOps))
            {
                GridTurfZone cell = Cell(op.cell);
                Gang g = GangManager.instance.GetGangByName(op.gang);
                if (cell == null || g == null) continue;
                float d = player.Position.DistanceTo2D(cell.zoneBlipPosition);
                List<Ped> peds;
                opPeds.TryGetValue(op.cell, out peds);

                if (d > 320f)
                {
                    if (peds != null) DeletePeds(op.cell);
                    continue;
                }
                if (peds == null && d < 220f)
                {
                    peds = SpawnDealers(g, cell, op.men);
                    opPeds[op.cell] = peds;
                    continue;
                }
                if (peds == null || g.isPlayerOwned || peds.Count == 0) continue;

                // Franklin's men on the spot go after them
                SendCrewAgainst(peds, g);

                if (peds.TrueForAll(p => p == null || !p.Exists() || p.IsDead))
                {
                    GTA.UI.Screen.ShowSubtitle("Dealers des ~r~" + g.name + "~s~ éliminés. " + op.cell + " est tranquille.", 4000);
                    EmpireLogistics.ChasedOff(op, GangManager.instance.PlayerGang, "Les dealers des ~r~" + g.name + "~s~ à " + op.cell + " sont tombés");
                }
            }
        }

        private static readonly HashSet<int> crewSent = new HashSet<int>();

        /// <summary>Franklin's members close to rival dealers selling on his turf attack them (and the rival gang becomes hostile)</summary>
        private static void SendCrewAgainst(List<Ped> dealers, Gang rival)
        {
            Gang pg = GangManager.instance.PlayerGang;
            Ped target = dealers.Find(d => d != null && d.Exists() && !d.IsDead);
            if (target == null) return;
            bool any = false;
            foreach (SpawnedGangMember m in SpawnManager.instance.memberAIs)
            {
                Ped p = m.watchedPed;
                if (p == null || m.myGang != pg || !p.IsAlive || p == Game.Player.Character) continue;
                if (p.Position.DistanceTo(target.Position) > 140f) continue;
                if (crewSent.Contains(p.Handle) && p.IsInCombat) continue;
                crewSent.Add(p.Handle);
                p.Task.FightAgainst(target);
                any = true;
            }
            if (any) EmpireCalm.Provoke(rival);
        }

        private static List<Ped> SpawnDealers(Gang g, GridTurfZone cell, int count)
        {
            var list = new List<Ped>();
            Vector3 spot;
            if (!World.GetSafePositionForPed(cell.zoneBlipPosition + new Vector3(0, 0, 2f), out spot, GetSafePositionFlags.OnlyPavement | GetSafePositionFlags.NotInterior))
            {
                if (!World.GetSafePositionForPed(cell.zoneBlipPosition + new Vector3(0, 0, 2f), out spot, GetSafePositionFlags.NotInterior)) return list;
            }
            for (int i = 0; i < System.Math.Max(1, System.Math.Min(count, 3)); i++)
            {
                if (g.memberVariations.Count == 0) break;
                PotentialGangMember v = RandoMath.RandomElement(g.memberVariations);
                Model m = new Model(v.modelHash);
                if (!m.IsInCdImage || !m.Request(1500)) continue;
                Ped p = World.CreatePed(m, spot + new Vector3(i * 1.2f, 0.8f * i, 0), (float)(RandoMath.CachedRandom.NextDouble() * 360));
                m.MarkAsNoLongerNeeded();
                if (p == null) continue;
                v.SetPedAppearance(p);
                p.IsPersistent = true;
                p.RelationshipGroup = g.relGroup;
                p.Weapons.Give(WeaponHash.Pistol, 120, false, true);
                EmpireWar.SetupFighter(p);
                p.Task.StartScenarioInPlace("WORLD_HUMAN_DRUG_DEALER", 0, true);
                Blip b = p.AddBlip();
                b.Scale = 0.6f;
                Function.Call(Hash.SET_BLIP_COLOUR, b.Handle, g.blipColor);
                b.Name = g.isPlayerOwned ? "Ton dealer" : "Dealer des " + g.name;
                list.Add(p);
            }
            return list;
        }

        private static void DeletePeds(string cellName)
        {
            List<Ped> peds;
            if (!opPeds.TryGetValue(cellName, out peds)) return;
            foreach (Ped p in peds)
            {
                if (p == null || !p.Exists()) continue;
                if (p.AttachedBlip != null) p.AttachedBlip.Delete();
                if (p.IsDead) p.MarkAsNoLongerNeeded(); else p.Delete();
            }
            opPeds.Remove(cellName);
        }

        public static void Abort()
        {
            foreach (string c in new List<string>(opPeds.Keys)) DeletePeds(c);
            foreach (Blip b in opBlips.Values) if (b != null && b.Exists()) b.Delete();
            opBlips.Clear();
            EndPolice(false, silent: true);
        }

        #endregion

        #region police wave after a battle

        public const int POLICE_SECONDS = 90;
        public const float POLICE_AREA = 260f;
        private static TurfZone policeZone;
        public static bool PoliceWaveActive { get { return policeZone != null; } }
        private static int policeEnd;
        private static TextElement policeText;

        /// <summary>
        /// after a battle the police may come. Player involved: survive the wave in the area to keep the square.
        /// Rival-only battle: sometimes the police simply close the corner (square goes neutral).
        /// </summary>
        public static void AfterBattle(GangWar war, bool defenderVictory, int totalLosses)
        {
            if (!EmpireCore.EmpireActive) return;
            var rnd = RandoMath.CachedRandom;
            Gang winner = defenderVictory ? war.defendingGang : war.attackingGang;

            if (war.IsPlayerGangInvolved())
            {
                if (!winner.isPlayerOwned || policeZone != null || !(war.isFocused || war.playerNearWarzone)) return;
                int chance = System.Math.Min(70, 25 + totalLosses);
                if (rnd.Next(100) >= chance) return;

                policeZone = war.warZone;
                policeEnd = Game.GameTime + POLICE_SECONDS * 1000;
                if (Game.Player.WantedLevel < 3) Game.Player.WantedLevel = 3;
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Bed", "WastedSounds", false);
                Notification.Show(NotificationIcon.Lamar, "Lamar", "Les flics arrivent !",
                    "Quelqu'un a prévenu la police. Tiens ~y~" + policeZone.zoneName + "~s~ pendant " + POLICE_SECONDS + " s sans mourir ni te faire arrêter, sinon c'est eux qui prennent le coin.");
            }
            else if (rnd.Next(100) < 15)
            {
                war.warZone.ownerGangName = "none";
                war.warZone.ChangeValue(0);
                ZoneManager.instance.RefreshZoneBlips();
                ZoneManager.instance.SaveZoneData(false);
                EmpireWorld.Rumour("Après la fusillade, la police a bouclé ~y~" + war.warZone.zoneName + "~s~. Le coin n'est plus à personne.", notify: false);
            }
        }

        private static void TickPolice(int now)
        {
            if (policeZone == null) return;
            Ped p = Game.Player.Character;
            bool arrested = Function.Call<bool>(Hash.IS_PLAYER_BEING_ARRESTED, Game.Player, true);
            float dist = p.Position.DistanceTo2D(policeZone.zoneBlipPosition);

            if (p.IsDead || arrested || dist > POLICE_AREA)
            {
                EndPolice(false);
                return;
            }
            if (now >= policeEnd || Game.Player.WantedLevel == 0)
            {
                EndPolice(true);
                return;
            }

            if (policeText == null)
            {
                policeText = new TextElement("", new Point((int)GTA.UI.Screen.Width / 2, 50), 0.5f, Color.FromArgb(255, 90, 150, 255)) { Alignment = Alignment.Center, Outline = true };
            }
            int left = (policeEnd - now) / 1000;
            policeText.Caption = string.Format("VAGUE DE POLICE · tiens {0} : {1}:{2:00}", policeZone.zoneName, left / 60, left % 60);
            policeText.Draw();
        }

        private static void EndPolice(bool held, bool silent = false)
        {
            TurfZone z = policeZone;
            policeZone = null;
            if (z == null || silent) return;

            if (held)
            {
                Game.Player.WantedLevel = 0;
                GTA.UI.Screen.ShowSubtitle("La police se retire. ~g~" + z.zoneName + "~s~ reste à toi.", 5000);
                EmpireCore.Data.AddJournal("Vague de police repoussée à " + z.zoneName + ".");
            }
            else
            {
                z.ownerGangName = "none";
                z.ChangeValue(0);
                ZoneManager.instance.RefreshZoneBlips();
                ZoneManager.instance.SaveZoneData(false);
                Notification.Show(NotificationIcon.Lamar, "Lamar", "Coin perdu", "La police a pris possession de ~y~" + z.zoneName + "~s~. Il n'est plus à personne.");
                EmpireCore.Data.AddJournal(z.zoneName + " bouclé par la police.");
            }
            EmpireCore.RequestSave();
        }

        #endregion
    }
}
