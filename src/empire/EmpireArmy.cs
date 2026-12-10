using GTA.Math;
using GTA.Native;
using System;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>how many men a gang really has (saved)</summary>
    public class GangManpower
    {
        public string gang;
        public int current;
    }

    /// <summary>
    /// Franklin : L'Empire — real manpower and the aftermath of battles.
    ///  - every gang has a headcount; men killed in a battle are gone, and the headcount caps how many can fight
    ///  - headcount comes back slowly (recruiting), faster with more territory
    ///  - at the end of a battle the losers flee the area, and their nearby squares lose a level (weakened)
    /// </summary>
    public static class EmpireArmy
    {
        public const int MIN_TO_ATTACK = 5;
        public const int REGEN_INTERVAL_MS = 60000;

        private static int nextRegen = 0;

        private static int Squares(Gang g) { return ZoneManager.instance.GetZonesControlledByGang(g.name).Count; }

        public const int MAX_MEN = 400;

        /// <summary>
        /// headcount ceiling, exponential with territory: 15 x 1.07^squares, +8 % per gang level, max 400.
        /// 6 squares ~ 22 men, 20 ~ 58, 28 ~ 100, 40 ~ 225.
        /// </summary>
        public static int Max(Gang g)
        {
            int squares = EmpireGrid.Active ? Squares(g) : Squares(g) * 3; // old quartiers were ~3 squares
            double men = 15.0 * System.Math.Pow(1.07, squares) * (1.0 + 0.08 * EmpireWar.GangLevel(g));
            return RandoMath.ClampValue((int)System.Math.Round(men), 15, MAX_MEN);
        }

        private static GangManpower Entry(Gang g)
        {
            GangManpower m = EmpireCore.Data.manpower.Find(x => x.gang == g.name);
            if (m == null)
            {
                m = new GangManpower { gang = g.name, current = Max(g) };
                EmpireCore.Data.manpower.Add(m);
            }
            return m;
        }

        public static int Current(Gang g)
        {
            return Entry(g).current;
        }

        /// <summary>new recruits join the gang (never above its ceiling)</summary>
        public static void Recruit(Gang g, int count)
        {
            if (g == null || count <= 0 || !EmpireCore.EmpireActive) return;
            GangManpower m = Entry(g);
            m.current = System.Math.Min(Max(g), m.current + count);
            EmpireCore.RequestSave();
        }

        public static void RegisterCasualties(Gang g, int count)
        {
            if (g == null || count <= 0 || !EmpireCore.EmpireActive) return;
            GangManpower m = Entry(g);
            m.current = System.Math.Max(0, m.current - count);
            EmpireCore.RequestSave();
        }

        /// <summary>recruiting: every minute each gang gets back 1 man + 3 % of its ceiling</summary>
        public static void Tick(int now)
        {
            if (now < nextRegen) return;
            nextRegen = now + REGEN_INTERVAL_MS;
            foreach (Gang g in GangManager.instance.gangData.gangs)
            {
                GangManpower m = Entry(g);
                int max = Max(g);
                if (m.current < max) m.current = System.Math.Min(max, m.current + 1 + (int)(max * 0.03));
                else if (m.current > max) m.current = max; // lost territory: can't feed as many men
            }
            EmpireCore.RequestSave();
        }

        public static string Describe(Gang g)
        {
            return Current(g) + " / " + Max(g) + " hommes";
        }

        #region end of battle

        /// <summary>
        /// called when a battle ends: losers flee, their squares around the fight are weakened, the journal records the losses
        /// </summary>
        public static void OnWarEnded(GangWar war, bool defenderVictory, int attackerLosses, int defenderLosses)
        {
            if (!EmpireCore.EmpireActive) return;
            Gang loser = defenderVictory ? war.attackingGang : war.defendingGang;
            Gang winner = defenderVictory ? war.defendingGang : war.attackingGang;

            // 1. the losers run away: this street isn't theirs anymore and they're outnumbered
            int fled = 0;
            if (war.playerNearWarzone || war.isFocused)
            {
                Ped player = MindControl.CurrentPlayerCharacter;
                foreach (SpawnedGangMember m in new List<SpawnedGangMember>(SpawnManager.instance.memberAIs))
                {
                    Ped p = m.watchedPed;
                    if (p == null || m.myGang != loser || !p.IsAlive) continue;
                    if (p.Position.DistanceTo(player.Position) > 300f) continue;
                    p.Task.ClearAll();
                    p.BlockPermanentEvents = true;
                    Function.Call(Hash.TASK_SMART_FLEE_PED, p, player, 400f, -1, false, false);
                    m.Die(); // the mod lets go of them; the game removes them once they are out of sight
                    fled++;
                }
                if (fled > 0)
                {
                    GTA.UI.Screen.ShowSubtitle("Les ~r~" + loser.name + "~s~ battent en retraite !", 4000);
                }
            }

            // 2. weakened territory: the loser's squares around the fight lose a level
            var weakened = new List<TurfZone>();
            var cell = war.warZone as GridTurfZone;
            if (cell != null)
            {
                foreach (GridTurfZone n in EmpireGrid.Neighbours(cell))
                {
                    if (n.ownerGangName == loser.name && n.value > 0) { n.ChangeValue(n.value - 1); weakened.Add(n); }
                }
                ZoneManager.instance.SaveZoneData(false);
            }

            // 3. journal
            if (war.IsPlayerGangInvolved())
            {
                Gang pg = GangManager.instance.PlayerGang;
                int ours = pg == war.attackingGang ? attackerLosses : defenderLosses;
                int theirs = pg == war.attackingGang ? defenderLosses : attackerLosses;
                EmpireCore.Data.AddJournal(string.Format("Bataille de {0} : {1}. Pertes : {2} chez nous, {3} en face.{4}",
                    war.warZone.zoneName, winner.isPlayerOwned ? "victoire" : "défaite", ours, theirs,
                    weakened.Count > 0 ? " " + weakened.Count + " carré(s) des " + loser.name + " affaibli(s)." : ""));
            }
            EmpireCore.RequestSave();

            // 4. the police may come
            EmpireDrugs.AfterBattle(war, defenderVictory, attackerLosses + defenderLosses);
        }

        #endregion
    }
}
