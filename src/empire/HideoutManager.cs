using GTA.Math;
using GTA.Native;
using GTA.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — hideouts on the map and their progressive discovery.
    /// A hideout belongs to whoever owns its zone:
    ///  - Franklin's zone: always visible.
    ///  - enemy zone: invisible until discovered (close enough + clear line of sight), then visible forever.
    ///  - neutral zone: visible only if discovered before, shown as abandoned.
    /// </summary>
    public class HideoutManager
    {
        public static HideoutManager instance;

        public EmpireMapConfig Map { get; private set; }

        private readonly Dictionary<string, Blip> blips = new Dictionary<string, Blip>();
        private readonly Dictionary<string, Blip> areaBlips = new Dictionary<string, Blip>();

        public const float SEARCH_AREA_RADIUS = 70f;

        /// <summary>
        /// a point 25 to 45 m from the real place, always the same for a given hideout: the map shows the area, not the door
        /// </summary>
        public static Vector3 ApproxPosition(HideoutDef h)
        {
            int seed = 17;
            foreach (char ch in h.id) seed = seed * 31 + ch;
            var rnd = new Random(seed);
            double ang = rnd.NextDouble() * System.Math.PI * 2;
            float dist = 25f + (float)rnd.NextDouble() * 20f;
            return h.position + new Vector3((float)System.Math.Cos(ang) * dist, (float)System.Math.Sin(ang) * dist, 0);
        }

        /// <summary>where the GPS should lead: the exact place for Franklin's own, the search area for the others</summary>
        public Vector3 GpsTarget(HideoutDef h)
        {
            Gang owner = GetOwner(h);
            return owner != null && owner.isPlayerOwned ? h.position : ApproxPosition(h);
        }
        private int nextDiscoveryCheck = 0, nextBlipRefresh = 0, nextGroundCheck = 0;
        private bool mapDirty = false;

        private const int BLIP_SPRITE_STASH = 845; // BlipSprite.StashHouse

        public HideoutManager()
        {
            instance = this;
            Map = EmpireMapConfig.Load();
            FixZoneMismatches();
            WriteVerificationReport();
        }

        private static Vector3 QuartierCentre(string gameZone)
        {
            if (EmpireGrid.Active) return EmpireGrid.CentreOfGameZone(gameZone);
            TurfZone zone = ZoneManager.instance.zoneData.zoneList.Find(z => z.zoneName == gameZone);
            return zone != null ? zone.zoneBlipPosition : Vector3.Zero;
        }

        /// <summary>asks for EmpireMap.xml and the verification report to be rewritten on the next tick</summary>
        public void MarkMapDirty() { mapDirty = true; }

        #region ownership / knowledge

        public Gang GetOwner(HideoutDef h)
        {
            if (EmpireLabs.IsLab(h) || h.fixedOwner) return EmpireLabs.Owner(h); // labs and gang-owned places: owned whatever the territory
            TurfZone zone = EmpireGrid.Active ? EmpireGrid.CellAt(h.position) : ZoneManager.instance.zoneData.zoneList.Find(z => z.zoneName == h.zoneName);
            if (zone == null || zone.ownerGangName == "none") return null;
            return GangManager.instance.GetGangByName(zone.ownerGangName);
        }

        public bool IsDiscovered(HideoutDef h)
        {
            return EmpireCore.Data.discoveredHideouts.Contains(h.id);
        }

        /// <summary>
        /// true if the player is allowed to know where this hideout is (own turf, or discovered)
        /// </summary>
        /// <summary>TEMPORARY (testing): every place is pinned on the map at its exact spot, known or not. Set to false to restore discovery.</summary>
        public const bool TEMP_SHOW_ALL = false;

        public bool IsKnown(HideoutDef h)
        {
            if (TEMP_SHOW_ALL) return true;
            Gang owner = GetOwner(h);
            return (owner != null && owner.isPlayerOwned) || IsDiscovered(h);
        }

        /// <summary>known hideouts of a gang. Never returns undiscovered enemy hideouts.</summary>
        public List<HideoutDef> GetKnownHideoutsOf(Gang gang)
        {
            var list = new List<HideoutDef>();
            foreach (HideoutDef h in Map.hideouts)
            {
                if (GetOwner(h) == gang && IsKnown(h)) list.Add(h);
            }
            return list;
        }

        /// <summary>
        /// single entry point for every way of finding a hideout (proximity today; intel, fights, missions, crew tips later)
        /// </summary>
        public bool Discover(HideoutDef h, DiscoverySource source, bool notify = true)
        {
            if (IsDiscovered(h)) return false;

            EmpireCore.Data.discoveredHideouts.Add(h.id);
            EmpireCore.Data.Save(); // persisted immediately

            Gang owner = GetOwner(h);
            if (notify && source != DiscoverySource.ownTerritory)
            {
                string who = owner != null ? (owner.isPlayerOwned ? "à nous" : "des " + owner.name) : "abandonnée";
                Notification.Show("~y~Planque repérée~s~ : " + h.label + " (" + who + ")");
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "WAYPOINT_SET", "HUD_FRONTEND_DEFAULT_SOUNDSET", false);
                EmpireCore.Data.AddJournal("Planque repérée : " + h.label + " (" + h.zoneName + ").");
            }

            RefreshBlips();
            return true;
        }

        #endregion

        #region tick

        public void Tick(int now)
        {
            if (now >= nextBlipRefresh)
            {
                nextBlipRefresh = now + 3000;
                RefreshBlips();
            }

            if (now >= nextDiscoveryCheck)
            {
                nextDiscoveryCheck = now + 500;
                if (EmpireCore.PlayerIsBoss && !PlaceAudit.Running) CheckProximityDiscovery(); // the place test teleports everywhere: it must not reveal anything
            }

            if (now >= nextGroundCheck)
            {
                nextGroundCheck = now + 2000;
                CheckGroundOfNearbyHideouts();
                LocateBoxedInteriors();
                TryPlaceEntriesAtDoors();
            }
            if (now >= nextDoorOpen)
            {
                nextDoorOpen = now + 500;
                OpenMloDoors();
            }

            if (mapDirty)
            {
                mapDirty = false;
                Map.Save();
                WriteVerificationReport();
            }
        }

        private void CheckProximityDiscovery()
        {
            Ped player = MindControl.CurrentPlayerCharacter;
            if (player == null || !player.Exists() || player.IsDead) return;

            Vector3 eye = player.Position + new Vector3(0, 0, 0.6f);

            foreach (HideoutDef h in Map.hideouts)
            {
                if (IsDiscovered(h)) continue;

                Gang owner = GetOwner(h);
                if (owner != null && owner.isPlayerOwned) continue; // own turf is always visible; abandoned labs can be found like rival places

                float radius = Map.GetDiscoveryRadius(h.size);
                if (eye.DistanceTo(h.position) > radius) continue;
                if (System.Math.Abs(eye.Z - h.position.Z) > Map.maxHeightDifference) continue;

                if (Map.requireLineOfSight && !HasLineOfSight(eye, h.position + new Vector3(0, 0, 1.0f), player)) continue;

                Discover(h, DiscoverySource.proximity);
            }
        }

        private static bool HasLineOfSight(Vector3 from, Vector3 to, Ped ignore)
        {
            RaycastResult hit = World.Raycast(from, to, IntersectFlags.Map, ignore);
            if (!hit.DidHit) return true;
            // something was hit: only accept it if it's right at the hideout (its own wall or ground)
            return hit.HitPosition.DistanceTo(to) < 4.0f;
        }

        #endregion

        #region blips

        public void RefreshBlips()
        {
            if (!EmpireCore.EmpireActive)
            {
                RemoveAllBlips();
                return;
            }

            foreach (HideoutDef h in Map.hideouts)
            {
                Gang owner = GetOwner(h);
                bool ours = owner != null && owner.isPlayerOwned;

                // own hideouts are known automatically (they stay known if the zone is lost later)
                if (ours && !IsDiscovered(h))
                {
                    EmpireCore.Data.discoveredHideouts.Add(h.id);
                    EmpireCore.Data.Save();
                }

                // rival and abandoned places: on the map only while Franklin is near one he has already spotted
                bool show = ours || TEMP_SHOW_ALL || (IsDiscovered(h) && IsPlayerNear(h));

                if (!show)
                {
                    RemoveBlip(h.id);
                    continue;
                }

                Blip blip;
                if (!blips.TryGetValue(h.id, out blip) || blip == null || !blip.Exists())
                {
                    blip = World.CreateBlip(h.position);
                    int sprite = BLIP_SPRITE_STASH;
                    if (EmpireLabs.IsLab(h)) sprite = h.drug == "cannabis" ? 496 : h.drug == "meth" ? 499 : 514; // weed / meth / drug package
                    Function.Call(Hash.SET_BLIP_SPRITE, blip.Handle, sprite);
                    blips[h.id] = blip;
                }

                // rivals: icon in the middle of a search circle, not on the door
                Vector3 shown = ours || TEMP_SHOW_ALL ? h.position : ApproxPosition(h);
                blip.Position = shown;
                blip.Scale = h.isMain ? 0.9f : 0.7f;
                blip.IsShortRange = !TEMP_SHOW_ALL && !h.isMain && !ours;

                Blip area;
                areaBlips.TryGetValue(h.id, out area);
                if (ours || TEMP_SHOW_ALL)
                {
                    if (area != null) { if (area.Exists()) area.Delete(); areaBlips.Remove(h.id); }
                }
                else
                {
                    if (area == null || !area.Exists())
                    {
                        area = World.CreateBlip(shown, SEARCH_AREA_RADIUS);
                        areaBlips[h.id] = area;
                    }
                    area.Position = shown;
                    area.Alpha = 90;
                    if (owner != null) Function.Call(Hash.SET_BLIP_COLOUR, area.Handle, owner.blipColor);
                    else area.Color = BlipColor.Grey;
                }

                if (owner == null)
                {
                    blip.Color = BlipColor.Grey;
                    blip.Name = "Planque abandonnée (" + h.zoneName + ")";
                }
                else
                {
                    Function.Call(Hash.SET_BLIP_COLOUR, blip.Handle, owner.blipColor);
                    string what = EmpireLabs.IsLab(h) ? "labo" : "planque";
                    blip.Name = (ours ? "Notre " + what + " : " : what.Substring(0, 1).ToUpper() + what.Substring(1) + " des " + owner.name + " : ") + h.label;
                }
            }
        }

        /// <summary>how close Franklin must be for a spotted rival place to show on the map</summary>
        public const float SHOW_NEAR_RADIUS = 150f;

        private static bool IsPlayerNear(HideoutDef h)
        {
            Ped p = MindControl.CurrentPlayerCharacter;
            return p != null && p.Exists() && p.Position.DistanceTo2D(h.position) <= SHOW_NEAR_RADIUS;
        }

        private void RemoveBlip(string id)
        {
            Blip blip;
            if (blips.TryGetValue(id, out blip))
            {
                if (blip != null && blip.Exists()) blip.Delete();
                blips.Remove(id);
            }
            if (areaBlips.TryGetValue(id, out blip))
            {
                if (blip != null && blip.Exists()) blip.Delete();
                areaBlips.Remove(id);
            }
        }

        public void RemoveAllBlips()
        {
            foreach (Blip b in blips.Values)
            {
                if (b != null && b.Exists()) b.Delete();
            }
            blips.Clear();
            foreach (Blip b in areaBlips.Values)
            {
                if (b != null && b.Exists()) b.Delete();
            }
            areaBlips.Clear();
        }

        #endregion

        #region in-game verification

        /// <summary>a place inside an add-on building with real doors: its position is the building, never corrected</summary>
        private bool IsRealBuilding(HideoutDef h)
        {
            InteriorDef i = Map.GetInterior(h.interiorId);
            return i != null && i.inPlace;
        }

        internal static string ZoneNameAt(Vector3 pos)
        {
            return ZoneManager.LegacyGetZoneName(World.GetZoneDisplayName(pos));
        }

        /// <summary>
        /// the game knows which quartier a coordinate belongs to, anywhere on the map. Any hideout the game places in another
        /// quartier is moved to the closest recorded ground point (PotentialSpawnsForWars) that the game confirms is in the right one.
        /// </summary>
        private void FixZoneMismatches()
        {
            bool changed = false;
            foreach (HideoutDef h in Map.hideouts)
            {
                if (IsRealBuilding(h)) continue; // a building with real doors never moves, whatever quartier the game names
                if (ZoneNameAt(h.position) == h.zoneName) continue;

                Vector3 marker = QuartierCentre(h.zoneName);
                if (marker == Vector3.Zero) continue;

                Vector3 best = Vector3.Zero;
                float bestScore = float.MaxValue;
                foreach (Vector3 p in PotentialSpawnsForWars.PositionsList)
                {
                    float dMarker = p.DistanceTo2D(marker);
                    if (dMarker < 45f || dMarker > 700f) continue;               // not on top of the quartier marker, not miles away
                    if (ZoneNameAt(p) != h.zoneName) continue;                    // the game must agree
                    bool tooClose = false;
                    foreach (HideoutDef o in Map.hideouts)
                    {
                        if (o != h && o.position.DistanceTo2D(p) < 150f) { tooClose = true; break; }
                    }
                    if (tooClose) continue;
                    if (dMarker < bestScore) { bestScore = dMarker; best = p; }
                }

                string source = "corrigeAuto";
                if (best == Vector3.Zero)
                {
                    // no recorded point: try a ring around the quartier marker; the ground is fixed later when Franklin comes near
                    for (int r = 60; r <= 300 && best == Vector3.Zero; r += 40)
                    {
                        for (int a = 0; a < 360; a += 30)
                        {
                            double rad = a * System.Math.PI / 180;
                            Vector3 cand = marker + new Vector3((float)System.Math.Cos(rad) * r, (float)System.Math.Sin(rad) * r, 0);
                            if (ZoneNameAt(cand) == h.zoneName) { best = cand; break; }
                        }
                    }
                    source = "provisoire";
                }
                if (best == Vector3.Zero) continue;

                Logger.Log("FranklinEmpire: hideout " + h.id + " was in " + ZoneNameAt(h.position) + ", moved into " + h.zoneName, 2);
                h.position = best;
                h.verified = false;
                h.positionSource = source;
                h.outdoorSlots.Clear();
                changed = true;
            }
            if (changed) Map.Save();
        }

        /// <summary>
        /// when the player is near an unverified hideout (area streamed in), snap it to a safe walkable spot inside the right zone
        /// </summary>
        private void CheckGroundOfNearbyHideouts()
        {
            Ped player = MindControl.CurrentPlayerCharacter;
            if (player == null || !player.Exists()) return;

            foreach (HideoutDef h in Map.hideouts)
            {
                if (h.verified || IsRealBuilding(h)) continue; // real buildings: the entrance goes to their door instead
                if (player.Position.DistanceTo2D(h.position) > Map.groundCheckDistance) continue;

                Vector3 safe;
                bool found = World.GetSafePositionForPed(h.position + new Vector3(0, 0, 2f), out safe, GetSafePositionFlags.NotInterior | GetSafePositionFlags.NotWater);
                if (!found) found = World.GetSafePositionForPed(h.position + new Vector3(0, 0, 2f), out safe, GetSafePositionFlags.Default);
                if (!found) continue;
                if (safe.DistanceTo2D(h.position) > 60f) continue;          // too far from the planned spot
                if (ZoneNameAt(safe) != h.zoneName) continue;             // fell into another zone

                h.position = safe;
                h.verified = true;
                if (h.positionSource == "provisoire") h.positionSource = "resoluEnJeu";
                mapDirty = true;
                Logger.Log("FranklinEmpire: hideout " + h.id + " verified at " + safe, 2);
            }
        }

        #region entrances at real doors

        private readonly HashSet<string> doorSearched = new HashSet<string>();
        private int nextDoorOpen;
        /// <summary>door objects already opened, by their current entity handle (a re-streamed door gets a new handle and is opened again)</summary>
        private readonly HashSet<int> openedDoors = new HashSet<int>();

        /// <summary>
        /// the doors of real-building hideouts are always open when Franklin comes near: unlocked and held open
        /// through the game's door system; a garage or shutter that does not move is taken away
        /// (no collision, invisible) so the way in is free
        /// </summary>
        private bool baseInteriorsLoaded;

        /// <summary>
        /// base-game interiors that story mode keeps unloaded until a mission needs them:
        /// Simeon's Premium Deluxe Motorsport (real showroom instead of the fake one)
        /// </summary>
        private void LoadBaseInteriors()
        {
            if (baseInteriorsLoaded) return;
            baseInteriorsLoaded = true;
            Function.Call(Hash.REQUEST_IPL, "shr_int");
            Function.Call(Hash.REMOVE_IPL, "fakeint");
            Function.Call(Hash.REQUEST_IPL, "shutter_open");
            Logger.Log("FranklinEmpire: base interiors requested (shr_int)", 2);
        }

        private void OpenMloDoors()
        {
            LoadBaseInteriors();
            Ped player = MindControl.CurrentPlayerCharacter;
            if (player == null || !player.Exists()) return;
            Vector3 p = player.Position;

            foreach (var kv in DoorsNear)
            {
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    DoorFinder.DoorFront d = kv.Value[i];
                    if (d.doorModel == 0 || d.doorCentre.DistanceTo(p) > 35f) continue;
                    int obj = Function.Call<int>(Hash.GET_CLOSEST_OBJECT_OF_TYPE, d.doorCentre.X, d.doorCentre.Y, d.doorCentre.Z, 2.5f, d.doorModel, false, false, false);
                    if (obj == 0 || openedDoors.Contains(obj)) continue;
                    openedDoors.Add(obj);

                    Vector3 at = Function.Call<Vector3>(Hash.GET_ENTITY_COORDS, obj, false);
                    int doorHash = Function.Call<int>(Hash.GET_HASH_KEY, "fe_door_" + kv.Key + "_" + i);
                    if (!Function.Call<bool>(Hash.IS_DOOR_REGISTERED_WITH_SYSTEM, doorHash))
                        Function.Call(Hash.ADD_DOOR_TO_SYSTEM, doorHash, d.doorModel, at.X, at.Y, at.Z, false, false, false);
                    Function.Call(Hash.DOOR_SYSTEM_SET_DOOR_STATE, doorHash, 0, false, true);          // unlocked: it can be pushed
                    if (d.wide)
                    {
                        Function.Call(Hash.DOOR_SYSTEM_SET_HOLD_OPEN, doorHash, true);
                        Function.Call(Hash.DOOR_SYSTEM_SET_OPEN_RATIO, doorHash, 1.0f, false, true);   // garages roll up
                        // a shutter that is only a decoration never opens: take it away so the way in is free
                        Function.Call(Hash.SET_ENTITY_COLLISION, obj, false, false);
                        Function.Call(Hash.SET_ENTITY_VISIBLE, obj, false, false);
                    }
                    Logger.Log("FranklinEmpire: opened " + (d.wide ? "garage door" : "door") + " of " + kv.Key, 3);
                }
            }
        }
        private readonly Dictionary<string, int> doorRetries = new Dictionary<string, int>();

        /// <summary>the real doors found around each hideout this session (any of them lets Franklin in)</summary>
        public static readonly Dictionary<string, List<DoorFinder.DoorFront>> DoorsNear = new Dictionary<string, List<DoorFinder.DoorFront>>();

        /// <summary>
        /// once per session and hideout, when Franklin is close enough for the street to be loaded,
        /// look for a real door near the hideout and move the entrance in front of it
        /// </summary>
        private void TryPlaceEntriesAtDoors()
        {
            Ped player = MindControl.CurrentPlayerCharacter;
            if (player == null || !player.Exists() || HideoutVisit.current != null) return;

            foreach (HideoutDef h in Map.hideouts)
            {
                if (doorSearched.Contains(h.id)) continue;
                if (player.Position.DistanceTo2D(h.position) > 120f) continue;
                doorSearched.Add(h.id);

                // every real door of the building is a way in, not only the entrance point
                bool wide = h.buildingType == BuildingType.garage || h.buildingType == BuildingType.entrepot || h.buildingType == BuildingType.hangar;
                InteriorDef mloDef = Map.GetInterior(h.interiorId);
                if (mloDef != null && mloDef.inPlace)
                {
                    // add-on MLO: only the doors (or open doorways) that really lead into the interior
                    // garage and roll-up doors count too: only doors with the interior right behind them are kept
                    List<DoorFinder.DoorFront> ways = MloDoorways(mloDef, true);
                    Logger.Log("FranklinEmpire: hideout " + h.id + " ways in: " + ways.Count + " (" + ways.FindAll(w => w.doorModel != 0).Count + " door objects)", 2);
                    DoorsNear[h.id] = ways;
                    // seen from far, the interior or its doors are often not streamed yet: look again when closer (a few times)
                    if (ways.Count == 0)
                    {
                        int tries;
                        doorRetries.TryGetValue(h.id, out tries);
                        if (tries < 12) { doorRetries[h.id] = tries + 1; doorSearched.Remove(h.id); }
                    }
                    bool userPlaced = h.entrySource == "placeeParToi";
                    if (!userPlaced)
                    {
                        // the ping must stay on the building: a door counts only if it belongs to it (close to the interior);
                        // otherwise the entrance (and its ping) is the middle of the interior itself
                        ways.Sort((a, b) => a.distance.CompareTo(b.distance));
                        DoorFinder.DoorFront door = ways.Find(w => w.position.DistanceTo2D(mloDef.position) <= 20f);
                        if (door != null && door.position.DistanceTo2D(h.position) >= 1.5f)
                        {
                            Logger.Log("FranklinEmpire: hideout " + h.id + " entrance moved to the interior's door", 2);
                            SetEntrance(h, door.position, "porteAuto");
                        }
                        else if (door == null && h.position.DistanceTo2D(mloDef.position) > 1f)
                        {
                            Logger.Log("FranklinEmpire: hideout " + h.id + " no door close to the interior, ping put on the building itself", 2);
                            SetEntrance(h, mloDef.position, "batiment");
                        }
                    }
                    continue;   // never a facade or a sidewalk away from the building
                }
                else
                {
                    DoorsNear[h.id] = DoorFinder.FindDoorFronts(h.position, 30f, wide, null);
                }

                // 1. is the current entrance really usable (walkable, clear, not shut in walls)? checked every session
                Vector3 snapped;
                bool good = DoorFinder.IsGoodEntrance(h.position, out snapped);
                bool final = h.entrySource == "porteAuto" || h.entrySource == "placeeParToi";
                if (good && final)
                {
                    SetEntrance(h, snapped, h.entrySource);
                    continue;
                }
                if (!good && h.entrySource != "")
                {
                    Logger.Log("FranklinEmpire: hideout " + h.id + " entrance (" + h.entrySource + ") is not reachable, looking for a new one", 1);
                    h.entrySource = "";
                }

                // 2. a real door nearby
                Vector3 entry;
                string doorInfo;
                if (FindDoorEntrance(h, out entry, out doorInfo))
                {
                    Logger.Log("FranklinEmpire: hideout " + h.id + " entrance moved to door " + doorInfo, 2);
                    SetEntrance(h, entry, "porteAuto");
                    continue;
                }

                // 3. already against a building and usable: keep it
                if (good && h.entrySource == "facade")
                {
                    SetEntrance(h, snapped, "facade");
                    continue;
                }

                // 4. in front of the nearest building wall
                var walls = EmpireWar.FindFacadeFronts(h.position, 45f, p => h.positionSource == "mlo" || ZoneNameAt(p) == h.zoneName);
                if (walls.Count > 0)
                {
                    walls.Sort((a, b) => a.DistanceTo2D(h.position).CompareTo(b.DistanceTo2D(h.position)));
                    SetEntrance(h, walls[0], "facade");
                    continue;
                }

                // 5. last resort: the closest walkable spot outside
                if (good) { SetEntrance(h, snapped, "trottoir"); continue; }
                Vector3 outside;
                if (World.GetSafePositionForPed(h.position + new Vector3(0, 0, 1f), out outside, GetSafePositionFlags.NotInterior | GetSafePositionFlags.NotWater) &&
                    DoorFinder.IsGoodEntrance(outside, out snapped))
                {
                    SetEntrance(h, snapped, "trottoir");
                }
            }
        }

        /// <summary>
        /// ways into an add-on MLO: door objects with the interior right behind them, then open doorways
        /// (a free passage from the street into the interior, same floor level)
        /// </summary>
        internal static List<DoorFinder.DoorFront> MloDoorways(InteriorDef mlo, bool wide)
        {
            var result = new List<DoorFinder.DoorFront>();
            int handle = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, mlo.position.X, mlo.position.Y, mlo.position.Z);
            if (handle == 0) return result;

            foreach (DoorFinder.DoorFront f in DoorFinder.FindDoorFronts(mlo.position, 35f, wide, null))
            {
                foreach (float depth in new[] { 2.0f, 2.8f, 3.6f })
                {
                    Vector3 inner = f.position + f.toDoor * depth;
                    if (Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, inner.X, inner.Y, inner.Z + 1f) == handle)
                    {
                        result.Add(f);
                        break;
                    }
                }
            }
            if (result.Count > 0) return result;

            // no door object: look all around the building for an opening the player can walk through
            for (float r = 4f; r <= 26f; r += 1.5f)
            {
                for (int a = 0; a < 360; a += 8)
                {
                    double rad = a * System.Math.PI / 180;
                    Vector3 dir = new Vector3((float)System.Math.Cos(rad), (float)System.Math.Sin(rad), 0);
                    Vector3 outside = mlo.position + dir * r;
                    float gz;
                    if (!World.GetGroundHeight(new Vector3(outside.X, outside.Y, mlo.position.Z + 3f), out gz, GetGroundHeightMode.Normal)) continue;
                    outside.Z = gz;
                    if (Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, outside.X, outside.Y, outside.Z + 1f) != 0) continue;

                    Vector3 inner = outside - dir * 2.2f;
                    float iz;
                    if (!World.GetGroundHeight(new Vector3(inner.X, inner.Y, gz + 1.5f), out iz, GetGroundHeightMode.Normal)) continue;
                    if (System.Math.Abs(iz - gz) > 0.8f) continue;
                    inner.Z = iz;
                    if (Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, inner.X, inner.Y, inner.Z + 1f) != handle) continue;
                    // a real opening: nothing solid between the street and the room
                    if (World.Raycast(outside + new Vector3(0, 0, 1f), inner + new Vector3(0, 0, 1f), IntersectFlags.Map).DidHit) continue;
                    Vector3 good;
                    if (!DoorFinder.IsGoodEntrance(outside, out good)) continue;
                    if (result.Exists(w => w.position.DistanceTo2D(good) < 3f)) continue;
                    result.Add(new DoorFinder.DoorFront { position = good, toDoor = -dir, distance = good.DistanceTo2D(mlo.position) });
                }
            }
            return result;
        }

        private readonly HashSet<string> boxSearched = new HashSet<string>();

        /// <summary>
        /// add-on MLOs whose exact position is unknown: once Franklin is near, probe the box for an interior,
        /// then move the interior and its hideouts there (the entrance is then placed at the real door)
        /// </summary>
        private void LocateBoxedInteriors()
        {
            Ped player = MindControl.CurrentPlayerCharacter;
            if (player == null || !player.Exists() || HideoutVisit.current != null) return;

            foreach (InteriorDef i in Map.interiors)
            {
                if (i.located || i.searchMin == Vector3.Zero || boxSearched.Contains(i.id)) continue;
                Vector3 centre = (i.searchMin + i.searchMax) * 0.5f;
                if (player.Position.DistanceTo2D(centre) > 160f) continue;
                boxSearched.Add(i.id);

                // probe the whole box, keep the interior seen most often, and aim for the middle of it (not its edge)
                var hits = new Dictionary<int, List<Vector3>>();
                for (float x = i.searchMin.X; x <= i.searchMax.X; x += 2f)
                    for (float y = i.searchMin.Y; y <= i.searchMax.Y; y += 2f)
                        for (float z = i.searchMin.Z + 1.2f; z <= i.searchMax.Z; z += 2f)
                        {
                            int handle = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, x, y, z);
                            if (handle == 0) continue;
                            List<Vector3> list;
                            if (!hits.TryGetValue(handle, out list)) hits[handle] = list = new List<Vector3>();
                            list.Add(new Vector3(x, y, z));
                        }
                Vector3 found = Vector3.Zero;
                List<Vector3> best = null;
                foreach (var kv in hits) if (best == null || kv.Value.Count > best.Count) best = kv.Value;
                if (best != null)
                {
                    Vector3 sum = Vector3.Zero;
                    foreach (Vector3 v in best) sum += v;
                    Vector3 mid = sum / best.Count;
                    // the probed point of that interior closest to its centre (the centre itself may sit in a wall
                    // or in an open courtyard): prefer points standing on a floor of the interior
                    found = Vector3.Zero;
                    foreach (Vector3 v in best)
                    {
                        RaycastResult floor = World.Raycast(v + new Vector3(0, 0, 0.5f), v - new Vector3(0, 0, 2.5f), IntersectFlags.Map);
                        if (!floor.DidHit) continue;
                        Vector3 onFloor = floor.HitPosition + new Vector3(0, 0, 1.0f);
                        if (Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, onFloor.X, onFloor.Y, onFloor.Z) == 0) continue;
                        if (found == Vector3.Zero || onFloor.DistanceTo(mid) < found.DistanceTo(mid)) found = onFloor;
                    }
                    if (found == Vector3.Zero)
                    {
                        found = best[0];
                        foreach (Vector3 v in best) if (v.DistanceTo(mid) < found.DistanceTo(mid)) found = v;
                    }
                }

                if (found == Vector3.Zero)
                {
                    i.lastCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " intérieur introuvable dans sa zone (mods désactivés ?)";
                    mapDirty = true;
                    continue;
                }

                i.position = found;
                i.located = true;
                i.lastCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " trouvé en jeu";
                foreach (HideoutDef h in Map.hideouts.FindAll(x => x.interiorId == i.id))
                {
                    h.position = found;
                    h.entrySource = "";
                    h.entryFixed = false;
                    doorSearched.Remove(h.id);
                }
                Logger.Log("FranklinEmpire: interior " + i.id + " located at " + found, 1);
                mapDirty = true;
                RefreshBlips();
            }
        }

        private void SetEntrance(HideoutDef h, Vector3 pos, string source)
        {
            bool moved = pos.DistanceTo(h.position) > 0.3f || h.entrySource != source;
            h.position = pos;
            h.entryFixed = true;
            h.entrySource = source;
            h.verified = true;
            if (!moved) return;
            h.outdoorSlots.Clear();
            mapDirty = true;
            RefreshBlips();
        }
        /// <summary>
        /// door-shaped objects (thin, upright, person-sized; wide roller doors for garages and warehouses) near the hideout.
        /// The entrance goes 1.3 m in front of the door, on the open (street) side, inside the right quartier.
        /// </summary>
        private bool FindDoorEntrance(HideoutDef h, out Vector3 entry, out string info)
        {
            entry = Vector3.Zero;
            info = "";
            bool wideAllowed = h.buildingType == BuildingType.garage || h.buildingType == BuildingType.entrepot || h.buildingType == BuildingType.hangar;
            var fronts = DoorFinder.FindDoorFronts(h.position, 50f, wideAllowed, p => h.positionSource == "mlo" || ZoneNameAt(p) == h.zoneName);
            if (fronts.Count == 0) return false;
            // ordinary doors first, wide doors only if clearly closer
            fronts.Sort((a, b) => (a.distance + (a.wide ? 8f : 0f)).CompareTo(b.distance + (b.wide ? 8f : 0f)));
            entry = fronts[0].position;
            info = (fronts[0].wide ? "porte large" : "porte") + " à " + (int)fronts[0].distance + " m";
            return true;
        }

        /// <summary>
        /// the player stands in front of the door they want: the entrance of this hideout moves there (must stay in the same quartier)
        /// </summary>
        public bool PlaceEntranceHere(HideoutDef h, out string message)
        {
            Ped p = Game.Player.Character;
            if (p.IsInVehicle()) { message = "Descends du véhicule et place-toi devant la porte."; return false; }
            if (Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, p) != 0) { message = "Place-toi dehors, devant la porte."; return false; }
            if (p.Position.DistanceTo2D(h.position) > 150f) { message = "Tu es trop loin de cette planque (150 m max)."; return false; }
            if (ZoneNameAt(p.Position) != h.zoneName) { message = "Cette planque doit rester dans le quartier " + h.zoneName + "."; return false; }

            Vector3 ground = p.Position;
            float gz;
            if (World.GetGroundHeight(p.Position + new Vector3(0, 0, 1f), out gz, GetGroundHeightMode.Normal)) ground.Z = gz;
            h.position = ground;
            h.entryFixed = true;
            h.entrySource = "placeeParToi";
            h.verified = true;
            h.outdoorSlots.Clear();
            mapDirty = true;
            RefreshBlips();
            message = "Entrée de « " + h.building + " » placée ici.";
            return true;
        }

        #endregion

        /// <summary>
        /// writes gangModData/EmpireMap_verification.txt: zone check for every hideout, ground status, distance to zone marker and to other hideouts
        /// </summary>
        public void WriteVerificationReport()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("Franklin : L'Empire — vérification des planques (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ")");
                sb.AppendLine("zone OK = la position est bien dans le quartier prévu (vérifié par le jeu)");
                sb.AppendLine("sol OK  = le jeu a trouvé un point piéton sûr à cet endroit (vérifié quand Franklin passe à moins de " + Map.groundCheckDistance + " m)");
                sb.AppendLine();

                foreach (HideoutDef h in Map.hideouts)
                {
                    string actualZone = ZoneNameAt(h.position);
                    Vector3 centre = QuartierCentre(h.zoneName);
                    GridTurfZone cell = EmpireGrid.CellAt(h.position);
                    string zoneMarker = (centre != Vector3.Zero ? ((int)centre.DistanceTo2D(h.position)) + " m du centre du quartier" : "QUARTIER INTROUVABLE") +
                        (cell != null ? ", carré " + cell.zoneName : (EmpireGrid.Active ? ", HORS GRILLE" : ""));

                    float closest = float.MaxValue;
                    foreach (HideoutDef o in Map.hideouts)
                    {
                        if (o != h) closest = System.Math.Min(closest, o.position.DistanceTo2D(h.position));
                    }

                    sb.AppendLine(string.Format("{0,-16} {1,-20} entrée {11,-12} zone {2,-4} sol {3,-10} {4}, planque la plus proche à {5} m  [{6}]  ({7:F1}, {8:F1}, {9:F1}){10}",
                        h.id, h.zoneName,
                        actualZone == h.zoneName ? "OK" : "NON",
                        h.verified ? "OK" : "à vérifier",
                        zoneMarker, (int)closest, h.positionSource,
                        h.position.X, h.position.Y, h.position.Z,
                        actualZone == h.zoneName ? "" : "  -> le jeu dit : " + actualZone,
                        h.entryFixed ? h.entrySource : "à placer"));
                }

                sb.AppendLine();
                sb.AppendLine("Intérieurs (chargés et vérifiés par le jeu à la première entrée) :");
                foreach (InteriorDef i in Map.interiors)
                {
                    var users = Map.hideouts.FindAll(x => x.interiorId == i.id).ConvertAll(x => x.id);
                    sb.AppendLine(string.Format("{0,-20} {1,-12} {2}  planques : {3}", i.id,
                        i.verified ? "OK" : (string.IsNullOrEmpty(i.lastCheck) ? "pas encore testé"
                            : i.lastCheck.Contains("ÉCHEC") ? "ÉCHEC"
                            : i.lastCheck.Contains("introuvable") ? "INTROUVABLE"
                            : "repéré"),
                        i.lastCheck, string.Join(", ", users)));
                }

                File.WriteAllText(System.Windows.Forms.Application.StartupPath + "/gangModData/EmpireMap_verification.txt", sb.ToString(), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Logger.Log("FranklinEmpire: verification report failed: " + ex, 1);
            }
        }

        #endregion
    }
}
