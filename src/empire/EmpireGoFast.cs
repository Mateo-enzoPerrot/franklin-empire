using GTA.Math;
using GTA.Native;
using GTA.UI;
using System.Collections.Generic;
using System.Drawing;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — go fast, started from the Empire app.
    /// Drive a loaded car to a buyer at least 7 km away. A rival gang gives chase; the police do too once they have seen the car,
    /// with roadblocks ahead. The buyer doesn't show up with the police around. The more damaged the car, the lower the pay.
    /// </summary>
    public static class EmpireGoFast
    {
        private const int TIME_MS = 15 * 60 * 1000;
        private const int COOLDOWN_MS = 5 * 60 * 1000;
        private const int FIRST_CHASE_MS = 20000, CHASE_GAP_MS = 60000;
        private const int MAX_CHASE_CARS = 3;
        private const float MIN_TRIP = 7000f, ARRIVAL_DISTANCE = 8f;
        /// <summary>shortest straight line worth asking the game for the real road distance</summary>
        private const float MIN_STRAIGHT = 4500f;

        private const float SPOTTED_DISTANCE = 70f;
        private const int PATROL_GAP_MS = 60000;
        private const int ROADBLOCK_GAP_MS = 45000;
        private const float ROADBLOCK_AHEAD = 230f, POLICE_LOST_DISTANCE = 450f;

        /// <summary>the cars Lamar can provide, one is picked at random (game model names)</summary>
        private static readonly string[] CarModels = { "felon" };
        private const float CHASER_LOST_DISTANCE = 350f;
        private const int BASE_REWARD = 3000;

        private class Chaser
        {
            public Vehicle car;
            public List<Ped> peds = new List<Ped>();
        }

        private static Vehicle ride;
        private static Blip rideBlip, destBlip;
        private static Vector3 dest;
        private static string destName;
        private static Gang rival;
        private static int reward, deadline, nextChase, chaseCars, nextThink, readyAt;
        private static bool loaded; // Franklin got in the ride at least once
        private static bool destOnRoad; // the buyer's spot has been put exactly on a road
        private static int nextPatrol, nextRoadblock;
        private static readonly List<Chaser> chasers = new List<Chaser>();
        /// <summary>police cars added by the mission (patrols and roadblocks)</summary>
        private static readonly List<Chaser> police = new List<Chaser>();
        private static TextElement hud;

        public static bool Active { get; private set; }

        #region start

        public static void Start()
        {
            int now = Game.GameTime;
            string why = null;
            if (Active || EmpireMissions.Active) why = "Termine d'abord la mission en cours.";
            else if (!EmpireCore.PlayerIsBoss) why = "Seul ~g~Franklin~s~ peut faire un go fast.";
            else if (now < readyAt) why = "Pas de marchandise pour l'instant. Reviens dans " + ((readyAt - now) / 60000 + 1) + " min.";
            else if (HideoutVisit.current != null || EmpireDrugs.PoliceWaveActive) why = "Ce n'est pas le moment.";
            else if (!Prepare(now)) why = "Pas de go fast possible ici. Essaie depuis une rue de la ville.";

            if (why != null) { GTA.UI.Screen.ShowSubtitle(why, 4000); return; }

            Notification.Show(NotificationIcon.Lamar, "Lamar", "Go fast",
                "La voiture est chargée. Amène-la à ~y~" + destName + "~s~ sans trop l'abîmer. Les ~r~" + rival.name + "~s~ sont au courant, et évite les flics.");
            GTA.UI.Screen.ShowSubtitle("Monte dans la ~b~voiture~s~.", 6000);
        }

        private static bool Prepare(int now)
        {
            Vector3 player = Game.Player.Character.Position;

            var rivals = GangManager.instance.gangData.gangs.FindAll(g => !g.isPlayerOwned && g.memberVariations.Count > 0 && Cars(g).Count > 0);
            if (rivals.Count == 0) return false;

            // the buyer waits in one of the far squares of the map
            var squares = ZoneManager.instance.zoneData.zoneList.FindAll(z => z.zoneBlipPosition.DistanceTo2D(player) > MIN_STRAIGHT);
            TurfZone square = null;
            float trip = 0;
            for (int i = 0; i < 40 && square == null && squares.Count > 0; i++)
            {
                TurfZone z = RandoMath.RandomElement(squares);
                squares.Remove(z);
                trip = TripLength(player, z.zoneBlipPosition);
                if (trip >= MIN_TRIP) square = z;
            }
            if (square == null) return false;
            dest = square.zoneBlipPosition;
            destOnRoad = false;

            float heading;
            Vector3 spot = SpawnManager.GenerateSpawnPosWithHeading(player.Around(60f), out heading);
            if (spot == Vector3.Zero || spot.DistanceTo(player) > 250f) return false;

            Model model = new Model(RandoMath.RandomElement(CarModels));
            if (!model.IsInCdImage || !model.Request(2000)) return false;
            ride = World.CreateVehicle(model, spot, heading);
            model.MarkAsNoLongerNeeded();
            if (ride == null) return false;
            ride.IsPersistent = true;
            ride.PlaceOnGround();

            rideBlip = ride.AddBlip();
            rideBlip.Color = BlipColor.Blue;
            rideBlip.IsShortRange = false;
            rideBlip.Name = "Voiture à livrer";

            rival = RandoMath.RandomElement(rivals);
            destName = square.GetDisplayName();
            reward = BASE_REWARD + (int)(trip / 2);
            deadline = now + TIME_MS;
            loaded = false;
            chaseCars = 0;
            nextThink = 0;
            nextPatrol = nextRoadblock = 0;
            Active = true;
            EmpireCore.Data.AddJournal("Go fast lancé vers " + destName + ".");
            EmpireCore.RequestSave();
            return true;
        }

        /// <summary>road distance if the game can work it out, otherwise the straight line (always shorter, so never below the minimum by mistake)</summary>
        private static float TripLength(Vector3 from, Vector3 to)
        {
            float straight = from.DistanceTo2D(to);
            float road = Function.Call<float>(Hash.CALCULATE_TRAVEL_DISTANCE_BETWEEN_POINTS, from.X, from.Y, from.Z, to.X, to.Y, to.Z);
            return road > straight && road < straight * 3f ? road : straight; // the game answers 100000 when it doesn't know
        }

        private static List<PotentialGangVehicle> Cars(Gang g)
        {
            return g.carVariations.FindAll(c => c.knownVehicleType == VehicleType.car);
        }

        #endregion

        public static void Tick(int now)
        {
            if (!Active) return;
            Ped player = Game.Player.Character;

            if (!EmpireCore.PlayerIsBoss) { Fail("Franklin a lâché le go fast."); return; }
            if (player.IsDead || Function.Call<bool>(Hash.IS_PLAYER_BEING_ARRESTED, Game.Player, true)) { Fail("Franklin n'a pas pu finir le go fast."); return; }
            if (ride == null || !ride.Exists() || ride.IsDead || ride.EngineHealth <= 0) { Fail("La voiture est détruite."); return; }
            if (now > deadline) { Fail("Trop tard, l'acheteur est parti."); return; }

            bool driving = player.IsInVehicle(ride);
            DrawHud(now, driving);

            if (driving && dest.DistanceTo2D(ride.Position) < 60f)
            {
                World.DrawMarker(MarkerType.VerticalCylinder, dest - new Vector3(0, 0, 1f), Vector3.Zero, Vector3.Zero,
                    new Vector3(ARRIVAL_DISTANCE, ARRIVAL_DISTANCE, 1.5f), Color.FromArgb(120, 240, 200, 60));
            }

            if (now < nextThink) return;
            nextThink = now + 500;

            if (driving && !loaded)
            {
                loaded = true;
                nextChase = now + FIRST_CHASE_MS;
                nextPatrol = now + PATROL_GAP_MS / 2;
                destBlip = World.CreateBlip(dest);
                destBlip.Color = BlipColor.Yellow;
                destBlip.Name = "Acheteur";
                destBlip.ShowRoute = true;
                GTA.UI.Screen.ShowSubtitle("Livre la marchandise à ~y~" + destName + "~s~.", 6000);
            }

            // roads are only known for sure near Franklin: the exact spot is chosen on the way in
            if (!destOnRoad && loaded && player.Position.DistanceTo2D(dest) < 300f)
            {
                Vector3 street = World.GetNextPositionOnStreet(dest);
                if (street != Vector3.Zero && street.DistanceTo2D(dest) < 300f)
                {
                    dest = street;
                    destOnRoad = true;
                    destBlip.Position = dest;
                    destBlip.ShowRoute = true;
                }
            }

            if (driving && ride.Position.DistanceTo2D(dest) < ARRIVAL_DISTANCE && ride.Speed < 2f)
            {
                if (Game.Player.WantedLevel == 0) { Succeed(); return; }
                GTA.UI.Screen.ShowSubtitle("Sème la ~b~police~s~ : l'acheteur ne viendra pas avec les flics.", 1500);
            }

            TickPolice(now, player, driving);

            TickChasers(player);
            if (driving && chaseCars < MAX_CHASE_CARS && now >= nextChase)
            {
                nextChase = now + (SpawnChaser(player) ? CHASE_GAP_MS : 5000);
            }
        }

        #region chasers

        private static bool SpawnChaser(Ped player)
        {
            float heading;
            Vector3 spot = SpawnManager.GenerateSpawnPosWithHeading(ride.Position - ride.ForwardVector * 110f, out heading);
            float d = spot.DistanceTo(ride.Position);
            if (spot == Vector3.Zero || d < 50f || d > 250f) return false;

            Model model = new Model(RandoMath.RandomElement(Cars(rival)).modelHash);
            if (!model.IsInCdImage || !model.Request(1500)) return false;
            Vehicle car = World.CreateVehicle(model, spot, heading);
            model.MarkAsNoLongerNeeded();
            if (car == null) return false;
            car.IsPersistent = true;
            car.Mods.PrimaryColor = rival.vehicleColor;
            car.PlaceOnGround();

            var chaser = new Chaser { car = car };
            AddFighter(chaser, VehicleSeat.Driver);
            if (chaser.peds.Count == 0) { car.Delete(); return false; }
            if (car.PassengerCapacity > 0) AddFighter(chaser, VehicleSeat.Passenger);
            car.IsEngineRunning = true;
            car.ForwardSpeed = 15f;

            Blip b = car.AddBlip();
            b.Color = BlipColor.Red;
            b.Scale = 0.8f;
            b.Name = rival.name;
            chasers.Add(chaser);
            chaseCars++;
            if (chaseCars == 1) GTA.UI.Screen.ShowSubtitle("Les ~r~" + rival.name + "~s~ te poursuivent !", 4000);
            return true;
        }

        private static void AddFighter(Chaser chaser, VehicleSeat seat)
        {
            Ped ped = EmpireWorld.SpawnCrew(rival, chaser.car, seat);
            if (ped == null) return;
            // own group: EmpireCalm keeps resetting the gangs' groups to neutral
            RelationshipGroup group = World.AddRelationshipGroup("EMPIRE_GOFAST_RIVALS");
            group.SetRelationshipBetweenGroups(Game.Player.Character.RelationshipGroup, Relationship.Hate, true);
            ped.RelationshipGroup = group;
            ped.Task.FightAgainst(Game.Player.Character);
            chaser.peds.Add(ped);
        }

        private static void TickChasers(Ped player)
        {
            for (int i = chasers.Count - 1; i >= 0; i--)
            {
                Chaser c = chasers[i];
                var alive = c.peds.FindAll(p => p != null && p.Exists() && p.IsAlive);
                bool lost = alive.TrueForAll(p => p.Position.DistanceTo2D(player.Position) > CHASER_LOST_DISTANCE);
                if (alive.Count == 0 || lost)
                {
                    Release(c);
                    chasers.RemoveAt(i);
                    continue;
                }
                foreach (Ped p in alive) if (!p.IsInCombat) p.Task.FightAgainst(player);
            }
        }

        /// <summary>gives the car and its men back to the game, which removes them when out of sight</summary>
        private static void Release(Chaser c)
        {
            foreach (Ped p in c.peds) if (p != null && p.Exists()) p.MarkAsNoLongerNeeded();
            if (c.car == null || !c.car.Exists()) return;
            if (c.car.AttachedBlip != null) c.car.AttachedBlip.Delete();
            c.car.MarkAsNoLongerNeeded();
        }

        #endregion

        #region police

        private static void TickPolice(int now, Ped player, bool driving)
        {
            for (int i = police.Count - 1; i >= 0; i--)
            {
                if (police[i].car != null && police[i].car.Exists() && police[i].car.Position.DistanceTo2D(player.Position) < POLICE_LOST_DISTANCE) continue;
                Release(police[i]);
                police.RemoveAt(i);
            }
            if (!driving) return;

            if (Game.Player.WantedLevel == 0)
            {
                if (now >= nextPatrol) nextPatrol = now + (SpawnPatrol() ? PATROL_GAP_MS : 5000);
                if (SeenByPolice(player))
                {
                    Game.Player.WantedLevel = 2;
                    nextRoadblock = now + ROADBLOCK_GAP_MS / 2;
                    GTA.UI.Screen.ShowSubtitle("La ~b~police~s~ t'a repéré !", 4000);
                }
            }
            else if (now >= nextRoadblock)
            {
                nextRoadblock = now + (SpawnRoadblock() ? ROADBLOCK_GAP_MS : 3000);
            }
        }

        private static bool SeenByPolice(Ped player)
        {
            foreach (Ped p in World.GetNearbyPeds(player, SPOTTED_DISTANCE))
            {
                int type = Function.Call<int>(Hash.GET_PED_TYPE, p);
                if (type != 6 && type != 27) continue; // cop, swat
                if (p.IsAlive && Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, p, ride, 17)) return true;
            }
            return false;
        }

        /// <summary>a police car cruising ahead, so there is always someone to watch out for</summary>
        private static bool SpawnPatrol()
        {
            float heading;
            Vector3 spot = RoadAhead(out heading);
            if (spot == Vector3.Zero) return false;
            Chaser patrol = SpawnPoliceCar(spot, heading);
            if (patrol == null) return false;
            patrol.peds[0].Task.CruiseWithVehicle(patrol.car, 15f, DrivingStyle.Normal);
            return true;
        }

        /// <summary>two police cars across the road ahead</summary>
        private static bool SpawnRoadblock()
        {
            float heading;
            Vector3 spot = RoadAhead(out heading);
            if (spot == Vector3.Zero) return false;

            double rad = heading * System.Math.PI / 180;
            Vector3 side = new Vector3((float)System.Math.Cos(rad), (float)System.Math.Sin(rad), 0);
            bool placed = false;
            foreach (float offset in new[] { -3f, 3f })
            {
                Chaser block = SpawnPoliceCar(spot + side * offset, heading + 90f);
                if (block == null) continue;
                placed = true;
                block.car.IsSirenActive = true;
                block.peds[0].Task.FightAgainst(Game.Player.Character);
            }
            return placed;
        }

        private static Vector3 RoadAhead(out float heading)
        {
            Vector3 spot = SpawnManager.GenerateSpawnPosWithHeading(ride.Position + ride.ForwardVector * ROADBLOCK_AHEAD, out heading);
            float d = spot.DistanceTo(ride.Position);
            return spot != Vector3.Zero && d > 130f && d < 350f ? spot : Vector3.Zero;
        }

        private static Chaser SpawnPoliceCar(Vector3 spot, float heading)
        {
            Model carModel = new Model(VehicleHash.Police3), copModel = new Model(PedHash.Cop01SMY);
            if (!carModel.Request(1500) || !copModel.Request(1500)) return null;
            Vehicle car = World.CreateVehicle(carModel, spot, heading);
            carModel.MarkAsNoLongerNeeded();
            if (car == null) return null;
            car.IsPersistent = true;
            car.PlaceOnGround();
            Ped cop = car.CreatePedOnSeat(VehicleSeat.Driver, copModel);
            copModel.MarkAsNoLongerNeeded();
            if (cop == null) { car.Delete(); return null; }
            cop.IsPersistent = true;
            Function.Call(Hash.SET_PED_AS_COP, cop, true);
            cop.Weapons.Give(WeaponHash.Pistol, 200, false, true);
            car.IsEngineRunning = true;

            var unit = new Chaser { car = car };
            unit.peds.Add(cop);
            police.Add(unit);
            return unit;
        }

        #endregion

        #region end

        private static float RideCondition()
        {
            return System.Math.Max(0.5f, System.Math.Min(1f, ride.BodyHealth / 1000f));
        }

        private static void Succeed()
        {
            int pay = (int)(reward * RideCondition());
            string where = destName;
            Vehicle delivered = ride;
            Game.Player.Character.Task.LeaveVehicle();
            Cleanup();
            if (delivered.Exists()) delivered.LockStatus = VehicleLockStatus.CannotEnter;

            EmpireMoney.AddDirty(pay, show: false);
            EmpireCore.Data.missionsDone++;
            EmpireCore.Data.AddJournal("Go fast réussi à " + where + " (+$" + pay + " sale).");
            EmpireCore.Data.Save();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Mission_Pass_Notify", "DLC_HEISTS_GENERAL_FRONTEND_SOUNDS", false);
            EmpireMissions.ShowShard("GO FAST RÉUSSI", "prime ~o~$" + pay + " (argent sale)");
        }

        private static void Fail(string why)
        {
            string where = destName;
            Cleanup();
            EmpireCore.Data.AddJournal("Go fast raté vers " + where + " (" + why + ").");
            EmpireCore.RequestSave();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "ScreenFlash", "MissionFailedSounds", false);
            EmpireMissions.ShowShard("GO FAST RATÉ", why);
        }

        public static void Abandon()
        {
            if (Active) Fail("Go fast abandonné.");
        }

        /// <summary>removes the blips and gives every vehicle and ped back to the game (also called when the script stops)</summary>
        public static void Cleanup()
        {
            if (!Active) return;
            Active = false;
            readyAt = Game.GameTime + COOLDOWN_MS;
            if (rideBlip != null && rideBlip.Exists()) rideBlip.Delete();
            if (destBlip != null && destBlip.Exists()) destBlip.Delete();
            rideBlip = destBlip = null;
            foreach (Chaser c in chasers) Release(c);
            chasers.Clear();
            foreach (Chaser c in police) Release(c);
            police.Clear();
            if (ride != null && ride.Exists()) ride.MarkAsNoLongerNeeded();
            ride = null;
        }

        #endregion

        private static void DrawHud(int now, bool driving)
        {
            if (hud == null)
            {
                hud = new TextElement("", new Point((int)GTA.UI.Screen.Width / 2, 18), 0.42f, Color.FromArgb(255, 240, 200, 60)) { Alignment = Alignment.Center, Outline = true };
            }
            int left = System.Math.Max(0, (deadline - now) / 1000);
            hud.Caption = string.Format("GO FAST · {0} · voiture {1} % · {2}:{3:00}",
                driving ? destName : loaded ? "remonte dans la voiture" : "monte dans la voiture",
                (int)(System.Math.Max(0f, ride.BodyHealth) / 10f), left / 60, left % 60);
            hud.Draw();
        }
    }
}
