using GTA.Math;
using GTA.Native;
using GTA.UI;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — one visit of one hideout (only one at a time).
    /// Indoor hideouts: the player walks to the entrance, presses E, the interior is loaded and checked, then the player is moved inside.
    /// Outdoor hideouts (or an interior that failed to load): containers and gang members are placed around the entrance.
    /// Everything spawned for the visit is deleted when it ends.
    /// </summary>
    public partial class HideoutVisit
    {
        public static HideoutVisit current;

        private static RelationshipGroup calmGroup, hostileGroup;
        private static bool groupsReady;

        public readonly HideoutDef def;
        public readonly InteriorDef interior;
        public readonly bool indoor;
        public readonly Gang owner;
        public readonly bool ours;

        public HideoutState state;
        public PlayerHideoutState playerState;

        private int interiorHandle;
        private Vector3 exitPoint, managementPoint, deskCentre;
        private bool deskHasChair;
        /// <summary>add-on MLO entered on foot through its real door (no fade, no teleport)</summary>
        private bool walkedIn;
        private int outsideSince;
        /// <summary>the exit only works once Franklin has stepped away from where he arrived</summary>
        private bool exitArmed;
        /// <summary>no new entry right after leaving (he lands in front of the door)</summary>
        private static int noEntryUntil;
        private readonly List<Vector3> slots = new List<Vector3>();
        private readonly Dictionary<int, Vector3> containerSpots = new Dictionary<int, Vector3>();
        private readonly Dictionary<int, Prop> containerProps = new Dictionary<int, Prop>();
        /// <summary>the items laid out on (or in front of) each piece of furniture, one prop per item, in the same order as the items</summary>
        private readonly Dictionary<int, List<Prop>> contentProps = new Dictionary<int, List<Prop>>();
        private readonly List<Prop> props = new List<Prop>();
        private readonly List<Ped> npcs = new List<Ped>();
        private readonly List<Ped> recruits = new List<Ped>();

        private enum Mood { empty, calm, warning, hostile, cleared }
        private Mood mood = Mood.empty;
        private int warningEnds, lastSeen, reinforcementsAt, nextReactionCheck, nextChatter, nextRetask;
        private bool alarmRaised, party, meeting, hiddenRevealed;
        private int spawnedEnemies;

        private bool captured;

        /// <summary>a lab can be taken once nobody defends it (guards down, or nobody home)</summary>
        private bool CanCapture
        {
            get { return EmpireLabs.IsLab(def) && !ours && !captured && searching == null && (mood == Mood.cleared || mood == Mood.empty); }
        }

        private bool TryCaptureInput()
        {
            if (!CanCapture || !Game.IsControlJustPressed(Control.ContextSecondary)) return false;
            captured = true;
            EmpireLabs.Capture(def);
            GTA.UI.Screen.ShowSubtitle("~g~" + def.building + "~s~ est à toi. Ses hommes et son bureau seront là à ta prochaine visite.", 6000);
            return true;
        }

        private ContainerState searching;
        private bool forcing;
        private int searchStart, searchEnds, healthAtSearchStart;

        private static EmpireMapConfig Map { get { return HideoutManager.instance.Map; } }
        private static Ped Player { get { return Game.Player.Character; } }

        private HideoutVisit(HideoutDef def, InteriorDef interior)
        {
            this.def = def;
            this.interior = interior;
            indoor = interior != null;
            owner = HideoutManager.instance.GetOwner(def);
            ours = owner != null && owner.isPlayerOwned;
        }

        #region manager (called every frame by EmpireCore)

        private static void SetupGroups()
        {
            if (groupsReady) return;
            calmGroup = World.AddRelationshipGroup("FE_HIDEOUT_CALM");
            hostileGroup = World.AddRelationshipGroup("FE_HIDEOUT_HOSTILE");
            groupsReady = true;
        }

        private static void RefreshGroupRelations()
        {
            RelationshipGroup playerGroup = Player.RelationshipGroup;
            calmGroup.SetRelationshipBetweenGroups(playerGroup, Relationship.Neutral, true);
            hostileGroup.SetRelationshipBetweenGroups(playerGroup, Relationship.Hate, true);
            Gang pg = GangManager.instance.PlayerGang;
            if (pg.relGroup != null) hostileGroup.SetRelationshipBetweenGroups(pg.relGroup, Relationship.Hate, true);
        }

        public static void TickManager(int now)
        {
            if (!EmpireCore.EmpireActive || HideoutManager.instance == null) return;
            SetupGroups();

            if (current != null)
            {
                current.Tick(now);
                return;
            }

            Ped p = Player;
            if (!EmpireCore.PlayerIsBoss || MindControl.HasChangedBody || p.IsDead) return;

            HideoutDef nearest = null;
            float best = float.MaxValue;
            foreach (HideoutDef h in Map.hideouts)
            {
                if (!HideoutManager.instance.IsKnown(h)) continue;
                float d = p.Position.DistanceTo(h.position);
                if (d < best) { best = d; nearest = h; }
            }
            if (nearest == null || best > 60f) return;

            InteriorDef idef = Map.GetInterior(nearest.interiorId);
            bool canGoIn = idef != null && !idef.unavailable;

            if (canGoIn && idef.inPlace && !p.IsInVehicle() && best < 40f)
            {
                // add-on MLO: an invisible wall can block its doorway; pushing against it with the room right behind lets Franklin through
                int mlo = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, idef.position.X, idef.position.Y, idef.position.Z);
                // already standing in the interior (the game has not attached Franklin to it yet): never push him further in
                bool alreadyIn = mlo != 0 && Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, p.Position.X, p.Position.Y, p.Position.Z) == mlo;
                bool nearDoor = mlo != 0 && !alreadyIn && NearMloDoor(p, nearest, false);
                if (mlo != 0 && Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, p) != mlo && nearDoor && TryPushThrough(p, mlo, true, now))
                    nextWalkInCheck = 0;
                if (now >= nextNearLog && best < 15f)
                {
                    nextNearLog = now + 5000;
                    List<DoorFinder.DoorFront> ways;
                    HideoutManager.DoorsNear.TryGetValue(nearest.id, out ways);
                    Logger.Log("FranklinEmpire: près de " + nearest.id + " à " + best.ToString("0.0") + " m, intérieur " + mlo + ", portes repérées " + (ways == null ? "-" : ways.Count.ToString()) + ", passage autorisé ici " + nearDoor, 1);
                }
            }

            if (canGoIn && idef.inPlace && !p.IsInVehicle() && best < 40f && now >= nextWalkInCheck)
            {
                // add-on MLO: Franklin walked in through the real door
                nextWalkInCheck = now + 500;
                int inside = Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, p);
                if (inside != 0 && inside == Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, idef.position.X, idef.position.Y, idef.position.Z))
                {
                    EnterIndoor(nearest, idef, true);
                    return;
                }
            }

            // the only way in is through a real door, pushed open (above): no key to press, no fade, no marker.
            // If the interior could not load (mods folder off), the hideout plays out in the street instead.
            if (!canGoIn && best < 35f && !p.IsInVehicle())
            {
                var v = new HideoutVisit(nearest, null);
                if (v.SetupOutdoor()) current = v;
            }
        }

        /// <summary>direction from each entrance towards its door (the closest wall), found once per session</summary>
        private static readonly Dictionary<string, Vector3> doorDirs = new Dictionary<string, Vector3>();
        private static int pushingSince;
        private static string pushingAt = "";

        private static Vector3 DoorDirection(HideoutDef h)
        {
            Vector3 dir;
            if (doorDirs.TryGetValue(h.id + "@" + (int)h.position.X + "," + (int)h.position.Y, out dir)) return dir;

            Vector3 from = h.position + new Vector3(0, 0, 1.0f);
            float bestD = 3f;
            dir = Vector3.Zero;
            for (int a = 0; a < 360; a += 15)
            {
                double r = a * System.Math.PI / 180;
                Vector3 d = new Vector3((float)System.Math.Cos(r), (float)System.Math.Sin(r), 0);
                RaycastResult hit = World.Raycast(from, from + d * 3f, IntersectFlags.Map | IntersectFlags.Objects, Player);
                if (!hit.DidHit) continue;
                float dist = hit.HitPosition.DistanceTo2D(from);
                if (dist < bestD) { bestD = dist; dir = d; }
            }
            if (dir != Vector3.Zero) doorDirs[h.id + "@" + (int)h.position.X + "," + (int)h.position.Y] = dir;
            return dir;
        }

        /// <summary>true when Franklin, on foot, keeps walking against a door of this hideout (its entrance or any real door nearby)</summary>
        private static bool WalksIntoDoor(Ped p, HideoutDef h, int now, int holdMs)
        {
            if (now < noEntryUntil || p.IsAiming || p.IsShooting || p.IsRagdoll)
            {
                if (pushingAt == h.id) pushingAt = "";
                return false;
            }

            // the closest way in: the entrance point, or one of the real doors found around the building
            Vector3 spot = h.position, dir = Vector3.Zero;
            float d = p.Position.DistanceTo2D(h.position);
            bool atEntrance = true;
            List<DoorFinder.DoorFront> doors;
            if (HideoutManager.DoorsNear.TryGetValue(h.id, out doors))
            {
                foreach (DoorFinder.DoorFront df in doors)
                {
                    float dd = p.Position.DistanceTo2D(df.position);
                    if (dd < d) { d = dd; spot = df.position; dir = df.toDoor; atEntrance = false; }
                }
            }
            if (d > 1.6f || System.Math.Abs(p.Position.Z - spot.Z) > 3f)
            {
                if (pushingAt == h.id) pushingAt = "";
                return false;
            }
            if (atEntrance) dir = DoorDirection(h);

            Vector3 fwd = p.ForwardVector; fwd.Z = 0;
            bool moving = p.Speed > 0.2f || Game.IsControlPressed(Control.MoveUpOnly) || Game.IsControlPressed(Control.MoveDownOnly) ||
                          Game.IsControlPressed(Control.MoveLeftOnly) || Game.IsControlPressed(Control.MoveRightOnly);
            bool facingDoor = dir == Vector3.Zero || (fwd.Length() > 0.1f && Vector3.Dot(Vector3.Normalize(fwd), dir) > 0.6f);

            if (!moving || !facingDoor)
            {
                if (pushingAt == h.id) pushingAt = "";
                GTA.UI.Screen.ShowHelpTextThisFrame("Avance vers la porte pour entrer : " + h.building);
                return false;
            }
            if (pushingAt != h.id) { pushingAt = h.id; pushingSince = now; return false; }
            if (now - pushingSince < holdMs) return false;
            pushingAt = "";
            return true;
        }

        private static int pushStart;

        /// <summary>
        /// stepping through an invisible wall is only allowed in a real doorway of the add-on interior:
        /// outside, near the street side of one of its doors; inside, near the room side of it
        /// </summary>
        private static bool NearMloDoor(Ped p, HideoutDef h, bool fromInside)
        {
            List<DoorFinder.DoorFront> ways;
            if (!HideoutManager.DoorsNear.TryGetValue(h.id, out ways) || ways.Count == 0)
            {
                // no doorway detected for this building: any thin obstacle of it can be passed (checked in TryPushThrough)
                InteriorDef mlo = HideoutManager.instance.Map.GetInterior(h.interiorId);
                Vector3 c = mlo != null ? mlo.position : h.position;
                return p.Position.DistanceTo2D(c) < 30f || p.Position.DistanceTo2D(h.position) < 6f;
            }
            foreach (DoorFinder.DoorFront w in ways)
            {
                Vector3 spot = fromInside ? w.position + w.toDoor * 2.8f : w.position;
                if (p.Position.DistanceTo2D(spot) < (fromInside ? 2.8f : 2.2f) && System.Math.Abs(p.Position.Z - 1f - spot.Z) < 2f) return true;
            }
            return false;
        }

        /// <summary>
        /// Franklin pushes against something (door, invisible wall) and right behind it is the other side he wants:
        /// inside the add-on interior (goingIn) or outside of it. After a short push he steps through.
        /// </summary>
        private static bool TryPushThrough(Ped p, int interiorHandle, bool goingIn, int now)
        {
            bool input = Game.IsControlPressed(Control.MoveUpOnly) || Game.IsControlPressed(Control.MoveDownOnly) ||
                         Game.IsControlPressed(Control.MoveLeftOnly) || Game.IsControlPressed(Control.MoveRightOnly);
            if (!input || p.Speed > 1.6f || p.IsAiming || p.IsRagdoll || p.IsJumping || p.IsClimbing || p.IsInVehicle())
            {
                pushStart = 0;
                return false;
            }
            if (pushStart == 0) { pushStart = now; return false; }
            GTA.UI.Screen.ShowHelpTextThisFrame(goingIn ? "Continue d'avancer pour entrer" : "Continue d'avancer pour sortir");
            if (now - pushStart < 500) return false;

            Vector3 fwd = p.ForwardVector; fwd.Z = 0;
            if (fwd.Length() < 0.1f) return false;
            fwd.Normalize();
            float feet = p.Position.Z - 1f;

            // a spot on the other side (in front, a little left or right), on the same floor, inside the interior (or outside of it)
            string why = "aucun sol";
            foreach (float angle in new[] { 0f, -20f, 20f, -35f, 35f })
            {
                double rad = angle * System.Math.PI / 180;
                var dir = new Vector3((float)(fwd.X * System.Math.Cos(rad) - fwd.Y * System.Math.Sin(rad)), (float)(fwd.X * System.Math.Sin(rad) + fwd.Y * System.Math.Cos(rad)), 0);
                foreach (float dist in new[] { 1.0f, 1.5f, 2.0f, 2.6f, 3.3f, 4.0f })
                {
                    Vector3 probe = p.Position + dir * dist;
                    RaycastResult down = World.Raycast(new Vector3(probe.X, probe.Y, feet + 1.4f), new Vector3(probe.X, probe.Y, feet - 1.5f), IntersectFlags.Map, p);
                    if (!down.DidHit) continue;
                    float gz = down.HitPosition.Z;
                    if (System.Math.Abs(gz - feet) > 1.2f) { why = "pas le même étage"; continue; }
                    Vector3 g = new Vector3(probe.X, probe.Y, gz);
                    int at = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, g.X, g.Y, g.Z + 1f);
                    if (goingIn ? at != interiorHandle : at != 0) { why = "pas dans l'intérieur (" + at + " au lieu de " + interiorHandle + ")"; continue; }
                    // room for his body there (doors are objects: an open door leaf must not stop him)
                    if (World.RaycastCapsule(g + new Vector3(0, 0, 0.5f), g + new Vector3(0, 0, 1.6f), 0.3f, IntersectFlags.Map, p).DidHit) { why = "pas de place"; continue; }

                    pushStart = 0;
                    float heading = p.Heading;
                    p.PositionNoOffset = g + new Vector3(0, 0, 0.05f);
                    p.Heading = heading;
                    Logger.Log("FranklinEmpire: passage " + (goingIn ? "vers l'intérieur" : "vers la rue") + " à " + g, 1);
                    return true;
                }
            }
            if (now >= nextPushLog)
            {
                nextPushLog = now + 3000;
                Logger.Log("FranklinEmpire: passage refusé à " + p.Position + " (" + why + ")", 1);
            }
            return false;
        }

        private static int nextPushLog, nextNearLog;

        private static Color OwnerColor(Gang o)
        {
            return o == null ? Color.FromArgb(200, 210, 210, 210) : o.isPlayerOwned ? Color.FromArgb(200, 70, 210, 90) : Color.FromArgb(200, 235, 60, 50);
        }

        /// <summary>a wide ring on the ground plus a bouncing arrow above it: easy to spot from a distance</summary>
        private static void DrawEntrance(Vector3 pos, Color color)
        {
            // drawn on the real ground under the point (stored points are at ground level; older ones may be at body height)
            Vector3 baseP = pos;
            float gz;
            if (World.GetGroundHeight(pos + new Vector3(0, 0, 1.5f), out gz, GetGroundHeightMode.Normal) && System.Math.Abs(gz - pos.Z) < 3f) baseP.Z = gz;
            else baseP.Z = pos.Z - 0.5f;

            World.DrawMarker(MarkerType.VerticalCylinder, baseP + new Vector3(0, 0, 0.03f), Vector3.Zero, Vector3.Zero,
                new Vector3(1.8f, 1.8f, 0.6f), color, false, false, false, null, null, false);
            World.DrawMarker(MarkerType.ChevronUpx1, baseP + new Vector3(0, 0, 2.3f), Vector3.Zero, new Vector3(180f, 0, 0),
                new Vector3(0.8f, 0.8f, 0.8f), Color.FromArgb(235, color.R, color.G, color.B), true, true, false, null, null, false);
        }

        /// <summary>standing on an entrance ring: horizontal distance, whatever the height of the stored point</summary>
        private static bool OnRing(Vector3 player, Vector3 ring, float radius = 2.0f)
        {
            return player.DistanceTo2D(ring) < radius && System.Math.Abs(player.Z - ring.Z) < 3f;
        }

        public static void AbortCurrent()
        {
            if (current != null) current.End(true);
        }

        #endregion

        #region entering / leaving

        private static int nextWalkInCheck;
        private static bool exitTipShown;

        private static void EnterIndoor(HideoutDef h, InteriorDef idef, bool walkedIn = false)
        {
            var v = new HideoutVisit(h, idef);
            v.walkedIn = walkedIn;
            string error;
            if (v.LoadAndTeleport(out error))
            {
                current = v;
                v.SetupContent();
                if (!walkedIn)
                {
                    GTA.UI.Screen.FadeIn(600);
                    if (!exitTipShown) { exitTipShown = true; Notification.Show("Pour ressortir, reviens là où tu es entré."); }
                }
                return;
            }
            if (walkedIn)
            {
                // inside the building but the interior is not usable yet: simply try again a bit later
                nextWalkInCheck = Game.GameTime + 10000;
                Logger.Log("FranklinEmpire: walk-in " + idef.id + " not ready: " + error, 2);
                return;
            }

            // interior not usable in story mode: remember it for this session and fall back to the outdoor version
            idef.unavailable = true;
            idef.lastCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " ÉCHEC : " + error;
            HideoutManager.instance.MarkMapDirty();
            Logger.Log("FranklinEmpire: interior " + idef.id + " failed: " + error, 1);
            GTA.UI.Screen.FadeIn(400);
            Notification.Show("~o~Impossible d'entrer~s~ : l'intérieur « " + idef.label + " » ne se charge pas. La planque reste accessible dehors.");

            var outdoor = new HideoutVisit(h, null);
            if (outdoor.SetupOutdoor()) current = outdoor;
        }

        private bool LoadAndTeleport(out string error)
        {
            error = "";
            Ped p = Player;
            if (!walkedIn)
            {
                GTA.UI.Screen.FadeOut(500);
                Script.Wait(600);
            }

            foreach (string ipl in interior.ipls) Function.Call(Hash.REQUEST_IPL, ipl);

            for (int i = 0; i < 30 && interiorHandle == 0; i++)
            {
                interiorHandle = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, interior.position.X, interior.position.Y, interior.position.Z);
                if (interiorHandle == 0) Script.Wait(100);
            }
            if (interiorHandle == 0) { error = "intérieur introuvable aux coordonnées (IPL non chargé)"; return false; }

            Function.Call(Hash.PIN_INTERIOR_IN_MEMORY, interiorHandle);
            bool ready = false;
            for (int i = 0; i < 60 && !ready; i++)
            {
                ready = Function.Call<bool>(Hash.IS_INTERIOR_READY, interiorHandle);
                if (!ready) Script.Wait(100);
            }
            if (!ready) { error = "intérieur jamais prêt (6 s)"; return false; }

            foreach (string s in interior.allEntitySets) Function.Call(Hash.DEACTIVATE_INTERIOR_ENTITY_SET, interiorHandle, s);
            foreach (string s in def.interiorSets) Function.Call(Hash.ACTIVATE_INTERIOR_ENTITY_SET, interiorHandle, s);
            foreach (SetTint t in def.interiorTints) Function.Call(Hash.SET_INTERIOR_ENTITY_SET_TINT_INDEX, interiorHandle, t.entitySet, t.tint);
            Function.Call(Hash.REFRESH_INTERIOR, interiorHandle);

            Vector3 target = interior.verified ? interior.spawnPosition : interior.position;
            if (interior.inPlace && !interior.verified)
            {
                // an MLO centre can sit between two floors: stand on the floor just below it
                Function.Call(Hash.REQUEST_COLLISION_AT_COORD, target.X, target.Y, target.Z);
                Script.Wait(200);
                float gz;
                if (World.GetGroundHeight(target + new Vector3(0, 0, 1.5f), out gz, GetGroundHeightMode.Normal) && target.Z - gz < 6f) target.Z = gz + 0.05f;
            }
            if (walkedIn)
            {
                if (interior.spawnPosition == Vector3.Zero) interior.spawnPosition = def.position;
            }
            else
            {
                Function.Call(Hash.REQUEST_COLLISION_AT_COORD, target.X, target.Y, target.Z);
                p.PositionNoOffset = target;
                Script.Wait(700);
            }

            int at = Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, p);
            if (at != interiorHandle)
            {
                Script.Wait(1000);
                at = Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, p);
            }
            if (at != interiorHandle)
            {
                if (!walkedIn) p.PositionNoOffset = def.position;
                error = "le joueur n'est pas dans l'intérieur après téléportation";
                return false;
            }

            interior.slots.RemoveAll(s => s.DistanceTo2D(interior.spawnPosition) < MIN_DIST_FROM_ENTRANCE);
            if (!interior.verified || interior.slots.Count < 8)
            {
                // first visit: find a real walkable spot and furniture slots inside, then save them
                Vector3 safe;
                if (World.GetSafePositionForPed(target, out safe, GetSafePositionFlags.UseFloodFill))
                {
                    if (safe.DistanceTo(target) < 15f && InteriorAt(safe) == interiorHandle)
                    {
                        interior.spawnPosition = safe;
                        if (!walkedIn) p.PositionNoOffset = safe;
                    }
                }
                if (interior.spawnPosition == Vector3.Zero || InteriorAt(interior.spawnPosition) != interiorHandle)
                    interior.spawnPosition = walkedIn ? p.Position : target;

                interior.slots = FindSlots(interior.spawnPosition, 16, 16f, true);
                interior.verified = interior.slots.Count >= 8;
                interior.lastCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + (interior.verified ? " OK" : " intérieur chargé mais peu d'emplacements") + " (" + interior.slots.Count + " emplacements)";
                HideoutManager.instance.MarkMapDirty();
            }

            exitPoint = interior.spawnPosition;
            slots.AddRange(interior.slots);
            return true;
        }

        private bool SetupOutdoor()
        {
            def.outdoorSlots.RemoveAll(s => s.DistanceTo2D(def.position) < MIN_DIST_FROM_ENTRANCE);
            if (def.outdoorSlots.Count < 6)
            {
                def.outdoorSlots = FindSlots(def.position, 12, 15f, false);
                if (def.outdoorSlots.Count < 3) return false; // area not streamed yet; try again later
                HideoutManager.instance.MarkMapDirty();
            }
            exitPoint = def.position;
            slots.AddRange(def.outdoorSlots);
            SetupContent();
            return true;
        }

        private int InteriorAt(Vector3 v)
        {
            return Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, v.X, v.Y, v.Z);
        }

        public const float MIN_DIST_FROM_ENTRANCE = 4f;

        /// <summary>
        /// free floor spots around a centre (the entrance), never closer than MIN_DIST_FROM_ENTRANCE.
        /// Pass 1 uses the game's walkable surface; pass 2 samples the floor and checks with rays that the spot is free and reachable.
        /// </summary>
        private List<Vector3> FindSlots(Vector3 centre, int wanted, float maxDist, bool inside)
        {
            var result = new List<Vector3>();
            var rnd = RandoMath.CachedRandom;
            float minDist = MIN_DIST_FROM_ENTRANCE;
            GetSafePositionFlags flags = inside ? GetSafePositionFlags.UseFloodFill : (GetSafePositionFlags.NotInterior | GetSafePositionFlags.NotWater);

            for (int attempt = 0; attempt < 150 && result.Count < wanted; attempt++)
            {
                double ang = rnd.NextDouble() * System.Math.PI * 2;
                float dist = minDist + (float)rnd.NextDouble() * (maxDist - minDist);
                Vector3 cand = centre + new Vector3((float)System.Math.Cos(ang) * dist, (float)System.Math.Sin(ang) * dist, 0.5f);
                Vector3 q;
                if (!World.GetSafePositionForPed(cand, out q, flags)) continue;
                TryAddSlot(result, centre, q, minDist, maxDist, inside);
            }

            // fallback: walk rings around the centre and keep floor points that are free and in direct reach
            for (float r = minDist; r <= maxDist && result.Count < wanted; r += 1.5f)
            {
                int start = rnd.Next(360);
                for (int a = 0; a < 360 && result.Count < wanted; a += 24)
                {
                    double rad = (start + a) * System.Math.PI / 180;
                    Vector3 cand = centre + new Vector3((float)System.Math.Cos(rad) * r, (float)System.Math.Sin(rad) * r, 0);
                    float z;
                    if (!World.GetGroundHeight(cand + new Vector3(0, 0, 1.5f), out z, GetGroundHeightMode.Normal)) continue;
                    Vector3 q = new Vector3(cand.X, cand.Y, z);
                    if (!PathIsClear(centre, q)) continue;
                    TryAddSlot(result, centre, q, minDist, maxDist, inside);
                }
            }
            return result;
        }

        private void TryAddSlot(List<Vector3> result, Vector3 centre, Vector3 q, float minDist, float maxDist, bool inside)
        {
            if (q == Vector3.Zero || System.Math.Abs(q.Z - centre.Z) > (inside ? 2.5f : 5f)) return;
            float d = q.DistanceTo2D(centre);
            if (d < minDist || d > maxDist + 3f) return;
            if (inside && InteriorAt(q) != interiorHandle) return;
            if (!inside && InteriorAt(q) != 0) return;
            if (result.Exists(r => r.DistanceTo2D(q) < 2.2f)) return;
            // nothing standing there already (furniture, machines)
            RaycastResult body = World.RaycastCapsule(q + new Vector3(0, 0, 0.4f), q + new Vector3(0, 0, 1.6f), 0.35f, IntersectFlags.Map | IntersectFlags.Objects, Player);
            if (body.DidHit) return;
            result.Add(q);
        }

        private bool PathIsClear(Vector3 from, Vector3 to)
        {
            RaycastResult ray = World.Raycast(from + new Vector3(0, 0, 1.0f), to + new Vector3(0, 0, 1.0f), IntersectFlags.Map | IntersectFlags.Objects, Player);
            return !ray.DidHit;
        }

        private void Leave()
        {
            Ped p = Player;
            GTA.UI.Screen.FadeOut(500);
            Script.Wait(600);

            Vector3 outside = def.position;
            p.PositionNoOffset = outside;
            // facing the street, back to the door
            Vector3 dir = DoorDirection(def);
            if (dir != Vector3.Zero) p.Heading = HeadingTowards(outside, outside - dir);
            noEntryUntil = Game.GameTime + 4000;
            int i = 0;
            foreach (Ped r in recruits)
            {
                if (r.Exists() && r.IsAlive) r.PositionNoOffset = outside + new Vector3(1.2f + i, 1.0f, 0);
                i++;
            }

            End(false);
            Script.Wait(300);
            GTA.UI.Screen.FadeIn(600);
        }

        /// <summary>deletes everything spawned for the visit</summary>
        public void End(bool aborted)
        {
            if (searching != null) Player.Task.ClearAll();

            foreach (Prop pr in props) if (pr != null && pr.Exists()) pr.Delete();
            foreach (List<Prop> list in contentProps.Values) foreach (Prop pr in list) if (pr != null && pr.Exists()) pr.Delete();
            props.Clear();
            contentProps.Clear();
            containerProps.Clear();

            foreach (Ped n in npcs)
            {
                if (n == null || !n.Exists()) continue;
                if (recruits.Contains(n) && n.IsAlive) n.MarkAsNoLongerNeeded();
                else n.Delete();
            }
            npcs.Clear();

            EndAmbience();

            if (indoor && interiorHandle != 0)
            {
                if (aborted && Player.Exists() && Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, Player) == interiorHandle)
                {
                    Player.PositionNoOffset = def.position;
                }
                Function.Call(Hash.UNPIN_INTERIOR, interiorHandle);
            }

            if (current == this) current = null;
        }

        #endregion

        #region content and gang members

        /// <summary>a free spot for this visit; false when there are none left (then nothing is spawned rather than at the entrance)</summary>
        private bool TrySlot(int i, out Vector3 spot)
        {
            spot = Vector3.Zero;
            if (i < 0 || i >= slots.Count) return false;
            spot = slots[i];
            return true;
        }

        private void ShuffleSlots()
        {
            var rnd = RandoMath.CachedRandom;
            for (int i = slots.Count - 1; i > 0; i--)
            {
                int j = rnd.Next(i + 1);
                Vector3 t = slots[i]; slots[i] = slots[j]; slots[j] = t;
            }
        }

        private void SetupContent()
        {
            RefreshGroupRelations();
            int now = Game.GameTime;

            ShuffleSlots();
            Vector3 spot;

            if (ours)
            {
                playerState = EmpireCore.Data.GetPlayerHideout(def.id);
                // the office is a desk or table the mapping already has (the mod adds no furniture of its own)
                List<Prop> deskArea = MloFurniture(false);
                Prop desk = PickDesk(deskArea);
                if (desk != null)
                {
                    deskCentre = desk.Position;
                    deskHasChair = FindChair(desk, deskArea) != null;
                    managementPoint = DeskStandPoint(desk, deskArea);
                }
                else
                {
                    // no real desk in this mapping: the office is the free floor spot closest to the middle of the room
                    Vector3 middle = indoor && interior != null ? interior.position : def.position;
                    managementPoint = exitPoint + new Vector3(2.5f, 0, 0);
                    float best = float.MaxValue;
                    foreach (Vector3 sl in slots)
                    {
                        float dm = sl.DistanceTo2D(middle);
                        if (sl.DistanceTo2D(exitPoint) < MIN_DIST_FROM_ENTRANCE || System.Math.Abs(sl.Z - middle.Z) > 2.5f) continue;
                        if (dm < best) { best = dm; managementPoint = sl; }
                    }
                    deskCentre = managementPoint + new Vector3(0, 1f, 0);
                    deskHasChair = false;
                }
                SpawnProp(new[] { "prop_office_desk_01", "prop_table_03", "prop_box_wood05a" }, managementPoint, true);
                int members = playerState.securityLevel + (def.isMain ? 1 : 0);
                for (int i = 0; i < members; i++) if (TrySlot(1 + i, out spot)) SpawnNpc(owner, spot, true);
                SetupAmbience(1 + members);
                RemoveClippingProps();
                AssignSeats();
                // the closest one welcomes the boss
                Ped first = npcs.Find(n => n.Exists() && !seated.ContainsKey(n));
                if (first != null) { greetedAt[first] = now; Greet(first, now); }
                GTA.UI.Screen.ShowSubtitle("~g~" + def.building + "~s~ : tes hommes sont là. Va " + (desk != null ? "au bureau" : "à la flèche verte") + " pour gérer la planque.", 5000);
                Logger.Log("FranklinEmpire: " + def.id + " gestion " + (desk != null ? "sur le meuble " + desk.Model.Hash : "sans meuble (aucune table trouvée)"), 1);
                return;
            }

            state = HideoutContent.GetOrCreateState(def, owner);

            // containers first (they matter most), then gang members in the remaining spots
            // what can be searched is the mapping's own furniture (crates, cabinets, tables); free floor spots only if it has too little
            int used = 0;
            List<Prop> furniture = MloFurniture();
            int fi = 0;
            foreach (ContainerState c in state.containers)
            {
                Vector3 at;
                if (fi < furniture.Count) at = furniture[fi++].Position;
                else
                {
                    if (!TrySlot(used, out spot)) break;
                    used++;
                    at = spot;
                }
                containerSpots[c.index] = at;
                if (!c.hidden) SpawnContainer(c);
            }
            hiddenRevealed = AllVisibleEmpty();
            if (hiddenRevealed) foreach (ContainerState c in state.containers) if (c.hidden && containerSpots.ContainsKey(c.index)) SpawnContainer(c);

            // who is home today?
            string message;
            int count = DecideOccupants(out message);
            for (int i = 0; i < count; i++)
            {
                if (!TrySlot(used + i, out spot)) break;
                if (SpawnNpc(owner, spot, false) != null) spawnedEnemies++;
            }
            SpawnDecor(used + count);
            mood = spawnedEnemies > 0 ? Mood.calm : Mood.empty;
            SetupAmbience(used + count + 4);
            RemoveClippingProps();
            AssignSeats();
            nextChatter = now + 6000;
            GTA.UI.Screen.ShowSubtitle(message, 6000);
        }

        private int DecideOccupants(out string message)
        {
            var rnd = RandoMath.CachedRandom;
            if (owner == null)
            {
                message = "La planque est ~c~abandonnée~s~. Il reste peut-être quelque chose.";
                return 0;
            }
            if (state.guardsBackAtTicks > DateTime.UtcNow.Ticks)
            {
                message = "Personne : les " + owner.name + " ne sont pas encore revenus.";
                return 0;
            }

            int sec = def.securityLevel;
            int absent = sec <= 0 ? 80 : sec == 1 ? 40 : sec == 2 ? 20 : 5;
            int baseCount = sec <= 0 ? 1 : sec == 1 ? rnd.Next(1, 3) : sec == 2 ? rnd.Next(2, 4) : rnd.Next(3, 6);
            if (def.size == HideoutSize.large) baseCount++;

            int r = rnd.Next(100);
            if (r < absent)
            {
                message = "Personne en vue… pour l'instant.";
                return 0;
            }
            if (sec <= 2 && r < absent + 12)
            {
                party = true;
                message = "Les " + owner.name + " font la fête. Ils ont l'air distraits.";
                return baseCount + 2;
            }
            if (r < absent + 25)
            {
                meeting = true;
                message = "Réunion en cours chez les " + owner.name + ". L'endroit est plein.";
                return baseCount + 1;
            }
            message = sec >= 3 ? "Les lieux sont gardés par les " + owner.name + "." : "Des membres des " + owner.name + " traînent ici.";
            return baseCount;
        }

        private bool AllVisibleEmpty()
        {
            foreach (ContainerState c in state.containers)
            {
                if (!c.hidden && (c.items.Count > 0)) return false;
            }
            return state.containers.Exists(c => c.hidden);
        }

        private bool IsAvailable(ContainerState c)
        {
            return !c.hidden || hiddenRevealed;
        }

        private void SpawnContainer(ContainerState c)
        {
            Vector3 pos = containerSpots[c.index];
            Prop prop = SpawnProp(HideoutContent.Kinds[c.type].props, pos, true);
            if (prop != null) containerProps[c.index] = prop;
            RefreshContentProp(c);
        }

        /// <summary>open surfaces show their items right away; closed furniture must be searched first</summary>
        private static bool IsLaidOut(ContainerState c)
        {
            return c.searched || c.type == ContainerType.table || c.type == ContainerType.reserve;
        }

        private void RefreshContentProp(ContainerState c)
        {
            List<Prop> old;
            if (contentProps.TryGetValue(c.index, out old))
            {
                foreach (Prop pr in old) if (pr != null && pr.Exists()) pr.Delete();
                contentProps.Remove(c.index);
            }
            if (c.items.Count == 0 || c.locked || !IsLaidOut(c)) return;

            var list = new List<Prop>();
            Prop furniture;
            containerProps.TryGetValue(c.index, out furniture);
            float[] spread = { 0f, -0.28f, 0.28f, 0.14f };

            for (int i = 0; i < c.items.Count && i < spread.Length; i++)
            {
                Vector3 pos;
                bool onTop = false;
                if (furniture != null && furniture.Exists())
                {
                    var dims = furniture.Model.Dimensions;
                    Vector3 size = dims.Item2 - dims.Item1;
                    if (size.Z <= 1.3f)
                    {
                        // on the surface, spread along the longest side
                        float along = spread[i] * System.Math.Max(size.X, size.Y);
                        Vector3 local = size.X >= size.Y ? new Vector3(along, 0, dims.Item2.Z + 0.02f) : new Vector3(0, along, dims.Item2.Z + 0.02f);
                        pos = furniture.GetOffsetPosition(local);
                        onTop = true;
                    }
                    else
                    {
                        // tall furniture (cabinet, locker): laid on the floor in front of it
                        pos = furniture.Position + furniture.ForwardVector * 0.75f + furniture.RightVector * spread[i] * 1.5f;
                    }
                }
                else
                {
                    pos = containerSpots[c.index] + new Vector3(spread[i] * 1.5f, 0.6f, 0);
                }

                Prop item = SpawnProp(HideoutContent.ContentProps(c.items[i]), pos, false, !onTop);
                list.Add(item);
            }
            contentProps[c.index] = list;
        }

        /// <summary>true = the interiors stay exactly as their authors made them (no prop of the mod at all): user's choice 2026-12-10</summary>
        public static bool NoCustomProps = true;

        /// <summary>
        /// furniture the mapping itself placed in this interior (not the mod's), big enough to be a crate, cabinet or table,
        /// away from the entrance and spread out (one per piece), nearest first
        /// </summary>
        private List<Prop> MloFurniture(bool spread = true)
        {
            var list = new List<Prop>();
            foreach (Prop pr in World.GetNearbyProps(exitPoint, 30f))
            {
                if (pr == null || !pr.Exists() || props.Contains(pr)) continue;
                if (indoor && Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, pr.Handle) != interiorHandle) continue;
                var dims = pr.Model.Dimensions;
                Vector3 s = dims.Item2 - dims.Item1;
                float foot = System.Math.Max(s.X, s.Y), thin = System.Math.Min(s.X, s.Y);
                if (s.Z < 0.35f || s.Z > 2.3f || foot < 0.45f || foot > 3.5f || thin < 0.3f) continue; // not clutter, not walls, not doors
                if (pr.Position.DistanceTo2D(exitPoint) < MIN_DIST_FROM_ENTRANCE) continue;
                if (spread && list.Exists(o => o.Position.DistanceTo(pr.Position) < 1.5f)) continue;
                list.Add(pr);
            }
            list.Sort((a, b) => a.Position.DistanceTo(exitPoint).CompareTo(b.Position.DistanceTo(exitPoint)));
            return list;
        }

        /// <summary>
        /// the mapping's real desk: a flat top at desk height with a chair next to it scores best (an office desk),
        /// then the right height and width; a bare kitchen counter or a low coffee table scores low
        /// </summary>
        private static Prop PickDesk(List<Prop> furniture)
        {
            Prop best = null;
            float bestScore = 0f;
            foreach (Prop pr in furniture)
            {
                Vector3 s = Size(pr);
                float foot = System.Math.Max(s.X, s.Y), depth = System.Math.Min(s.X, s.Y);
                if (s.Z < 0.6f || s.Z > 1.1f || foot < 0.9f || foot > 3.2f || depth < 0.45f || depth > 1.4f) continue;
                float score = 1f;
                if (s.Z >= 0.7f && s.Z <= 0.85f) score += 2f;              // desk height
                if (foot >= 1.2f && foot <= 2.4f) score += 1.5f;           // desk width
                if (FindChair(pr, furniture) == null) continue;            // a real desk has its chair (no stairs, counters or crates)
                score += 4f;
                if (score > bestScore) { bestScore = score; best = pr; }
            }
            return best;
        }

        private static Vector3 Size(Prop pr)
        {
            var dims = pr.Model.Dimensions;
            return dims.Item2 - dims.Item1;
        }

        /// <summary>a chair (small, seat-high) within reach of the desk</summary>
        private static Prop FindChair(Prop desk, List<Prop> furniture)
        {
            Prop chair = null;
            float bestD = 1.6f;
            foreach (Prop c in furniture)
            {
                if (c == desk) continue;
                Vector3 s = Size(c);
                float foot = System.Math.Max(s.X, s.Y);
                if (s.Z < 0.7f || s.Z > 1.35f || foot > 0.9f) continue;
                float d = c.Position.DistanceTo2D(desk.Position);
                if (d < bestD) { bestD = d; chair = c; }
            }
            return chair;
        }

        /// <summary>where the boss stands to use the desk: at its chair, or on its free long side facing the room</summary>
        private Vector3 DeskStandPoint(Prop desk, List<Prop> furniture)
        {
            Prop chair = FindChair(desk, furniture);
            Vector3 c = desk.Position;
            if (chair != null) return new Vector3(chair.Position.X, chair.Position.Y, c.Z);
            Vector3 s = Size(desk);
            Vector3 side = s.X >= s.Y ? desk.ForwardVector : desk.RightVector;   // perpendicular to the long edge
            float reach = System.Math.Min(s.X, s.Y) / 2f + 0.6f;
            foreach (Vector3 dir in new[] { side, -side })
            {
                Vector3 p = c + dir * reach;
                if (!World.Raycast(c + new Vector3(0, 0, 0.9f), p + new Vector3(0, 0, 0.9f), IntersectFlags.Map, desk).DidHit) return p;
            }
            return c + side * reach;
        }

        /// <summary>
        /// every prop the mod placed must stand fully inside the room: turned a quarter at a time until it no longer goes through
        /// a wall or out of the interior, otherwise removed (with the seats on it). Items laid on removed furniture go to the floor.
        /// </summary>
        private void RemoveClippingProps()
        {
            var removed = new List<Vector3>();
            foreach (Prop pr in props.ToArray())
            {
                if (pr == null || !pr.Exists()) continue;
                if (Fits(pr)) continue;
                float h0 = pr.Heading;
                bool ok = false;
                for (int k = 1; k < 4 && !ok; k++) { pr.Heading = h0 + 90f * k; ok = Fits(pr); }
                if (ok) continue;
                removed.Add(pr.Position);
                props.Remove(pr);
                pr.Delete();
            }
            if (removed.Count == 0) return;

            seats.RemoveAll(s => removed.Exists(r => r.DistanceTo(s.pos) < 2.0f));
            foreach (int index in new List<int>(containerProps.Keys))
            {
                Prop f = containerProps[index];
                if (f != null && f.Exists()) continue;
                containerProps.Remove(index);
                ContainerState c = state != null ? state.containers.Find(x => x.index == index) : null;
                if (c != null) RefreshContentProp(c);
            }
        }

        /// <summary>no wall between the prop's centre and its sides or corners, and it stands in the visited interior</summary>
        private bool Fits(Prop pr)
        {
            if (indoor && InteriorAt(pr.Position + new Vector3(0, 0, 0.3f)) != interiorHandle) return false;
            var dims = pr.Model.Dimensions;
            Vector3 min = dims.Item1, max = dims.Item2;
            float cx = (min.X + max.X) * 0.5f, cy = (min.Y + max.Y) * 0.5f;
            const float m = 0.04f;
            float[] heights = { min.Z + 0.2f, System.Math.Min(max.Z - 0.1f, min.Z + 0.9f) };
            foreach (float z in heights)
            {
                Vector3 c = pr.GetOffsetPosition(new Vector3(cx, cy, z));
                Vector3[] edges =
                {
                    new Vector3(min.X - m, cy, z), new Vector3(max.X + m, cy, z), new Vector3(cx, min.Y - m, z), new Vector3(cx, max.Y + m, z),
                    new Vector3(min.X - m, min.Y - m, z), new Vector3(max.X + m, min.Y - m, z), new Vector3(min.X - m, max.Y + m, z), new Vector3(max.X + m, max.Y + m, z),
                };
                foreach (Vector3 e in edges)
                {
                    RaycastResult hit = World.Raycast(c, pr.GetOffsetPosition(e), IntersectFlags.Map, pr);
                    if (hit.DidHit) return false;
                }
            }
            return true;
        }

        private Prop SpawnProp(string[] candidates, Vector3 pos, bool track, bool placeOnGround = true)
        {
            if (NoCustomProps) return null;
            foreach (string name in candidates)
            {
                Model m = new Model(name);
                if (!m.IsInCdImage || !m.IsValid) continue;
                if (!m.Request(1000)) continue;
                Prop prop = World.CreateProp(m, pos, false, placeOnGround);
                m.MarkAsNoLongerNeeded();
                if (prop == null) continue;
                prop.IsPositionFrozen = true;
                if (track) props.Add(prop);
                return prop;
            }
            return null;
        }

        /// <summary>what lies around in each gang's places (pure decor, on the spots left free)</summary>
        private static readonly Dictionary<string, string[]> GangDecor = new Dictionary<string, string[]>
        {
            { "Ballas", new[] { "prop_bong_01", "prop_boombox_01", "prop_beer_box_01", "prop_cs_cardbox_01" } },
            { "Families", new[] { "prop_bong_01", "prop_boombox_01", "prop_beer_box_01", "prop_bbq_1" } },
            { "Vagos", new[] { "prop_beer_box_01", "prop_boombox_01", "prop_wheel_01", "prop_cs_cardbox_01" } },
            { "Marabunta Grande", new[] { "prop_boombox_01", "prop_beer_box_01", "prop_cs_cardbox_01" } },
            { "The Lost MC", new[] { "prop_beer_box_01", "prop_wheel_01", "prop_toolchest_01", "prop_tool_box_04" } },
            { "Rednecks", new[] { "prop_barrel_01a", "prop_generator_03b", "prop_jerrycan_01a", "prop_beer_box_01" } },
            { "Kkangpae", new[] { "prop_ld_case_01", "prop_ld_suitcase_01", "prop_off_chair_01" } },
            { "Mafia arménienne", new[] { "prop_ld_suitcase_01", "prop_ld_case_01", "prop_off_chair_01" } },
        };

        /// <summary>a lab out in the countryside looks like one: generator, barrels, fuel cans, a work table</summary>
        private static readonly string[] LabCampDecor = { "prop_generator_03b", "prop_barrel_01a", "prop_jerrycan_01a", "prop_table_03", "prop_barrel_02a" };

        private void SpawnDecor(int firstSlot)
        {
            string[] themed = null;
            if (!indoor && EmpireLabs.IsLab(def)) themed = LabCampDecor;
            else if (owner != null) GangDecor.TryGetValue(owner.name, out themed);
            if (themed == null) return;

            int wanted = !indoor && EmpireLabs.IsLab(def) ? 4 : 3;
            Vector3 spot;
            for (int i = 0; i < wanted; i++)
            {
                if (!TrySlot(firstSlot + i, out spot)) break;
                Prop decor = SpawnProp(new[] { themed[(i + RandoMath.CachedRandom.Next(themed.Length)) % themed.Length], "prop_cs_cardbox_01" }, spot, true);
                if (decor != null) decor.Heading = (float)(RandoMath.CachedRandom.NextDouble() * 360);
            }
        }

        private static readonly Dictionary<string, string[]> Scenarios = new Dictionary<string, string[]>
        {
            { "Ballas", new[] { "WORLD_HUMAN_SMOKING_POT", "WORLD_HUMAN_HANG_OUT_STREET", "WORLD_HUMAN_DRUG_DEALER" } },
            { "Families", new[] { "WORLD_HUMAN_SMOKING_POT", "WORLD_HUMAN_HANG_OUT_STREET", "WORLD_HUMAN_DRINKING" } },
            { "Vagos", new[] { "WORLD_HUMAN_HANG_OUT_STREET", "WORLD_HUMAN_DRUG_DEALER", "WORLD_HUMAN_SMOKING" } },
            { "Marabunta Grande", new[] { "WORLD_HUMAN_DRUG_DEALER", "WORLD_HUMAN_LEANING", "WORLD_HUMAN_SMOKING" } },
            { "The Lost MC", new[] { "WORLD_HUMAN_DRINKING", "WORLD_HUMAN_SMOKING", "WORLD_HUMAN_PARTYING" } },
            { "Rednecks", new[] { "WORLD_HUMAN_DRINKING", "WORLD_HUMAN_AA_SMOKE", "WORLD_HUMAN_STAND_IMPATIENT" } },
            { "Kkangpae", new[] { "WORLD_HUMAN_STAND_MOBILE", "WORLD_HUMAN_GUARD_STAND", "WORLD_HUMAN_SMOKING" } },
            { "Mafia arménienne", new[] { "WORLD_HUMAN_STAND_IMPATIENT", "WORLD_HUMAN_STAND_MOBILE", "WORLD_HUMAN_SMOKING" } },
        };

        private string PickScenario(Gang g, bool guard)
        {
            if (guard) return "WORLD_HUMAN_GUARD_STAND";
            if (party) return RandoMath.RandomBool() ? "WORLD_HUMAN_PARTYING" : "WORLD_HUMAN_DRINKING";
            string[] list;
            if (g != null && Scenarios.TryGetValue(g.name, out list)) return RandoMath.RandomElement(list);
            return RandoMath.RandomElement(SpawnedGangMember.idleAnims);
        }

        private Ped SpawnNpc(Gang g, Vector3 pos, bool friendly)
        {
            if (g == null || g.memberVariations.Count == 0) return null;
            PotentialGangMember variation = RandoMath.RandomElement(g.memberVariations);
            Model m = new Model(variation.modelHash);
            if (!m.IsInCdImage || !m.Request(1500)) return null;

            Ped ped = World.CreatePed(m, pos, (float)(RandoMath.CachedRandom.NextDouble() * 360));
            m.MarkAsNoLongerNeeded();
            if (ped == null) return null;

            variation.SetPedAppearance(ped);
            int hp = 100 + RandoMath.Max(1, (int)(g.memberHealth * g.memberHealthMultiplier));
            ped.MaxHealth = hp;
            ped.Health = hp;
            ped.Armor = (int)(g.memberArmor * g.memberArmorMultiplier);
            ped.Accuracy = (int)(g.memberAccuracyLevel * g.memberAccuracyMultiplier);
            ped.IsPersistent = true;

            var guns = g.gangWeaponHashes.FindAll(w => w != WeaponHash.Unarmed);
            if (guns.Count == 0) guns.Add(WeaponHash.Pistol);
            ped.Weapons.Give(RandoMath.RandomElement(guns), 400, false, true);

            if (friendly)
            {
                ped.RelationshipGroup = g.relGroup;
            }
            else
            {
                ped.RelationshipGroup = calmGroup;
                ped.BlockPermanentEvents = true;
                Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, ped, 5, true);  // always fight
                Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, ped, 46, true); // fight armed peds when unarmed
            }

            bool guard = !friendly && def.securityLevel >= 3 && npcs.Count % 2 == 0 && !party;
            npcs.Add(ped);
            StartIdle(ped, g, guard);
            return ped;
        }

        /// <summary>what each gang member was doing, so he can go back to it after a greeting or a warning</summary>
        private readonly Dictionary<Ped, EmpireAnims.Act> activity = new Dictionary<Ped, EmpireAnims.Act>();
        private readonly Dictionary<Ped, Seat> seated = new Dictionary<Ped, Seat>();
        private readonly Dictionary<Ped, int> resumeAt = new Dictionary<Ped, int>();
        private readonly Dictionary<Ped, int> greetedAt = new Dictionary<Ped, int>();
        private readonly List<Seat> seats = new List<Seat>();

        private struct Seat { public Vector3 pos; public float heading; }

        private void StartIdle(Ped ped, Gang g, bool guard)
        {
            EmpireAnims.Act a;
            if (guard) a = EmpireAnims.Pick(EmpireAnims.Guard);
            else if (party) a = EmpireAnims.Pick(EmpireAnims.Party);
            else if (indoor && RandoMath.CachedRandom.Next(100) < 65) a = EmpireAnims.Pick(EmpireAnims.IndoorIdle);
            else a = new EmpireAnims.Act { name = "rue", scenario = PickScenario(g, false) };
            activity[ped] = a;
            EmpireAnims.Start(ped, a);
        }

        /// <summary>back to what he was doing (seat, animation or scenario)</summary>
        private void Resume(Ped ped)
        {
            if (ped == null || !ped.Exists() || ped.IsDead || mood == Mood.hostile) return;
            Seat s;
            if (seated.TryGetValue(ped, out s)) { EmpireAnims.Sit(ped, s.pos, s.heading); return; }
            EmpireAnims.Act a;
            if (activity.TryGetValue(ped, out a)) EmpireAnims.Start(ped, a);
            else ped.Task.StartScenarioInPlace("WORLD_HUMAN_HANG_OUT_STREET", 0, true);
        }

        /// <summary>after the lounge is built: one or two members take a seat on the couch</summary>
        private void AssignSeats()
        {
            if (seats.Count == 0 || party) return;
            var free = npcs.FindAll(n => n.Exists() && n.IsAlive && !seated.ContainsKey(n) &&
                (!activity.ContainsKey(n) || !System.Array.Exists(EmpireAnims.Guard, gd => gd == activity[n])));
            foreach (Seat s in seats)
            {
                if (free.Count == 0 || RandoMath.CachedRandom.Next(100) >= 70) continue;
                Ped n = RandoMath.RandomElement(free);
                free.Remove(n);
                seated[n] = s;
                EmpireAnims.Sit(n, s.pos, s.heading);
            }
        }

        /// <summary>own hideout: the crew looks up when the boss comes in, and nods when he walks past</summary>
        private void TickCrew(int now)
        {
            Ped p = Player;
            foreach (Ped n in npcs)
            {
                if (n == null || !n.Exists() || n.IsDead || recruits.Contains(n)) continue;
                int t;
                if (resumeAt.TryGetValue(n, out t) && now >= t) { resumeAt.Remove(n); Resume(n); continue; }
                if (!ours || resumeAt.ContainsKey(n) || seated.ContainsKey(n)) continue;
                if (n.Position.DistanceTo(p.Position) > 2.2f) continue;
                if (greetedAt.TryGetValue(n, out t) && now - t < 30000) continue;
                greetedAt[n] = now;
                Greet(n, now);
            }
        }

        private void Greet(Ped n, int now)
        {
            n.Task.ClearAll();
            n.Task.TurnTo(Player, 700);
            Script.Yield();
            EmpireAnims.Gesture(n, RandoMath.RandomElement(EmpireAnims.Greetings));
            Function.Call(Hash.PLAY_PED_AMBIENT_SPEECH_NATIVE, n, "GENERIC_HI", "SPEECH_PARAMS_FORCE", 0);
            resumeAt[n] = now + 3000;
        }

        #endregion

        #region tick

        private void Tick(int now)
        {
            Ped p = Player;
            if (!p.Exists() || p.IsDead || MindControl.HasChangedBody)
            {
                End(true);
                return;
            }
            if (indoor && p.Position.DistanceTo(exitPoint) > 150f) { End(true); return; }
            if (!indoor && p.Position.DistanceTo(def.position) > 75f) { End(false); return; }
            if (indoor && interior != null && interior.inPlace)
            {
                // add-on MLO: walking out through the real door ends the visit after a few seconds outside
                if (Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, p) != interiorHandle)
                {
                    if (outsideSince == 0) outsideSince = now;
                    else if (now - outsideSince > 4000 && p.Position.DistanceTo(exitPoint) > 10f) { End(false); return; }
                }
                else
                {
                    outsideSince = 0;
                    // an invisible wall in the doorway: push against it to step outside
                    if (searching == null && NearMloDoor(p, def, true) && TryPushThrough(p, interiorHandle, false, now)) outsideSince = now - 3500;
                }
            }

            TickAmbience();
            if (mood != Mood.hostile) TickCrew(now);

            if (searching != null)
            {
                TickSearch(now);
            }
            else
            {
                TickInteractions();
            }

            if (!ours && now >= nextReactionCheck)
            {
                nextReactionCheck = now + 250;
                TickReactions(now);
            }

            if (now >= nextChatter && (mood == Mood.calm || ours))
            {
                nextChatter = now + RandoMath.CachedRandom.Next(12000, 25000);
                var alive = npcs.FindAll(n => n.Exists() && n.IsAlive && !recruits.Contains(n));
                if (alive.Count > 0)
                {
                    Function.Call(Hash.PLAY_PED_AMBIENT_SPEECH_NATIVE, RandoMath.RandomElement(alive), "GENERIC_HOWS_IT_GOING", "SPEECH_PARAMS_FORCE", 0);
                }
            }
        }

        private void TickInteractions()
        {
            Ped p = Player;
            Vector3 pos = p.Position;

            if (indoor)
            {
                // no marker: the way out is where Franklin came in (the real door for add-on MLOs)
                if (pos.DistanceTo2D(exitPoint) > 3f) exitArmed = true;
                if (OnRing(pos, exitPoint, 1.8f))
                {
                    if (CanCapture)
                    {
                        GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT_SECONDARY~ Prendre le labo" + (walkedIn ? "" : "~n~~INPUT_CONTEXT~ Sortir"));
                        if (TryCaptureInput()) return;
                    }
                    else if (!walkedIn)
                    {
                        GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT~ Sortir");
                    }
                    if (!walkedIn && Game.IsControlJustPressed(Control.Context)) { Leave(); return; }
                    if (!walkedIn && exitArmed && p.Speed > 0.5f && pos.DistanceTo2D(exitPoint) < 0.9f) { Leave(); return; }
                    if (CanCapture) return;
                }
            }

            if (ours)
            {
                // the desk (when the mapping has a real one) is marked; but the place's tablet can be taken out anywhere inside
                bool atDesk = pos.DistanceTo(managementPoint) < 1.8f;
                World.DrawMarker(MarkerType.ChevronUpx1, managementPoint + new Vector3(0, 0, 1.3f), Vector3.Zero, new Vector3(180f, 0, 0),
                    new Vector3(0.35f, 0.35f, 0.35f), Color.FromArgb(160, 80, 200, 90), true, true, false, null, null, false);
                bool computer = atDesk && deskHasChair && def.isMain && !EmpireLabs.IsLab(def);
                if (atDesk) GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT~ " + (computer ? "Ordinateur du bureau" : "Gérer la planque"));
                else if (p.Speed < 0.3f) GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT~ Sortir la tablette de la planque");
                if (Game.IsControlJustPressed(Control.Context))
                {
                    if (atDesk)
                    {
                        // face the desk before working on it
                        Vector3 d = deskCentre - pos;
                        p.Heading = (float)(System.Math.Atan2(-d.X, d.Y) * 180.0 / System.Math.PI);
                    }
                    // the chair of the desk: Franklin sits there to use the headquarters' computer, and stands back up behind it
                    Vector3 fromDesk = managementPoint - deskCentre; fromDesk.Z = 0;
                    if (fromDesk.Length() < 0.1f) fromDesk = new Vector3(0, -1f, 0);
                    fromDesk.Normalize();
                    Vector3 cd = deskCentre - managementPoint;
                    EmpireScreen.SetSeat(computer, managementPoint, (float)(System.Math.Atan2(-cd.X, cd.Y) * 180.0 / System.Math.PI), managementPoint + fromDesk * 0.8f);
                    EmpireCore.instance.OpenPlayerHideoutMenu(this, computer);
                }
                return;
            }

            // outdoor lab: take it at its entrance once nobody defends it
            if (!indoor && CanCapture)
            {
                if (OnRing(pos, def.position, 3f))
                {
                    GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT_SECONDARY~ Prendre le labo");
                    if (TryCaptureInput()) return;
                }
            }

            ContainerState nearest = null;
            float best = float.MaxValue;
            foreach (ContainerState c in state.containers)
            {
                if (!IsAvailable(c) || !containerSpots.ContainsKey(c.index)) continue;
                Vector3 spot = containerSpots[c.index];
                float d = pos.DistanceTo(spot);
                if (d < 12f && (c.items.Count > 0 || c.locked))
                {
                    World.DrawMarker(MarkerType.UpsideDownCone, spot + new Vector3(0, 0, 1.3f), Vector3.Zero, Vector3.Zero,
                        new Vector3(0.35f, 0.35f, 0.35f), Color.FromArgb(220, 250, 205, 50), true, true, false, null, null, false);
                }
                if (d < best) { best = d; nearest = c; }
            }

            if (nearest == null || best > 1.7f) return;
            string label = HideoutContent.Kinds[nearest.type].label;

            if (nearest.items.Count == 0)
            {
                long left = nearest.restockAtTicks - DateTime.UtcNow.Ticks;
                string when = left > 0 ? " (de nouveau dans ~" + System.Math.Max(1, (int)TimeSpan.FromTicks(left).TotalMinutes) + " min)" : "";
                GTA.UI.Screen.ShowHelpTextThisFrame(Cap(label) + " est vide" + when + ".");
                return;
            }

            if (nearest.locked)
            {
                bool hasKey = EmpireCore.Data.inventory.Exists(s => s.itemId == "cle" && s.keyFor == def.id);
                GTA.UI.Screen.ShowHelpTextThisFrame(hasKey ? "~INPUT_CONTEXT~ Ouvrir " + label + " avec la clé" : "~INPUT_CONTEXT~ Forcer " + label + " (long et bruyant)");
                if (Game.IsControlJustPressed(Control.Context)) StartSearch(nearest, !hasKey);
                return;
            }

            if (IsLaidOut(nearest))
            {
                string next = Items.Describe(nearest.items[0]);
                GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT~ Prendre : " + next + (nearest.items.Count > 1 ? "  (" + nearest.items.Count + " objets)" : ""));
                if (Game.IsControlJustPressed(Control.Context)) StartPickup(nearest);
                return;
            }

            GTA.UI.Screen.ShowHelpTextThisFrame("~INPUT_CONTEXT~ Fouiller " + label);
            if (Game.IsControlJustPressed(Control.Context)) StartSearch(nearest, false);
        }

        private static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1); }

        #endregion

        #region searching

        private void StartSearch(ContainerState c, bool force)
        {
            Ped p = Player;
            int now = Game.GameTime;

            if (c.locked && !force)
            {
                EmpireCore.Data.TakeFromBag("cle", 1, def.id);
                c.locked = false;
                EmpireCore.Data.Save();
                RefreshContentProp(c);
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Bomb_Disarmed", "GTAO_Speed_Convoy_Soundset", false);
            }

            // being seen while rummaging is a provocation
            Ped watcher = FindWatcher(14f);
            if (watcher != null)
            {
                if (mood == Mood.warning || def.securityLevel >= 2) BecomeHostile("Ils t'ont vu fouiller !");
                else if (mood == Mood.calm) StartWarning(watcher);
            }
            if (force && AliveEnemies().Count > 0) BecomeHostile("Le bruit les a alertés !");

            forcing = force;
            searching = c;
            searchStart = now;
            healthAtSearchStart = p.Health;
            var kind = HideoutContent.Kinds[c.type];
            searchEnds = now + (int)((force ? HideoutContent.FORCE_SAFE_SECONDS : kind.searchSeconds) * 1000);

            picking = false;
            p.Task.ClearAll();
            p.Task.TurnTo(containerSpots[c.index], 600);
            Script.Wait(350); // finish turning to face it
            if (force) p.Task.StartScenarioInPlace(HideoutContent.FORCE_SAFE_SCENARIO, 0, true);
            else if (c.type == ContainerType.coffreFort && PlayLoopedAnim(p, "mini@safe_cracking", "dial_turn_clock_slow")) { }
            else if (IsLowContainer(c.type) && EmpireAnims.Loop(p, EmpireAnims.SearchLow)) { }
            else if (!IsLowContainer(c.type) && EmpireAnims.Loop(p, EmpireAnims.SearchStanding)) { }
            else p.Task.StartScenarioInPlace(kind.scenario, 0, true);
        }

        private bool picking;

        /// <summary>containers on the floor: Franklin kneels to search them</summary>
        private static bool IsLowContainer(ContainerType t)
        {
            return t == ContainerType.coffre || t == ContainerType.cartons || t == ContainerType.sacs || t == ContainerType.cache;
        }

        /// <summary>picks up the first item laid out on a piece of furniture (short animation; money is grabbed)</summary>
        private void StartPickup(ContainerState c)
        {
            Ped p = Player;
            int now = Game.GameTime;
            Ped watcher = FindWatcher(14f);
            if (watcher != null)
            {
                if (mood == Mood.warning || def.securityLevel >= 2) BecomeHostile("Ils t'ont vu se servir !");
                else if (mood == Mood.calm) StartWarning(watcher);
            }

            bool cash = c.items[0].itemId == "cash";
            picking = true;
            forcing = false;
            searching = c;
            searchStart = now;
            healthAtSearchStart = p.Health;
            searchEnds = now + (cash ? 1100 : 600);

            p.Task.ClearAll();
            p.Task.TurnTo(containerSpots[c.index], 400);
            if (cash && PlayLoopedAnim(p, "anim@heists@ornate_bank@grab_cash", "grab")) { }
            else p.Task.PlayAnimation("pickup_object", "pickup_low");
        }

        /// <summary>plays a looping animation if the game has it; false otherwise (the caller falls back to a scenario)</summary>
        private static bool PlayLoopedAnim(Ped p, string dict, string name)
        {
            if (!Function.Call<bool>(Hash.DOES_ANIM_DICT_EXIST, dict)) return false;
            Function.Call(Hash.REQUEST_ANIM_DICT, dict);
            int until = Game.GameTime + 1000;
            while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict) && Game.GameTime < until) Script.Yield();
            if (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict)) return false;
            p.Task.PlayAnimation(dict, name, 8f, -1, AnimationFlags.Loop);
            return true;
        }

        private void TickSearch(int now)
        {
            Ped p = Player;
            bool moved = Game.IsControlPressed(Control.MoveUpOnly) || Game.IsControlPressed(Control.MoveDownOnly) ||
                         Game.IsControlPressed(Control.MoveLeftOnly) || Game.IsControlPressed(Control.MoveRightOnly) ||
                         Game.IsControlPressed(Control.Jump);
            bool hurt = p.Health < healthAtSearchStart - 5;

            if (moved || hurt)
            {
                p.Task.ClearAll();
                searching = null;
                GTA.UI.Screen.ShowSubtitle(hurt ? "Fouille interrompue : on te tire dessus !" : "Fouille interrompue.", 2500);
                return;
            }

            if (!picking)
            {
                int pct = (int)(100f * (now - searchStart) / System.Math.Max(1, searchEnds - searchStart));
                GTA.UI.Screen.ShowSubtitle((forcing ? "Tu forces " : "Tu fouilles ") + HideoutContent.Kinds[searching.type].label + "… " + System.Math.Min(100, pct) + " %", 300);
            }

            if (now < searchEnds) return;

            ContainerState c = searching;
            searching = null;
            p.Task.ClearAll();

            if (picking)
            {
                // one item: it leaves the table and goes to Franklin
                picking = false;
                string got = HideoutContent.TakeOne(def, c, owner, Map);
                RefreshContentProp(c);
                if (got.Length > 0)
                {
                    Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PICK_UP", "HUD_FRONTEND_DEFAULT_SOUNDSET", false);
                    GTA.UI.Screen.ShowSubtitle("~g~+ " + got, 2500);
                }
            }
            else
            {
                if (forcing) c.locked = false;
                c.searched = true; // the contents are laid out, to be picked up one by one
                EmpireCore.Data.Save();
                RefreshContentProp(c);
                if (c.items.Count > 0)
                {
                    var found = new List<string>();
                    foreach (ItemStack s in c.items) found.Add(Items.Describe(s));
                    Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", false);
                    Notification.Show("Dans " + HideoutContent.Kinds[c.type].label + " : " + string.Join(", ", found));
                }
                else
                {
                    GTA.UI.Screen.ShowSubtitle("Rien d'intéressant.", 2500);
                }
            }

            if (!hiddenRevealed && AllVisibleEmpty())
            {
                hiddenRevealed = true;
                foreach (ContainerState hc in state.containers) if (hc.hidden && containerSpots.ContainsKey(hc.index)) SpawnContainer(hc);
                Notification.Show("En fouillant à fond, tu remarques ~y~une cache~s~.");
            }
        }

        #endregion

        #region reactions

        private List<Ped> AliveEnemies()
        {
            return npcs.FindAll(n => n != null && n.Exists() && n.IsAlive && n.RelationshipGroup != owner?.relGroup && !recruits.Contains(n));
        }

        private Ped FindWatcher(float range)
        {
            Ped p = Player;
            Ped best = null;
            float bestD = range;
            foreach (Ped n in AliveEnemies())
            {
                float d = n.Position.DistanceTo(p.Position);
                if (d > bestD) continue;
                if (!Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, n, p, 17)) continue;
                best = n;
                bestD = d;
            }
            return best;
        }

        private void TickReactions(int now)
        {
            if (mood == Mood.empty || mood == Mood.cleared) return;
            Ped p = Player;
            List<Ped> alive = AliveEnemies();

            if (spawnedEnemies > 0 && alive.Count == 0 && reinforcementsAt == 0)
            {
                mood = Mood.cleared;
                state.guardsBackAtTicks = DateTime.UtcNow.AddMinutes(Map.guardsReturnMinutes).Ticks;
                EmpireCore.Data.AddJournal(def.building + " nettoyé (" + (owner != null ? owner.name : "?") + ").");
                EmpireCore.Data.Save();
                Notification.Show("~g~Planque nettoyée~s~. Ils ne reviendront pas avant un moment.");
                return;
            }

            if (mood == Mood.hostile)
            {
                if (reinforcementsAt > 0 && now >= reinforcementsAt)
                {
                    reinforcementsAt = 0;
                    for (int i = 0; i < 2; i++)
                    {
                        Vector3 rp = slots.Count > 0 ? slots[RandoMath.CachedRandom.Next(slots.Count)] : exitPoint;
                        if (rp.DistanceTo(Player.Position) < 3f) continue;
                        Ped r = SpawnNpc(owner, rp, false);
                        if (r != null) { spawnedEnemies++; MakeHostile(r); }
                    }
                    GTA.UI.Screen.ShowSubtitle("~r~Des renforts arrivent !", 3000);
                }
                if (now >= nextRetask)
                {
                    nextRetask = now + 3000;
                    foreach (Ped n in alive) if (!n.IsInCombat) MakeHostile(n);
                }
                return;
            }

            Ped watcher = FindWatcher(14f);
            bool threat = p.IsShooting ||
                (watcher != null && Function.Call<bool>(Hash.IS_PLAYER_FREE_AIMING, Game.Player)) ||
                alive.Exists(n => n.HasBeenDamagedBy(p));
            if (threat)
            {
                BecomeHostile("Ils ont sorti les armes !");
                return;
            }

            if (mood == Mood.calm)
            {
                if (watcher != null && watcher.Position.DistanceTo(p.Position) < 8f) StartWarning(watcher);
                return;
            }

            // warning
            if (watcher != null) lastSeen = now;
            if (now >= warningEnds && watcher != null)
            {
                BecomeHostile("Tu n'es pas parti à temps.");
            }
            else if (watcher == null && now - lastSeen > 6000)
            {
                mood = Mood.calm;
                GTA.UI.Screen.ShowSubtitle("Ils t'ont perdu de vue.", 2500);
                // everybody goes back to what they were doing
                foreach (Ped n in warned) resumeAt[n] = now + RandoMath.CachedRandom.Next(300, 1500);
                warned.Clear();
            }
        }

        private readonly List<Ped> warned = new List<Ped>();

        private static readonly Dictionary<string, string[]> WarningLines = new Dictionary<string, string[]>
        {
            { "Ballas", new[] { "T'es pas chez toi ici. Dégage avant qu'on s'énerve.", "Un Families chez nous ? Tire-toi." } },
            { "Vagos", new[] { "Esta es nuestra casa, güey. Dehors.", "Tu t'es trompé de porte. Bouge." } },
            { "Marabunta Grande", new[] { "Tu t'es trompé de quartier. Pars.", "Ici c'est la Marabunta. Sors." } },
            { "The Lost MC", new[] { "Pas de touristes au club. Dégage.", "Les invités, on les choisit. Dehors." } },
            { "Rednecks", new[] { "T'es perdu, le citadin ? Fais demi-tour.", "Propriété privée. Tu sors ou on t'aide." } },
            { "Kkangpae", new[] { "C'est fermé. Sors.", "Tu n'as rien à faire ici. Va-t'en." } },
            { "Mafia arménienne", new[] { "On ne reçoit pas sans rendez-vous. Dehors.", "Tu cherches quelqu'un ? Pas ici. Sors." } },
        };

        private void StartWarning(Ped watcher)
        {
            int now = Game.GameTime;
            mood = Mood.warning;
            lastSeen = now;
            int sec = def.securityLevel <= 1 ? Map.warningSecondsLevel1 : def.securityLevel == 2 ? Map.warningSecondsLevel2 : Map.warningSecondsLevel3;
            if (party) sec *= 2;
            if (meeting) sec = System.Math.Max(2, sec / 2);
            warningEnds = now + sec * 1000;

            // the one who saw Franklin pulls his gun and keeps him in sight; the others turn round
            warned.Clear();
            seated.Remove(watcher);
            watcher.Task.ClearAll();
            if (watcher.Weapons.Current.Hash == WeaponHash.Unarmed) watcher.Weapons.Select(watcher.Weapons.BestWeapon);
            watcher.Task.AimAt(Player, -1);
            warned.Add(watcher);
            foreach (Ped n in AliveEnemies())
            {
                if (n == watcher || n.Position.DistanceTo(Player.Position) > 12f) continue;
                if (seated.ContainsKey(n)) continue; // seated ones just watch
                n.Task.ClearAll();
                n.Task.TurnTo(Player, -1);
                warned.Add(n);
            }
            Function.Call(Hash.PLAY_PED_AMBIENT_SPEECH_NATIVE, watcher, "GENERIC_INSULT_MED", "SPEECH_PARAMS_FORCE", 0);

            string[] lines;
            string line = owner != null && WarningLines.TryGetValue(owner.name, out lines) ? RandoMath.RandomElement(lines) : "T'as rien à faire ici. Dégage.";
            GTA.UI.Screen.ShowSubtitle("~r~" + (owner != null ? owner.name : "?") + "~s~ : " + line, sec * 1000);
        }

        private void MakeHostile(Ped n)
        {
            n.BlockPermanentEvents = false;
            n.RelationshipGroup = hostileGroup;
            n.Task.ClearAll();
            n.Task.Combat(Player, TaskCombatFlags.None, TaskThreatResponseFlags.None);
        }

        private void BecomeHostile(string reason)
        {
            if (mood == Mood.hostile) return;
            List<Ped> alive = AliveEnemies();
            if (alive.Count == 0) return;
            mood = Mood.hostile;
            foreach (Ped n in alive) MakeHostile(n);
            PanicWorkers();
            GTA.UI.Screen.ShowSubtitle("~r~" + reason, 3000);

            if (!alarmRaised && (def.securityLevel >= 3 || meeting))
            {
                alarmRaised = true;
                reinforcementsAt = Game.GameTime + 15000;
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Beep_Red", "DLC_HEIST_HACKING_SNAKE_SOUNDS", false);
                Notification.Show("~r~Alerte~s~ : les " + owner.name + " appellent des renforts !");
            }
        }

        #endregion

        #region own hideout helpers (used by the management menu)

        public int RecruitOwnMembers(int count)
        {
            int playerGroup = Function.Call<int>(Hash.GET_PLAYER_GROUP, Game.Player);
            int done = 0;
            foreach (Ped n in npcs)
            {
                if (done >= count) break;
                if (!n.Exists() || !n.IsAlive || recruits.Contains(n)) continue;
                n.Task.ClearAll();
                Function.Call(Hash.SET_PED_AS_GROUP_MEMBER, n, playerGroup);
                n.BlockPermanentEvents = false;
                recruits.Add(n);
                done++;
            }
            return done;
        }

        #endregion
    }
}
