using GTA.Math;
using GTA.Native;
using GTA.UI;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — a living city. Every few minutes something happens between the rival gangs:
    ///  - a shootout at the border of two gangs (a real war between them, visible on the map)
    ///  - a delivery: a gang car drives drugs and cash between two of its squares; Franklin can intercept it
    ///  - a police raid on a gang (loses men, money and a level on a square)
    ///  - a recruiting drive (a gang gains men)
    /// Lamar passes the word ("Dans la rue"); the latest rumours are kept in the app.
    /// </summary>
    public static class EmpireWorld
    {
        public const int FIRST_EVENT_MS = 3 * 60 * 1000;
        public const int MIN_INTERVAL_MS = 4 * 60 * 1000, MAX_INTERVAL_MS = 7 * 60 * 1000;
        public const int CONVOY_TIMEOUT_MS = 5 * 60 * 1000;

        private static int nextEvent = -1;

        #region rumours

        public static void Rumour(string text, bool notify = true, string title = "Dans la rue")
        {
            EmpireCore.Data.rumours.Add(DateTime.Now.ToString("HH:mm") + " · " + text);
            while (EmpireCore.Data.rumours.Count > 15) EmpireCore.Data.rumours.RemoveAt(0);
            EmpireCore.RequestSave();
            if (notify && EmpireCore.PlayerIsBoss)
                Notification.Show(NotificationIcon.Lamar, "Lamar", title, text);
        }

        private class EventMark { public Blip icon, area; public int until; }
        private static readonly List<EventMark> marks = new List<EventMark>();

        /// <summary>a temporary marker on the map (icon + coloured area) so every event can be found and watched</summary>
        public static void MarkEvent(Vector3 pos, string name, int blipColour, BlipSprite sprite, float radius, int durationMs)
        {
            var m = new EventMark { until = Game.GameTime + durationMs };
            m.icon = World.CreateBlip(pos);
            m.icon.Sprite = sprite;
            Function.Call(Hash.SET_BLIP_COLOUR, m.icon.Handle, blipColour);
            m.icon.IsShortRange = false;
            m.icon.IsFlashing = true;
            m.icon.Name = name;
            if (radius > 0)
            {
                m.area = World.CreateBlip(pos, radius);
                Function.Call(Hash.SET_BLIP_COLOUR, m.area.Handle, blipColour);
                m.area.Alpha = 90;
            }
            marks.Add(m);
        }

        private static void TickMarks(int now)
        {
            for (int i = marks.Count - 1; i >= 0; i--)
            {
                if (now < marks[i].until) continue;
                if (marks[i].icon != null && marks[i].icon.Exists()) marks[i].icon.Delete();
                if (marks[i].area != null && marks[i].area.Exists()) marks[i].area.Delete();
                marks.RemoveAt(i);
            }
        }

        #endregion

        public static void Tick(int now)
        {
            if (!EmpireCore.EmpireActive) return;
            if (nextEvent < 0) nextEvent = now + FIRST_EVENT_MS;

            TickConvoy(now);
            TickMarks(now);

            if (now < nextEvent) return;
            nextEvent = now + RandoMath.CachedRandom.Next(MIN_INTERVAL_MS, MAX_INTERVAL_MS);
            RunRandomEvent(now);
        }

        private static List<Gang> AiGangs()
        {
            return GangManager.instance.GetAllAiGangs().FindAll(g => ZoneManager.instance.GetZonesControlledByGang(g.name).Count > 0);
        }

        private static void RunRandomEvent(int now)
        {
            int roll = RandoMath.CachedRandom.Next(100);
            bool done = false;
            if (roll < 35) done = TryBorderShootout();
            else if (roll < 60) done = TryDelivery(now);
            else if (roll < 75) done = TryRivalDealers();
            else if (roll < 88) done = TryPoliceRaid();
            else done = TryRecruiting();

            // if the chosen event was not possible right now, fall back to the simplest ones
            if (!done) done = TryBorderShootout();
            if (!done) TryRecruiting();
        }

        #region shootouts between gangs

        private static bool TryBorderShootout()
        {
            if (!EmpireGrid.Active) return false;
            Vector3 player = Game.Player.Character.Position;
            var pairs = new List<KeyValuePair<Gang, GridTurfZone>>();

            foreach (Gang a in AiGangs())
            {
                if (EmpireArmy.Current(a) < EmpireArmy.MIN_TO_ATTACK || GangWarManager.instance.IsGangFightingAWar(a)) continue;
                foreach (TurfZone z in ZoneManager.instance.GetZonesControlledByGang(a.name))
                {
                    var cell = z as GridTurfZone;
                    if (cell == null) continue;
                    foreach (GridTurfZone n in EmpireGrid.Neighbours(cell))
                    {
                        Gang b = GangManager.instance.GetGangByName(n.ownerGangName);
                        if (b == null || b == a || b.isPlayerOwned || n.IsBeingContested()) continue;
                        pairs.Add(new KeyValuePair<Gang, GridTurfZone>(a, n));
                    }
                }
            }
            if (pairs.Count == 0) return false;

            // half the time, pick the border fight closest to Franklin so he can see the city move
            KeyValuePair<Gang, GridTurfZone> pick;
            if (RandoMath.RandomBool())
            {
                pairs.Sort((x, y) => x.Value.zoneBlipPosition.DistanceTo2D(player).CompareTo(y.Value.zoneBlipPosition.DistanceTo2D(player)));
                pick = pairs[0];
            }
            else pick = RandoMath.RandomElement(pairs);

            Gang attacker = pick.Key;
            GridTurfZone target = pick.Value;
            Gang defender = GangManager.instance.GetGangByName(target.ownerGangName);
            if (!GangWarManager.instance.TryStartWar(attacker, target, GangWarManager.AttackStrength.light)) return false;

            GangWar war = GangWarManager.instance.GetWarOccurringOnZone(target);
            if (war != null) war.MakeBlipVisible();
            Rumour("Ça tire à ~y~" + target.zoneName + "~s~ : les ~r~" + attacker.name + "~s~ attaquent les ~r~" + defender.name + "~s~.", title: "Fusillade");
            return true;
        }

        #endregion

        #region rival dealers

        private static bool TryRivalDealers()
        {
            var gangs = AiGangs();
            if (gangs.Count == 0) return false;
            // gangs bordering Franklin's turf first
            Gang pg = GangManager.instance.PlayerGang;
            var neighbours = gangs.FindAll(g => ZoneManager.instance.GetZonesControlledByGang(pg.name).Exists(z =>
                z is GridTurfZone && EmpireGrid.Neighbours((GridTurfZone)z).Exists(n => n.ownerGangName == g.name)));
            return EmpireDrugs.StartAiOp(RandoMath.RandomElement(neighbours.Count > 0 ? neighbours : gangs));
        }

        #endregion

        #region police raid / recruiting

        private static bool TryPoliceRaid()
        {
            var gangs = AiGangs();
            if (gangs.Count == 0) return false;
            Gang g = RandoMath.RandomElement(gangs);
            TurfZone z = RandoMath.RandomElement(ZoneManager.instance.GetZonesControlledByGang(g.name));

            int lost = System.Math.Max(1, EmpireArmy.Current(g) * 15 / 100);
            EmpireArmy.RegisterCasualties(g, lost);
            g.AddMoney(-(int)(g.moneyAvailable * 0.1f));
            if (z.value > 0) z.ChangeValue(z.value - 1);
            ZoneManager.instance.SaveZoneData(false);
            GangManager.instance.SaveGangData(false);
            MarkEvent(z.zoneBlipPosition, "Descente de police chez les " + g.name, 3 /* blue */, BlipSprite.PoliceStation, 140f, 3 * 60 * 1000);
            Rumour("Descente de police chez les ~r~" + g.name + "~s~ à ~y~" + z.zoneName + "~s~ : " + lost + " arrêtés. Les flics sont encore sur place.", title: "Descente de police");
            return true;
        }

        private static bool TryRecruiting()
        {
            var gangs = AiGangs();
            if (gangs.Count == 0) return false;
            Gang g = RandoMath.RandomElement(gangs);
            int max = EmpireArmy.Max(g), cur = EmpireArmy.Current(g);
            if (cur >= max) return false;
            int gained = System.Math.Min(max - cur, System.Math.Max(2, max / 5));
            EmpireArmy.Recruit(g, gained);
            TurfZone where = RandoMath.RandomElement(ZoneManager.instance.GetZonesControlledByGang(g.name));
            MarkEvent(where.zoneBlipPosition, "Recrutement des " + g.name, g.blipColor, BlipSprite.Friend, 0f, 2 * 60 * 1000);
            Rumour("Les ~r~" + g.name + "~s~ recrutent à " + where.zoneName + " : " + gained + " nouveaux.", title: "Recrutement");
            return true;
        }

        #endregion

        #region deliveries

        private class Convoy
        {
            public Gang gang;
            public Vehicle vehicle;
            public List<Ped> crew = new List<Ped>();
            public Vector3 destination;
            public string destName;
            public int endTime;
            public bool intercepted, looted;
            public Vector3 lootPos;
            public Blip lootBlip;
        }

        private static Convoy convoy;

        private static bool TryDelivery(int now)
        {
            if (convoy != null || !EmpireCore.PlayerIsBoss || EmpireMissions.Active || EmpireDelivery.Active) return false;
            Vector3 player = Game.Player.Character.Position;

            // a gang with two squares far enough apart, starting not too far from Franklin (so it can be intercepted)
            var options = new List<Tuple<Gang, TurfZone, TurfZone>>();
            foreach (Gang g in AiGangs())
            {
                if (g.carVariations.Count == 0 || g.memberVariations.Count == 0) continue;
                var zones = ZoneManager.instance.GetZonesControlledByGang(g.name);
                foreach (TurfZone from in zones)
                {
                    float d = from.zoneBlipPosition.DistanceTo2D(player);
                    if (d < 250f || d > 900f) continue;
                    foreach (TurfZone to in zones)
                    {
                        float trip = to.zoneBlipPosition.DistanceTo2D(from.zoneBlipPosition);
                        if (trip > 500f && trip < 2000f) options.Add(Tuple.Create(g, from, to));
                    }
                }
            }
            if (options.Count == 0) return false;
            var pick = RandoMath.RandomElement(options);
            Gang gang = pick.Item1;

            Vector3 start = World.GetNextPositionOnStreet(pick.Item2.zoneBlipPosition);
            Vector3 dest = World.GetNextPositionOnStreet(pick.Item3.zoneBlipPosition);
            if (start == Vector3.Zero || dest == Vector3.Zero) return false;

            // a car with at least 2 seats
            var cars = gang.carVariations.FindAll(c => c.knownMaxPassengers != 0 && c.knownVehicleType != VehicleType.heli && c.knownVehicleType != VehicleType.plane && c.knownVehicleType != VehicleType.bike);
            if (cars.Count == 0) cars = gang.carVariations;
            Model carModel = new Model(RandoMath.RandomElement(cars).modelHash);
            if (!carModel.IsInCdImage || !carModel.Request(1500)) return false;

            Vehicle v = World.CreateVehicle(carModel, start);
            carModel.MarkAsNoLongerNeeded();
            if (v == null) return false;
            v.IsPersistent = true;
            v.Mods.PrimaryColor = gang.vehicleColor;
            v.PlaceOnGround();

            var c2 = new Convoy { gang = gang, vehicle = v, destination = dest, destName = pick.Item3.zoneName, endTime = now + CONVOY_TIMEOUT_MS };
            Ped driver = SpawnCrew(gang, v, VehicleSeat.Driver);
            if (driver == null) { v.Delete(); return false; }
            c2.crew.Add(driver);
            if (v.PassengerCapacity > 0)
            {
                Ped p = SpawnCrew(gang, v, VehicleSeat.Passenger);
                if (p != null) c2.crew.Add(p);
            }

            driver.Task.DriveTo(v, dest, 15f, 18f, DrivingStyle.Normal);

            Blip b = v.AddBlip();
            Function.Call(Hash.SET_BLIP_COLOUR, b.Handle, gang.blipColor);
            b.IsShortRange = false;
            b.Name = "Livraison des " + gang.name;

            convoy = c2;
            Rumour("Une livraison des ~r~" + gang.name + "~s~ part vers " + pick.Item3.zoneName + ". Intercepte-la pour la cargaison !", title: "Livraison");
            return true;
        }

        internal static Ped SpawnCrew(Gang g, Vehicle v, VehicleSeat seat)
        {
            PotentialGangMember variation = RandoMath.RandomElement(g.memberVariations);
            Model m = new Model(variation.modelHash);
            if (!m.IsInCdImage || !m.Request(1500)) return null;
            Ped ped = v.CreatePedOnSeat(seat, m);
            m.MarkAsNoLongerNeeded();
            if (ped == null) return null;
            variation.SetPedAppearance(ped);
            ped.IsPersistent = true;
            ped.RelationshipGroup = g.relGroup;
            var guns = g.gangWeaponHashes.FindAll(w => w != WeaponHash.Unarmed);
            ped.Weapons.Give(guns.Count > 0 ? RandoMath.RandomElement(guns) : WeaponHash.Pistol, 300, false, true);
            EmpireWar.SetupFighter(ped);
            return ped;
        }

        private static void TickConvoy(int now)
        {
            if (convoy == null) return;
            Convoy c = convoy;
            Ped player = Game.Player.Character;

            if (!c.intercepted)
            {
                bool vehicleGone = c.vehicle == null || !c.vehicle.Exists();
                bool wrecked = !vehicleGone && (c.vehicle.IsDead || c.vehicle.EngineHealth <= 0);
                bool crewDown = c.crew.TrueForAll(p => p == null || !p.Exists() || p.IsDead || !p.IsInVehicle(c.vehicle));

                if (!vehicleGone && !wrecked && c.vehicle.Position.DistanceTo2D(c.destination) < 40f && !crewDown)
                {
                    int profit = RandoMath.CachedRandom.Next(1500, 4000);
                    c.gang.AddMoney(profit);
                    GangManager.instance.SaveGangData(false);
                    Rumour("La livraison des ~r~" + c.gang.name + "~s~ est arrivée à " + c.destName + ".", notify: false);
                    EndConvoy(release: true);
                    return;
                }

                if (wrecked || crewDown)
                {
                    c.intercepted = true;
                    c.lootPos = vehicleGone ? player.Position : c.vehicle.Position;
                    if (c.vehicle != null && c.vehicle.Exists() && c.vehicle.AttachedBlip != null) c.vehicle.AttachedBlip.Delete();
                    c.lootBlip = World.CreateBlip(c.lootPos);
                    c.lootBlip.Sprite = BlipSprite.CrateDrop;
                    c.lootBlip.Color = BlipColor.Yellow;
                    c.lootBlip.Name = "Cargaison des " + c.gang.name;
                    int dead = c.crew.FindAll(p => p != null && p.Exists() && p.IsDead).Count;
                    EmpireArmy.RegisterCasualties(c.gang, dead);
                    c.endTime = now + 3 * 60 * 1000; // 3 minutes to grab it
                    GTA.UI.Screen.ShowSubtitle("Livraison interceptée ! Récupère la ~y~cargaison~s~.", 4000);
                    return;
                }

                if (now > c.endTime || vehicleGone)
                {
                    EndConvoy(release: true);
                }
                return;
            }

            // intercepted: the cargo waits next to the wreck
            if (now > c.endTime)
            {
                EndConvoy(release: true);
                return;
            }
            World.DrawMarker(MarkerType.UpsideDownCone, c.lootPos + new Vector3(0, 0, 1.5f), Vector3.Zero, Vector3.Zero,
                new Vector3(0.4f, 0.4f, 0.4f), Color.FromArgb(180, 240, 200, 60), true, true, false, null, null, false);
            if (player.Position.DistanceTo(c.lootPos) < 3.5f && !player.IsInVehicle())
            {
                GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT~ Récupérer la cargaison");
                if (Game.IsControlJustPressed(Control.Context)) LootConvoy(c);
            }
        }

        private static void LootConvoy(Convoy c)
        {
            if (c.looted) return;
            c.looted = true; // first, so it can never be taken twice

            var rnd = RandoMath.CachedRandom;
            int cash = System.Math.Min(rnd.Next(800, 3000), System.Math.Max(200, c.gang.moneyAvailable));
            c.gang.AddMoney(-cash);
            EmpireMoney.AddDirty(cash, show: false);

            string drug = "cannabis";
            foreach (Items.LootEntry e in Items.GetProfile(c.gang.name))
            {
                ItemDef d = Items.Get(e.itemId);
                if (d != null && d.category == ItemCategory.drogue) { drug = e.itemId; break; }
            }
            int qty = rnd.Next(3, 9);
            EmpireCore.Data.AddToBag(new ItemStack(drug, qty));
            EmpireCore.Data.AddJournal("Livraison des " + c.gang.name + " interceptée : $" + cash + " et " + Items.Get(drug).label + " x" + qty + ".");
            EmpireCore.Data.Save();
            GangManager.instance.SaveGangData(false);

            Game.Player.Character.Task.PlayAnimation("pickup_object", "pickup_low");
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PICK_UP", "HUD_FRONTEND_DEFAULT_SOUNDSET", false);
            Notification.Show("~g~Cargaison~s~ : ~o~$" + cash + " sale~s~, " + Items.Get(drug).label + " x" + qty);
            EndConvoy(release: true);
        }

        private static void EndConvoy(bool release)
        {
            Convoy c = convoy;
            convoy = null;
            if (c == null) return;
            if (c.lootBlip != null && c.lootBlip.Exists()) c.lootBlip.Delete();
            if (c.vehicle != null && c.vehicle.Exists())
            {
                if (c.vehicle.AttachedBlip != null) c.vehicle.AttachedBlip.Delete();
                c.vehicle.MarkAsNoLongerNeeded();
            }
            foreach (Ped p in c.crew)
            {
                if (p != null && p.Exists()) p.MarkAsNoLongerNeeded();
            }
        }

        /// <summary>called when the mod stops: nothing spawned for events stays behind</summary>
        public static void Abort()
        {
            EndConvoy(true);
            foreach (EventMark m in marks)
            {
                if (m.icon != null && m.icon.Exists()) m.icon.Delete();
                if (m.area != null && m.area.Exists()) m.area.Delete();
            }
            marks.Clear();
        }

        #endregion
    }
}
