using GTA.Math;
using GTA.Native;
using GTA.UI;
using System.Collections.Generic;
using System.Drawing;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — delivery mission, started from the Empire app.
    /// Get in the loaded van, drive it to the buyer while a rival gang gives chase. The more damaged the van, the lower the pay.
    /// </summary>
    public static class EmpireDelivery
    {
        private const int TIME_MS = 10 * 60 * 1000;
        private const int COOLDOWN_MS = 5 * 60 * 1000;
        private const int FIRST_CHASE_MS = 20000, CHASE_GAP_MS = 60000;
        private const int MAX_CHASE_CARS = 3;
        private const float MIN_TRIP = 1200f, MAX_TRIP = 2800f, ARRIVAL_DISTANCE = 8f;
        private const float CHASER_LOST_DISTANCE = 350f;
        private const int BASE_REWARD = 3000;

        private class Chaser
        {
            public Vehicle car;
            public List<Ped> peds = new List<Ped>();
        }

        private static Vehicle van;
        private static Blip vanBlip, destBlip;
        private static Vector3 dest;
        private static string destName;
        private static Gang rival;
        private static int reward, deadline, nextChase, chaseCars, nextThink, readyAt;
        private static bool loaded; // Franklin got in the van at least once
        private static readonly List<Chaser> chasers = new List<Chaser>();
        private static TextElement hud;

        public static bool Active { get; private set; }

        #region start

        public static void Start()
        {
            int now = Game.GameTime;
            string why = null;
            if (Active || EmpireMissions.Active) why = "Termine d'abord la mission en cours.";
            else if (!EmpireCore.PlayerIsBoss) why = "Seul ~g~Franklin~s~ peut faire une livraison.";
            else if (now < readyAt) why = "Pas de marchandise pour l'instant. Reviens dans " + ((readyAt - now) / 60000 + 1) + " min.";
            else if (HideoutVisit.current != null || EmpireDrugs.PoliceWaveActive) why = "Ce n'est pas le moment.";
            else if (!Prepare(now)) why = "Pas de livraison possible ici. Essaie depuis une rue de la ville.";

            if (why != null) { GTA.UI.Screen.ShowSubtitle(why, 4000); return; }

            Notification.Show(NotificationIcon.Lamar, "Lamar", "Livraison",
                "Le fourgon est chargé. Amène-le à ~y~" + destName + "~s~ sans trop l'abîmer. Les ~r~" + rival.name + "~s~ sont au courant, fais gaffe.");
            GTA.UI.Screen.ShowSubtitle("Monte dans le ~b~fourgon~s~.", 6000);
        }

        private static bool Prepare(int now)
        {
            Vector3 player = Game.Player.Character.Position;

            var rivals = GangManager.instance.gangData.gangs.FindAll(g => !g.isPlayerOwned && g.memberVariations.Count > 0 && Cars(g).Count > 0);
            if (rivals.Count == 0) return false;

            // the buyer waits on a street, in one of the squares of the map
            var squares = ZoneManager.instance.zoneData.zoneList.FindAll(z =>
            {
                float d = z.zoneBlipPosition.DistanceTo2D(player);
                return d > MIN_TRIP && d < MAX_TRIP;
            });
            TurfZone square = null;
            for (int i = 0; i < 10 && square == null && squares.Count > 0; i++)
            {
                TurfZone z = RandoMath.RandomElement(squares);
                Vector3 street = World.GetNextPositionOnStreet(z.zoneBlipPosition);
                if (street == Vector3.Zero || street.DistanceTo2D(z.zoneBlipPosition) > 150f) continue;
                square = z;
                dest = street;
            }
            if (square == null) return false;

            float heading;
            Vector3 spot = SpawnManager.GenerateSpawnPosWithHeading(player.Around(60f), out heading);
            if (spot == Vector3.Zero || spot.DistanceTo(player) > 250f) return false;

            Model model = new Model(VehicleHash.Speedo);
            if (!model.Request(2000)) return false;
            van = World.CreateVehicle(model, spot, heading);
            model.MarkAsNoLongerNeeded();
            if (van == null) return false;
            van.IsPersistent = true;
            van.PlaceOnGround();

            vanBlip = van.AddBlip();
            vanBlip.Color = BlipColor.Blue;
            vanBlip.IsShortRange = false;
            vanBlip.Name = "Fourgon à livrer";

            rival = RandoMath.RandomElement(rivals);
            destName = square.GetDisplayName();
            reward = BASE_REWARD + (int)dest.DistanceTo2D(player);
            deadline = now + TIME_MS;
            loaded = false;
            chaseCars = 0;
            nextThink = 0;
            Active = true;
            EmpireCore.Data.AddJournal("Livraison lancée vers " + destName + ".");
            EmpireCore.RequestSave();
            return true;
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

            if (!EmpireCore.PlayerIsBoss) { Fail("Franklin a lâché la livraison."); return; }
            if (player.IsDead || Function.Call<bool>(Hash.IS_PLAYER_BEING_ARRESTED, Game.Player, true)) { Fail("Franklin n'a pas pu finir la livraison."); return; }
            if (van == null || !van.Exists() || van.IsDead || van.EngineHealth <= 0) { Fail("Le fourgon est détruit."); return; }
            if (now > deadline) { Fail("Trop tard, l'acheteur est parti."); return; }

            bool driving = player.IsInVehicle(van);
            DrawHud(now, driving);

            if (driving && dest.DistanceTo2D(van.Position) < 60f)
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
                destBlip = World.CreateBlip(dest);
                destBlip.Color = BlipColor.Yellow;
                destBlip.Name = "Acheteur";
                destBlip.ShowRoute = true;
                GTA.UI.Screen.ShowSubtitle("Livre la marchandise à ~y~" + destName + "~s~.", 6000);
            }

            if (driving && van.Position.DistanceTo2D(dest) < ARRIVAL_DISTANCE && van.Speed < 2f) { Succeed(); return; }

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
            Vector3 spot = SpawnManager.GenerateSpawnPosWithHeading(van.Position - van.ForwardVector * 110f, out heading);
            float d = spot.DistanceTo(van.Position);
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
            RelationshipGroup group = World.AddRelationshipGroup("EMPIRE_DELIVERY_RIVALS");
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

        #region end

        private static float VanCondition()
        {
            return System.Math.Max(0.5f, System.Math.Min(1f, van.BodyHealth / 1000f));
        }

        private static void Succeed()
        {
            int pay = (int)(reward * VanCondition());
            string where = destName;
            Vehicle delivered = van;
            Game.Player.Character.Task.LeaveVehicle();
            Cleanup();
            if (delivered.Exists()) delivered.LockStatus = VehicleLockStatus.CannotEnter;

            EmpireMoney.AddDirty(pay, show: false);
            EmpireCore.Data.missionsDone++;
            EmpireCore.Data.AddJournal("Livraison réussie à " + where + " (+$" + pay + " sale).");
            EmpireCore.Data.Save();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Mission_Pass_Notify", "DLC_HEISTS_GENERAL_FRONTEND_SOUNDS", false);
            EmpireMissions.ShowShard("LIVRAISON RÉUSSIE", "prime ~o~$" + pay + " (argent sale)");
        }

        private static void Fail(string why)
        {
            string where = destName;
            Cleanup();
            EmpireCore.Data.AddJournal("Livraison ratée vers " + where + " (" + why + ").");
            EmpireCore.RequestSave();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "ScreenFlash", "MissionFailedSounds", false);
            EmpireMissions.ShowShard("LIVRAISON RATÉE", why);
        }

        public static void Abandon()
        {
            if (Active) Fail("Livraison abandonnée.");
        }

        /// <summary>removes the blips and gives every vehicle and ped back to the game (also called when the script stops)</summary>
        public static void Cleanup()
        {
            if (!Active) return;
            Active = false;
            readyAt = Game.GameTime + COOLDOWN_MS;
            if (vanBlip != null && vanBlip.Exists()) vanBlip.Delete();
            if (destBlip != null && destBlip.Exists()) destBlip.Delete();
            vanBlip = destBlip = null;
            foreach (Chaser c in chasers) Release(c);
            chasers.Clear();
            if (van != null && van.Exists()) van.MarkAsNoLongerNeeded();
            van = null;
        }

        #endregion

        private static void DrawHud(int now, bool driving)
        {
            if (hud == null)
            {
                hud = new TextElement("", new Point((int)GTA.UI.Screen.Width / 2, 18), 0.42f, Color.FromArgb(255, 240, 200, 60)) { Alignment = Alignment.Center, Outline = true };
            }
            int left = System.Math.Max(0, (deadline - now) / 1000);
            hud.Caption = string.Format("LIVRAISON · {0} · fourgon {1} % · {2}:{3:00}",
                driving ? destName : loaded ? "remonte dans le fourgon" : "monte dans le fourgon",
                (int)(System.Math.Max(0f, van.BodyHealth) / 10f), left / 60, left % 60);
            hud.Draw();
        }
    }
}
