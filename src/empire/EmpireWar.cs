using GTA.Math;
using GTA.Native;
using System;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — gang war rules (only while the campaign is active; the original rules apply otherwise).
    ///  - every gang is armed with a kit that fits its identity, and has cars, motorbikes or bicycles
    ///  - war size depends on the territories of both sides; battles are short
    ///  - battles are won by holding every point (placed in front of real doors) for DOMINATION_SECONDS, or by tickets
    ///  - members engage nearby enemies instead of running past them
    /// </summary>
    public static class EmpireWar
    {
        public const int DATA_VERSION = 1;
        public const int CONTROL_POINTS = 3;
        public const int DOMINATION_SECONDS = 30;
        public const float WAR_AREA_RADIUS = 150f;
        public const float ENGAGE_DISTANCE = 45f;

        #region arsenals and vehicles

        public static readonly Dictionary<string, WeaponHash[]> GangKits = new Dictionary<string, WeaponHash[]>
        {
            { "Families",         new[] { WeaponHash.Pistol, WeaponHash.MicroSMG, WeaponHash.SawnOffShotgun, WeaponHash.Bat } },
            { "Ballas",           new[] { WeaponHash.Pistol, WeaponHash.MicroSMG, WeaponHash.SawnOffShotgun, WeaponHash.Machete } },
            { "Vagos",            new[] { WeaponHash.Pistol, WeaponHash.MachinePistol, WeaponHash.PumpShotgun, WeaponHash.Knife } },
            { "Marabunta Grande", new[] { WeaponHash.Pistol, WeaponHash.MicroSMG, WeaponHash.SawnOffShotgun, WeaponHash.Machete } },
            { "The Lost MC",      new[] { WeaponHash.Pistol, WeaponHash.PumpShotgun, WeaponHash.MicroSMG, WeaponHash.Hatchet } },
            { "Rednecks",         new[] { WeaponHash.Pistol, WeaponHash.DoubleBarrelShotgun, WeaponHash.PumpShotgun, WeaponHash.Knife } },
            { "Kkangpae",         new[] { WeaponHash.Pistol, WeaponHash.SMG, WeaponHash.PumpShotgun, WeaponHash.Knife } },
            { "Mafia arménienne", new[] { WeaponHash.Pistol, WeaponHash.SMG, WeaponHash.AssaultRifle, WeaponHash.Knife } },
        };

        /// <summary>Franklin's crew, by the style chosen when founding (Rue, Business, Tactique)</summary>
        public static readonly WeaponHash[][] CrewKits =
        {
            new[] { WeaponHash.Pistol, WeaponHash.MicroSMG, WeaponHash.SawnOffShotgun, WeaponHash.Bat },
            new[] { WeaponHash.Pistol, WeaponHash.SMG, WeaponHash.Knife },
            new[] { WeaponHash.Pistol, WeaponHash.CarbineRifle, WeaponHash.PumpShotgun, WeaponHash.Knife },
        };

        /// <summary>two-wheelers added to each gang's garage (cars come from LoreGangs)</summary>
        public static readonly Dictionary<string, string[]> GangExtraVehicles = new Dictionary<string, string[]>
        {
            { "Families",         new[] { "bmx", "faggio" } },
            { "Ballas",           new[] { "bmx", "pcj" } },
            { "Vagos",            new[] { "sanchez", "faggio" } },
            { "Marabunta Grande", new[] { "sanchez", "bmx" } },
            { "The Lost MC",      new[] { "daemon", "hexer" } },
            { "Rednecks",         new[] { "sanchez", "blazer" } },
            { "Kkangpae",         new[] { "akuma" } },
            { "Mafia arménienne", new[] { "akuma" } },
        };

        public static readonly string[][] CrewExtraVehicles =
        {
            new[] { "bmx", "faggio" },
            new[] { "akuma" },
            new[] { "sanchez" },
        };

        public static void GiveKit(Gang g, IEnumerable<WeaponHash> kit)
        {
            foreach (WeaponHash w in kit)
            {
                if (!g.gangWeaponHashes.Contains(w)) g.gangWeaponHashes.Add(w);
            }
        }

        public static void GiveVehicles(Gang g, IEnumerable<string> models)
        {
            foreach (string name in models)
            {
                int hash = Game.GenerateHash(name);
                if (g.carVariations.Exists(c => c.modelHash == hash)) continue;
                if (!new Model(hash).IsInCdImage) continue;
                g.carVariations.Add(new PotentialGangVehicle(hash));
            }
        }

        /// <summary>
        /// one-time upgrade of an existing campaign: arms every gang and adds their two-wheelers.
        /// Nothing is removed (weapons bought or vehicles registered by the player stay).
        /// </summary>
        public static void UpgradeExistingCampaign()
        {
            EmpireData data = EmpireCore.Data;
            if (!data.setupDone || data.warVersion >= DATA_VERSION) return;

            foreach (Gang g in GangManager.instance.gangData.gangs)
            {
                WeaponHash[] kit;
                string[] extra;
                if (g.isPlayerOwned)
                {
                    int style = RandoMath.ClampValue(data.crewStyle, 0, CrewKits.Length - 1);
                    GiveKit(g, CrewKits[style]);
                    if (GangKits.TryGetValue(g.name, out kit)) GiveKit(g, kit); // e.g. Franklin's gang named "Families"
                    GiveVehicles(g, CrewExtraVehicles[style]);
                }
                else
                {
                    if (GangKits.TryGetValue(g.name, out kit)) GiveKit(g, kit);
                    if (GangExtraVehicles.TryGetValue(g.name, out extra)) GiveVehicles(g, extra);
                }
            }

            data.warVersion = DATA_VERSION;
            data.AddJournal("Tous les gangs se sont armés. Les guerres vont être plus courtes et plus dures.");
            data.Save();
            GangManager.instance.SaveGangData(false);
        }

        #endregion

        #region settings

        /// <summary>
        /// war settings used by the campaign. Applied over ModOptions at start and whenever the options are reloaded.
        /// </summary>
        public static void ApplyWarOptions()
        {
            if (!EmpireCore.EmpireActive || ModOptions.instance == null) return;
            ModOptions o = ModOptions.instance;
            bool changed = o.membersSpawnWithMeleeOnly || o.maxDistToWarBlipBeforePlayerLeavesWar > WAR_AREA_RADIUS ||
                o.warsMinNumControlPoints != CONTROL_POINTS || o.warsMaxExtraControlPoints != 0;

            o.membersSpawnWithMeleeOnly = false;           // everyone fights with real weapons
            o.gangsStartWithPistols = true;
            o.maxDistToWarBlipBeforePlayerLeavesWar = (int)WAR_AREA_RADIUS;
            o.maxDistanceBetweenWarSpawns = 120;
            o.minDistanceBetweenWarSpawns = 35;
            o.warsMinNumControlPoints = CONTROL_POINTS;
            o.warsMaxExtraControlPoints = 0;
            o.distanceToCaptureWarControlPoint = 6;
            o.msTimeBetweenWarPunishingForNoSpawns = 8000;   // a side with no point left bleeds slowly, not instantly

            if (changed) o.SaveOptions(false);
        }

        #endregion

        #region war size

        /// <summary>territory weight of a gang: squares owned, 2 squares counting like one of the old quartiers</summary>
        private static int Territories(Gang g)
        {
            int squares = ZoneManager.instance.GetZonesControlledByGang(g.name).Count;
            return EmpireGrid.Active ? (squares + 1) / 2 : squares;
        }

        /// <summary>gang level from its upgrades (health, armor, accuracy): 0 to 5</summary>
        public static float GangLevel(Gang g)
        {
            ModOptions o = ModOptions.instance;
            float hp = (g.memberHealth - o.startingGangMemberHealth) / (float)System.Math.Max(1, o.maxGangMemberHealth - o.startingGangMemberHealth);
            float ar = g.memberArmor / (float)System.Math.Max(1, o.maxGangMemberArmor);
            float ac = g.memberAccuracyLevel / (float)System.Math.Max(1, o.maxGangMemberAccuracy);
            return RandoMath.ClampValue((hp + ar + ac) / 3f, 0f, 1f) * 5f;
        }

        /// <summary>influence around a zone: how many of the gang's other territories are close by (max 3)</summary>
        public static int Influence(Gang g, TurfZone zone)
        {
            var cell = zone as GridTurfZone;
            if (cell != null)
            {
                int owned = EmpireGrid.Neighbours(cell).FindAll(c => c.ownerGangName == g.name).Count;
                return System.Math.Min(owned, 3);
            }
            int n = 0;
            foreach (TurfZone z in ZoneManager.instance.GetZonesControlledByGang(g.name))
            {
                if (z != zone && z.zoneBlipPosition.DistanceTo2D(zone.zoneBlipPosition) < 1500f) n++;
            }
            return System.Math.Min(n, 3);
        }

        /// <summary>attack power of a gang against a zone: territories + gang level + local influence</summary>
        public static int AttackPower(Gang attacker, TurfZone target)
        {
            return System.Math.Min(Territories(attacker), 10) + (int)(2 * GangLevel(attacker)) + 2 * Influence(attacker, target);
        }

        /// <summary>the size of an attack is no longer chosen: it follows the attacking gang's power</summary>
        public static GangWarManager.AttackStrength AutoStrength(Gang attacker, TurfZone target)
        {
            int p = AttackPower(attacker, target);
            if (p < 6) return GangWarManager.AttackStrength.light;
            if (p < 11) return GangWarManager.AttackStrength.medium;
            if (p < 16) return GangWarManager.AttackStrength.large;
            return GangWarManager.AttackStrength.massive;
        }

        public const int MAX_TICKETS = 40;
        public const float HOME_ADVANTAGE = 1.2f;
        public const float MAX_RATIO = 1.5f;

        /// <summary>
        /// men an attacking gang commits: attack size + 20 % of its headcount + 2 x gang level, max 40, never more than it has
        /// </summary>
        public static int AttackerTickets(Gang attacker, GangWarManager.AttackStrength strength)
        {
            int[] bySize = { 6, 10, 14, 20 };
            int men = EmpireArmy.Current(attacker);
            int t = bySize[(int)strength] + (int)(0.2f * men) + (int)(2 * GangLevel(attacker));
            t = (int)(t * attacker.memberAmountInWarsMultiplier);
            return System.Math.Max(2, System.Math.Min(System.Math.Min(t, MAX_TICKETS), men));
        }

        /// <summary>
        /// men a defending gang commits: (6 + 2 x square level + 2 x local influence + 30 % of its headcount) x 1.2 home advantage,
        /// max 40, never more than it has
        /// </summary>
        public static int DefenderTickets(Gang defender, TurfZone zone)
        {
            int men = EmpireArmy.Current(defender);
            float t = 6 + 2 * zone.value + 2 * Influence(defender, zone) + 0.3f * men + (int)(2 * GangLevel(defender));
            t *= HOME_ADVANTAGE * defender.memberAmountInWarsMultiplier;
            return System.Math.Max(2, System.Math.Min(System.Math.Min((int)t, MAX_TICKETS), men));
        }

        /// <summary>
        /// keeps battles fair: an outnumbered side calls in more of its men, up to 1 against 1.5 (if it has them)
        /// </summary>
        public static void Balance(Gang attacker, Gang defender, ref int attackerTickets, ref int defenderTickets)
        {
            int attMen = EmpireArmy.Current(attacker), defMen = EmpireArmy.Current(defender);
            if (attackerTickets > defenderTickets * MAX_RATIO)
                defenderTickets = System.Math.Min(System.Math.Min(defMen, MAX_TICKETS), (int)System.Math.Ceiling(attackerTickets / MAX_RATIO));
            else if (defenderTickets > attackerTickets * MAX_RATIO)
                attackerTickets = System.Math.Min(System.Math.Min(attMen, MAX_TICKETS), (int)System.Math.Ceiling(defenderTickets / MAX_RATIO));
        }

        /// <summary>the gang holding the most squares (null if nobody owns anything)</summary>
        public static Gang Leader()
        {
            Gang best = null;
            int bestCount = 0;
            foreach (Gang g in GangManager.instance.gangData.gangs)
            {
                int n = ZoneManager.instance.GetZonesControlledByGang(g.name).Count;
                if (n > bestCount) { bestCount = n; best = g; }
            }
            return best;
        }

        /// <summary>how many fighters can be on the ground at the same time when Franklin's gang fights</summary>
        public static int SimultaneousFighters(Gang a, Gang b)
        {
            return RandoMath.ClampValue(8 + Territories(a) + Territories(b), 10, ModOptions.instance.spawnedMemberLimit);
        }

        #endregion

        #region battle points

        /// <summary>
        /// candidate positions for the war points: in front of real doors near the fight, inside the contested territory first,
        /// then the recorded spawn points of the mod
        /// </summary>
        public static List<Vector3> FindPointCandidates(GangWar war, Vector3 reference)
        {
            float radius = ModOptions.instance.maxDistanceBetweenWarSpawns / 2f;
            Func<Vector3, bool> inZone = p => war.warZone.IsLocationInside(ZoneManager.LegacyGetZoneName(World.GetZoneDisplayName(p)), p);

            var rnd = RandoMath.CachedRandom;

            // 1. in front of real doors
            var doors = new List<Vector3>();
            foreach (DoorFinder.DoorFront d in DoorFinder.FindDoorFronts(reference, radius, false, inZone))
            {
                if (d.distance < 12f) continue; // not right on top of the player
                doors.Add(d.position);
            }
            // 2. in front of building facades
            var facades = FindFacadeFronts(reference, radius, inZone);

            Shuffle(doors);
            Shuffle(facades);
            var result = new List<Vector3>(doors);
            foreach (Vector3 f in facades) if (!result.Exists(r => r.DistanceTo2D(f) < 10f)) result.Add(f);

            // 3. last resort: the spawn points recorded by the mod
            if (result.Count < CONTROL_POINTS)
            {
                foreach (Vector3 p in PotentialSpawnsForWars.GetAllPotentialSpawnsInRadiusFromPos(reference, radius))
                {
                    if (inZone(p) && !result.Exists(r => r.DistanceTo2D(p) < 10f)) result.Add(p);
                }
            }
            return result;
        }

        private static void Shuffle(List<Vector3> list)
        {
            var rnd = RandoMath.CachedRandom;
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rnd.Next(i + 1);
                Vector3 t = list[i]; list[i] = list[j]; list[j] = t;
            }
        }

        /// <summary>
        /// spots on the pavement 2 m in front of a building wall: walkable street points, then rays at chest height to find the closest wall
        /// </summary>
        public static List<Vector3> FindFacadeFronts(Vector3 reference, float radius, Func<Vector3, bool> accept)
        {
            var result = new List<Vector3>();
            var rnd = RandoMath.CachedRandom;
            for (int attempt = 0; attempt < 45 && result.Count < 12; attempt++)
            {
                double ang = rnd.NextDouble() * System.Math.PI * 2;
                float dist = 15f + (float)rnd.NextDouble() * (radius - 15f);
                Vector3 cand = reference + new Vector3((float)System.Math.Cos(ang) * dist, (float)System.Math.Sin(ang) * dist, 1f);
                Vector3 street;
                if (!World.GetSafePositionForPed(cand, out street, GetSafePositionFlags.NotInterior | GetSafePositionFlags.NotWater)) continue;

                RaycastResult bestHit = default(RaycastResult);
                float bestD = 14f;
                for (int a = 0; a < 360; a += 45)
                {
                    double rad = a * System.Math.PI / 180;
                    Vector3 from = street + new Vector3(0, 0, 1.2f);
                    Vector3 to = from + new Vector3((float)System.Math.Cos(rad) * 14f, (float)System.Math.Sin(rad) * 14f, 0);
                    RaycastResult hit = World.Raycast(from, to, IntersectFlags.Map);
                    if (!hit.DidHit) continue;
                    float d = hit.HitPosition.DistanceTo(from);
                    if (d < bestD && System.Math.Abs(hit.SurfaceNormal.Z) < 0.3f) { bestD = d; bestHit = hit; } // vertical surface = wall
                }
                if (bestD >= 14f) continue;

                Vector3 normal = bestHit.SurfaceNormal;
                normal.Z = 0;
                if (normal.Length() < 0.1f) continue;
                normal.Normalize();
                Vector3 front = bestHit.HitPosition + normal * 2f;
                float z;
                if (!World.GetGroundHeight(front + new Vector3(0, 0, 1.5f), out z, GetGroundHeightMode.Normal)) continue;
                front.Z = z;
                if (System.Math.Abs(front.Z - street.Z) > 2.5f) continue;
                if (Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, front.X, front.Y, front.Z) != 0) continue;
                if (accept != null && !accept(front)) continue;
                Vector3 good;
                if (!DoorFinder.IsGoodEntrance(front, out good)) continue;
                front = good;
                if (result.Exists(r => r.DistanceTo2D(front) < 10f)) continue;
                result.Add(front);
            }
            return result;
        }

        /// <summary>true if a member of the point's current owner (or Franklin, for his gang) stands on it: it can't be taken</summary>
        public static bool IsPointDefended(WarControlPoint cp, float radius)
        {
            if (cp.ownerGang == null) return false;

            if (cp.ownerGang.isPlayerOwned && !MindControl.HasChangedBody &&
                MindControl.CurrentPlayerCharacter.IsAlive &&
                World.GetDistance(cp.position, MindControl.CurrentPlayerCharacter.Position) <= radius)
            {
                return true;
            }

            foreach (SpawnedGangMember m in SpawnManager.instance.memberAIs)
            {
                if (m.watchedPed != null && m.myGang == cp.ownerGang && m.watchedPed.IsAlive &&
                    World.GetDistance(cp.position, m.watchedPed.Position) <= radius)
                {
                    return true;
                }
            }
            return false;
        }

        #endregion

        #region where fighters appear

        /// <summary>a free walkable spot 4 to 16 m around a point, in the contested territory, so defenders don't all pop on the same spot</summary>
        public static Vector3 SpreadAround(GangWar war, Vector3 centre)
        {
            var rnd = RandoMath.CachedRandom;
            for (int i = 0; i < 6; i++)
            {
                double ang = rnd.NextDouble() * System.Math.PI * 2;
                float dist = 4f + (float)rnd.NextDouble() * 12f;
                Vector3 cand = centre + new Vector3((float)System.Math.Cos(ang) * dist, (float)System.Math.Sin(ang) * dist, 1f);
                Vector3 safe;
                if (!World.GetSafePositionForPed(cand, out safe, GetSafePositionFlags.NotInterior | GetSafePositionFlags.NotWater)) continue;
                if (safe.DistanceTo2D(centre) > 20f || System.Math.Abs(safe.Z - centre.Z) > 4f) continue;
                return safe;
            }
            return centre;
        }

        /// <summary>direction from the fight towards a gang's closest other territory (where its reinforcements come from)</summary>
        public static Vector3 HomeDirection(Gang g, TurfZone warZone, Vector3 fight)
        {
            TurfZone closest = null;
            float best = float.MaxValue;
            foreach (TurfZone z in ZoneManager.instance.GetZonesControlledByGang(g.name))
            {
                if (z == warZone) continue;
                float d = z.zoneBlipPosition.DistanceTo2D(fight);
                if (d < best) { best = d; closest = z; }
            }
            if (closest == null) return RandoMath.RandomDirection(true);
            Vector3 dir = closest.zoneBlipPosition - fight;
            dir.Z = 0;
            if (dir.Length() < 1f) return RandoMath.RandomDirection(true);
            dir.Normalize();
            return dir;
        }

        /// <summary>
        /// attackers don't own spawn points: they come in on foot from the edge of the fight, on the side of their closest territory
        /// </summary>
        public static Vector3 ApproachSpawn(Vector3 fight, Vector3 homeDir)
        {
            var rnd = RandoMath.CachedRandom;
            Vector3 side = new Vector3(-homeDir.Y, homeDir.X, 0);
            for (int i = 0; i < 8; i++)
            {
                float along = 90f + (float)rnd.NextDouble() * 40f;
                float lateral = ((float)rnd.NextDouble() * 2f - 1f) * 35f;
                Vector3 cand = fight + homeDir * along + side * lateral + new Vector3(0, 0, 2f);
                Vector3 safe;
                if (!World.GetSafePositionForPed(cand, out safe, GetSafePositionFlags.NotInterior | GetSafePositionFlags.NotWater)) continue;
                if (safe.DistanceTo2D(fight) < 70f) continue; // never on top of the fight
                return safe;
            }
            return Vector3.Zero;
        }

        #endregion

        #region combat AI

        /// <summary>
        /// a war member that sees an enemy close by fights it instead of running to the next point.
        /// Returns true if the member is now fighting.
        /// </summary>
        public static bool TryEngageNearbyEnemy(SpawnedGangMember member)
        {
            GangWar war = GangWarManager.instance.focusedWar;
            Ped ped = member.watchedPed;
            if (war == null || ped == null || !war.IsGangFightingInThisWar(member.myGang)) return false;
            if (ped.IsInCombat) return true;

            Gang enemyGang = war.attackingGang == member.myGang ? war.defendingGang : war.attackingGang;
            Ped target = null;
            float best = ENGAGE_DISTANCE;

            foreach (SpawnedGangMember other in SpawnManager.instance.memberAIs)
            {
                Ped op = other.watchedPed;
                if (op == null || other.myGang != enemyGang || !op.IsAlive) continue;
                float d = op.Position.DistanceTo(ped.Position);
                if (d < best) { best = d; target = op; }
            }

            if (enemyGang.isPlayerOwned && !ModOptions.instance.protagonistsAreSpectators)
            {
                Ped player = MindControl.CurrentPlayerCharacter;
                float d = player.Position.DistanceTo(ped.Position);
                if (player.IsAlive && d < best) { best = d; target = player; }
            }

            if (target == null) return false;

            ped.Weapons.Select(ped.Weapons.BestWeapon);
            ped.Task.Combat(target, TaskCombatFlags.None, TaskThreatResponseFlags.None);
            return true;
        }

        /// <summary>combat style of every gang member spawned while the campaign is active</summary>
        public static void SetupFighter(Ped ped)
        {
            Function.Call(Hash.SET_PED_COMBAT_MOVEMENT, ped, 2); // will advance
            Function.Call(Hash.SET_PED_COMBAT_RANGE, ped, 1);    // medium range
            Function.Call(Hash.SET_PED_COMBAT_ABILITY, ped, 1);  // average
            Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, ped, 46, true); // fight armed peds even if unarmed
        }

        #endregion
    }
}
