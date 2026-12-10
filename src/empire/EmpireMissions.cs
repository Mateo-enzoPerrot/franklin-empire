using GTA.Math;
using GTA.Native;
using GTA.UI;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — raid missions offered by Lamar.
    ///  - one mission at a time; offers are spaced out (12-18 min) and held back during a battle or a police wave
    ///  - accepting reveals the target area, sets the GPS and sends 2-3 of Franklin's men with him
    ///  - checkpoints: if Franklin dies or gets arrested, he is put back at the last checkpoint in a car with his crew
    ///    (start point, then a closer one at 250 m from the target), up to 2 times
    ///  - a clear ending: "raid succeeded" or "mission failed" screen, the crew goes home, the GPS is cleared
    /// </summary>
    public static class EmpireMissions
    {
        public const int FIRST_OFFER_MS = 8 * 60 * 1000;
        public const int MIN_GAP_MS = 12 * 60 * 1000, MAX_GAP_MS = 18 * 60 * 1000;
        public const int OFFER_VALID_MS = 3 * 60 * 1000;
        public const int MISSION_TIME_MS = 15 * 60 * 1000;
        public const int MAX_RETRIES = 2;

        public class Mission
        {
            public HideoutDef target;
            public Gang gang;
            public int reward;
            public int offerExpires, deadline;
            public bool active;
            public int lootedAtStart;
            public Vector3 checkpoint;
            public float checkpointHeading;
            public int vehicleModel;
            public bool closeCheckpoint;
            public int retries;
            public List<Ped> crew = new List<Ped>();
        }

        public static Mission Current { get; private set; }
        public static bool Active { get { return Current != null && Current.active; } }

        private static int nextOffer = -1, nextCheck = 0;
        private static bool waitingRespawn;
        private static TextElement hud;

        // end-of-mission screen
        private static Scaleform shard;
        private static int shardUntil;

        public static void Tick(int now)
        {
            DrawShard(now);
            if (!EmpireCore.EmpireActive || HideoutManager.instance == null) return;
            if (nextOffer < 0) nextOffer = now + FIRST_OFFER_MS;

            if (Current == null)
            {
                if (now >= nextOffer && EmpireCore.PlayerIsBoss && HideoutVisit.current == null)
                {
                    // never while Franklin is busy with a battle or the police
                    bool busy = GangWarManager.instance.GetAllCurrentWarsInvolvingGang(GangManager.instance.PlayerGang).Count > 0 || EmpireDrugs.PoliceWaveActive || EmpireDelivery.Active;
                    if (busy) { nextOffer = now + 60000; return; }
                    nextOffer = now + RandoMath.CachedRandom.Next(MIN_GAP_MS, MAX_GAP_MS);
                    Offer(now);
                }
                return;
            }

            if (!Current.active)
            {
                if (now > Current.offerExpires) Current = null; // not taken
                return;
            }

            TickDeathAndRespawn(now);
            if (Current == null || waitingRespawn) return;

            DrawHud(now);
            if (now < nextCheck) return;
            nextCheck = now + 2000;

            // closer checkpoint on the way in
            if (!Current.closeCheckpoint && Game.Player.Character.Position.DistanceTo2D(Current.target.position) < 250f)
            {
                Current.closeCheckpoint = true;
                SetCheckpointHere();
                GTA.UI.Screen.ShowSubtitle("Point de passage enregistré.", 2000);
            }

            if (IsDone(Current)) { Succeed(); return; }
            if (now > Current.deadline) Fail("Trop tard, ils ont déménagé.");
        }

        #region offer / accept

        private static void Offer(int now)
        {
            Vector3 player = Game.Player.Character.Position;
            var candidates = new List<HideoutDef>();
            foreach (HideoutDef h in HideoutManager.instance.Map.hideouts)
            {
                Gang owner = HideoutManager.instance.GetOwner(h);
                if (owner == null || owner.isPlayerOwned || h.securityLevel <= 0) continue;
                float d = player.DistanceTo2D(h.position);
                if (d < 300f || d > 3500f) continue;
                HideoutState st = EmpireCore.Data.GetHideoutState(h.id);
                if (st != null && st.guardsBackAtTicks > DateTime.UtcNow.Ticks) continue;
                candidates.Add(h);
            }
            if (candidates.Count == 0) return;

            candidates.Sort((a, b) => a.position.DistanceTo2D(player).CompareTo(b.position.DistanceTo2D(player)));
            HideoutDef target = candidates[RandoMath.CachedRandom.Next(System.Math.Min(6, candidates.Count))];
            Gang gang = HideoutManager.instance.GetOwner(target);
            int reward = 2500 + 1500 * target.securityLevel + (EmpireLabs.IsLab(target) ? 2000 : 0);

            Current = new Mission { target = target, gang = gang, reward = reward, offerExpires = now + OFFER_VALID_MS };
            Notification.Show(NotificationIcon.Lamar, "Lamar", "J'ai un plan",
                "Descente sur ~y~" + target.building + "~s~ (" + gang.name + ", " + target.zoneName + "). Prime : ~o~$" + reward +
                " (sale)~s~. Appli Empire → ~b~Missions~s~ pour accepter (3 min).");
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Text_Arrive_Tone", "Phone_SoundSet_Default", false);
        }

        public static void Accept()
        {
            Mission m = Current;
            if (m == null || m.active) return;
            if (EmpireDelivery.Active) { GTA.UI.Screen.ShowSubtitle("Termine d'abord ta livraison.", 4000); return; }
            int now = Game.GameTime;
            m.active = true;
            m.deadline = now + MISSION_TIME_MS;
            HideoutState st = EmpireCore.Data.GetHideoutState(m.target.id);
            m.lootedAtStart = st != null ? st.timesLooted : 0;

            Ped p = Game.Player.Character;
            m.vehicleModel = p.IsInVehicle() ? p.CurrentVehicle.Model.Hash : 0;
            SetCheckpointHere();

            HideoutManager.instance.Discover(m.target, DiscoverySource.npcIntel, notify: false);
            World.WaypointPosition = HideoutManager.instance.GpsTarget(m.target);
            int came = SpawnCrew(m, null);

            GTA.UI.Screen.ShowSubtitle("Mission acceptée : descente sur ~y~" + m.target.building + "~s~. GPS vers la zone" + (came > 0 ? ", " + came + " hommes avec toi." : "."), 6000);
            EmpireCore.Data.AddJournal("Mission : descente sur " + m.target.building + " (" + m.gang.name + ").");
            EmpireCore.RequestSave();
        }

        public static void Decline()
        {
            if (Current != null && !Current.active) Current = null;
        }

        public static void Abandon()
        {
            if (Active) Fail("Mission abandonnée.");
        }

        private static void SetCheckpointHere()
        {
            Ped p = Game.Player.Character;
            Vector3 road = World.GetNextPositionOnStreet(p.Position);
            Current.checkpoint = road != Vector3.Zero && road.DistanceTo(p.Position) < 80f ? road : p.Position;
            Current.checkpointHeading = p.Heading;
            if (p.IsInVehicle()) Current.vehicleModel = p.CurrentVehicle.Model.Hash;
        }

        /// <summary>2 or 3 of Franklin's men join him (inside the car if one is given)</summary>
        private static int SpawnCrew(Mission m, Vehicle car)
        {
            foreach (Ped old in m.crew) if (old != null && old.Exists() && old.IsAlive) return m.crew.FindAll(x => x != null && x.Exists() && x.IsAlive).Count;
            m.crew.Clear();

            Gang pg = GangManager.instance.PlayerGang;
            int wanted = EmpireArmy.Current(pg) >= 40 ? 3 : 2;
            int playerGroup = Function.Call<int>(Hash.GET_PLAYER_GROUP, Game.Player);
            for (int i = 0; i < wanted; i++)
            {
                Vector3 spot;
                if (!World.GetSafePositionForPed(Game.Player.Character.Position + new Vector3(3f + i, 2f, 1f), out spot, GetSafePositionFlags.NotInterior)) spot = Game.Player.Character.Position + new Vector3(2f + i, 0, 0);
                SpawnedGangMember member = SpawnManager.instance.SpawnGangMember(pg, spot, null, true);
                if (member == null) continue;
                Function.Call(Hash.SET_PED_AS_GROUP_MEMBER, member.watchedPed, playerGroup);
                if (car != null && car.IsSeatFree(VehicleSeat.Any)) member.watchedPed.SetIntoVehicle(car, VehicleSeat.Any);
                m.crew.Add(member.watchedPed);
            }
            return m.crew.Count;
        }

        #endregion

        #region death / arrest: back at the checkpoint

        private static void TickDeathAndRespawn(int now)
        {
            Ped p = Game.Player.Character;
            bool down = p.IsDead || Function.Call<bool>(Hash.IS_PLAYER_BEING_ARRESTED, Game.Player, true);
            if (down)
            {
                if (!waitingRespawn)
                {
                    waitingRespawn = true;
                    Current.deadline += 90000; // the time lost at the hospital doesn't count
                }
                return;
            }
            if (!waitingRespawn) return;
            if (Game.IsLoading || !GTA.UI.Screen.IsFadedIn || !p.IsAlive) return;

            waitingRespawn = false;
            Current.retries++;
            if (Current.retries > MAX_RETRIES)
            {
                Fail("Trop de pertes, Lamar annule le plan.");
                return;
            }
            Respawn();
        }

        private static void Respawn()
        {
            Mission m = Current;
            Ped p = Game.Player.Character;
            GTA.UI.Screen.FadeOut(500);
            Script.Wait(600);

            Function.Call(Hash.REQUEST_COLLISION_AT_COORD, m.checkpoint.X, m.checkpoint.Y, m.checkpoint.Z);
            p.PositionNoOffset = m.checkpoint + new Vector3(0, 0, 1f);
            p.Heading = m.checkpointHeading;
            Script.Wait(800);

            // a car to get back in: the one Franklin had, otherwise one of the gang's
            int hash = m.vehicleModel;
            if (hash == 0)
            {
                var cars = GangManager.instance.PlayerGang.carVariations.FindAll(c => c.knownVehicleType == VehicleType.car);
                hash = cars.Count > 0 ? RandoMath.RandomElement(cars).modelHash : Game.GenerateHash("buffalo");
            }
            Vehicle car = null;
            Model model = new Model(hash);
            if (model.IsInCdImage && model.Request(2000))
            {
                car = World.CreateVehicle(model, m.checkpoint + new Vector3(0, 0, 1f), m.checkpointHeading);
                model.MarkAsNoLongerNeeded();
                if (car != null)
                {
                    car.PlaceOnGround();
                    p.SetIntoVehicle(car, VehicleSeat.Driver);
                    car.MarkAsNoLongerNeeded();
                }
            }

            m.crew.RemoveAll(c => c == null || !c.Exists() || c.IsDead);
            foreach (Ped c in m.crew) { if (car != null && car.IsSeatFree(VehicleSeat.Any)) c.SetIntoVehicle(car, VehicleSeat.Any); }
            SpawnCrew(m, car);

            m.deadline = System.Math.Max(m.deadline, Game.GameTime + 6 * 60 * 1000);
            World.WaypointPosition = HideoutManager.instance.GpsTarget(m.target);
            GTA.UI.Screen.FadeIn(800);
            GTA.UI.Screen.ShowSubtitle("Reprise de la mission (essai " + m.retries + "/" + MAX_RETRIES + ").", 4000);
        }

        #endregion

        #region end

        private static bool IsDone(Mission m)
        {
            Gang owner = HideoutManager.instance.GetOwner(m.target);
            if (owner != null && owner.isPlayerOwned) return true;           // lab taken
            HideoutState st = EmpireCore.Data.GetHideoutState(m.target.id);
            if (st == null) return false;
            if (st.guardsBackAtTicks > DateTime.UtcNow.Ticks) return true;   // guards down
            return st.timesLooted >= m.lootedAtStart + 3;                     // place emptied
        }

        private static void Succeed()
        {
            Mission m = Current;
            EndCommon();
            EmpireMoney.AddDirty(m.reward, show: false);
            EmpireCore.Data.missionsDone++;
            EmpireCore.Data.AddJournal("Mission réussie : " + m.target.building + " (+$" + m.reward + " sale).");
            EmpireCore.Data.Save();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Mission_Pass_Notify", "DLC_HEISTS_GENERAL_FRONTEND_SOUNDS", false);
            ShowShard("DESCENTE RÉUSSIE", m.target.building + " · prime ~o~$" + m.reward + " (argent sale)");
            EmpireWorld.Rumour("Les ~r~" + m.gang.name + "~s~ se sont fait retourner " + m.target.building + ".", notify: false);
        }

        private static void Fail(string why)
        {
            Mission m = Current;
            if (m == null) return;
            EndCommon();
            EmpireCore.Data.AddJournal("Mission ratée : " + m.target.building + " (" + why + ").");
            EmpireCore.RequestSave();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "ScreenFlash", "MissionFailedSounds", false);
            ShowShard("MISSION RATÉE", why);
        }

        /// <summary>the crew goes home, the GPS is cleared, the mission is over</summary>
        private static void EndCommon()
        {
            Mission m = Current;
            Current = null;
            waitingRespawn = false;
            nextOffer = Game.GameTime + RandoMath.CachedRandom.Next(MIN_GAP_MS, MAX_GAP_MS);
            Function.Call(Hash.SET_WAYPOINT_OFF);
            if (m == null) return;
            foreach (Ped c in m.crew)
            {
                if (c == null || !c.Exists() || c.IsDead) continue;
                Function.Call(Hash.REMOVE_PED_FROM_GROUP, c);
                c.Task.WanderAround();
            }
            m.crew.Clear();
        }

        internal static void ShowShard(string title, string text)
        {
            shard = new Scaleform("MP_BIG_MESSAGE_FREEMODE");
            shard.CallFunction("SHOW_SHARD_WASTED_MP_MESSAGE", title, text, 5);
            shardUntil = Game.GameTime + 6000;
        }

        private static void DrawShard(int now)
        {
            if (shard == null) return;
            if (now > shardUntil) { shard.Dispose(); shard = null; return; }
            if (shard.IsLoaded) shard.Render2D();
        }

        #endregion

        private static void DrawHud(int now)
        {
            if (hud == null)
            {
                hud = new TextElement("", new Point((int)GTA.UI.Screen.Width / 2, 18), 0.42f, Color.FromArgb(255, 240, 200, 60)) { Alignment = Alignment.Center, Outline = true };
            }
            int left = System.Math.Max(0, (Current.deadline - now) / 1000);
            hud.Caption = string.Format("MISSION · {0} — élimine les gardes, vide les lieux{1} · {2}:{3:00}",
                Current.target.building, EmpireLabs.IsLab(Current.target) ? " ou prends le labo" : "", left / 60, left % 60);
            hud.Draw();
        }
    }
}
