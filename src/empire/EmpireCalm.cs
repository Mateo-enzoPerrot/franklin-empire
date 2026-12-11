using GTA.Native;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — gangs only fight during gang wars.
    /// In the street, allies and enemies leave each other (and Franklin) alone,
    /// unless someone attacks them: then that gang fights back for a while.
    /// </summary>
    public static class EmpireCalm
    {
        /// <summary>how long a gang stays angry after Franklin (or his crew) attacked one of its members</summary>
        private const int ANGRY_MS = 120000;

        /// <summary>gang name -> game time until which it fights Franklin and his gang</summary>
        private static readonly Dictionary<string, int> angryUntil = new Dictionary<string, int>();
        private static int nextCheck;

        public static bool Active { get { return EmpireCore.EmpireActive; } }

        public static bool IsAngry(Gang g)
        {
            int until;
            return g != null && angryUntil.TryGetValue(g.name, out until) && Game.GameTime < until;
        }

        /// <summary>called after every relationship reset, so a gang that was attacked stays angry</summary>
        public static void ApplyProvocations()
        {
            if (!Active || GangManager.instance == null) return;
            Gang mine = GangManager.instance.PlayerGang;
            var playerGroup = Game.Player.Character.RelationshipGroup;
            foreach (Gang g in GangManager.instance.gangData.gangs)
            {
                if (g == mine || !IsAngry(g)) continue;
                g.relGroup.SetRelationshipBetweenGroups(playerGroup, Relationship.Hate, true);
                if (mine != null) g.relGroup.SetRelationshipBetweenGroups(mine.relGroup, Relationship.Hate, true);
            }
        }

        /// <summary>a gang becomes hostile now (its dealers were attacked on Franklin's turf)</summary>
        public static void Provoke(Gang g)
        {
            if (g == null) return;
            bool was = IsAngry(g);
            angryUntil[g.name] = Game.GameTime + ANGRY_MS;
            if (!was) { GangManager.instance.SetGangRelationsAccordingToAggrLevel(); EmpireNatives.Apply(); }
        }

        public static void Tick(int now)
        {
            if (!Active || now < nextCheck || GangManager.instance == null || SpawnManager.instance == null) return;
            nextCheck = now + 400;

            Ped player = Game.Player.Character;
            Gang mine = GangManager.instance.PlayerGang;
            bool changed = false;

            // a gang member hurt by Franklin, or by one of Franklin's men: his gang fights back
            foreach (SpawnedGangMember m in SpawnManager.instance.memberAIs)
            {
                if (m == null || m.watchedPed == null || !m.watchedPed.Exists() || m.myGang == null || m.myGang == mine) continue;
                Ped ped = m.watchedPed;
                bool hurtByUs = Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, ped, player, true);
                if (!hurtByUs && mine != null)
                {
                    Entity src = ped.Killer;
                    Ped attacker = src as Ped;
                    hurtByUs = attacker != null && attacker.Exists() && attacker.RelationshipGroup == mine.relGroup;
                }
                if (!hurtByUs) continue;
                Function.Call(Hash.CLEAR_ENTITY_LAST_DAMAGE_ENTITY, ped);
                if (!IsAngry(m.myGang)) changed = true;
                angryUntil[m.myGang.name] = now + ANGRY_MS;
            }

            // a gang that hurt Franklin is angry too (it shot first)
            if (player.Exists() && Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ANY_PED, player))
            {
                foreach (Gang g in GangManager.instance.gangData.gangs)
                {
                    if (g == mine) continue;
                    foreach (Ped near in World.GetNearbyPeds(player, 60f))
                    {
                        if (near.RelationshipGroup != g.relGroup) continue;
                        if (!Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, player, near, true)) continue;
                        if (!IsAngry(g)) changed = true;
                        angryUntil[g.name] = now + ANGRY_MS;
                        break;
                    }
                }
                Function.Call(Hash.CLEAR_ENTITY_LAST_DAMAGE_ENTITY, player);
            }

            // calm down when the time is over
            var calmed = new List<string>();
            foreach (var kv in angryUntil) if (now >= kv.Value) calmed.Add(kv.Key);
            foreach (string name in calmed) { angryUntil.Remove(name); changed = true; }

            if (changed)
            {
                GangManager.instance.SetGangRelationsAccordingToAggrLevel();
                EmpireNatives.Apply();
            }
        }
    }
}
