using GTA.Math;
using GTA.Native;
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — a square territory: one cell of the grid that covers Los Santos and the northern towns.
    /// Shown on the map as a coloured square (area blip), so borders are straight and easy to read.
    /// </summary>
    public class GridTurfZone : TurfZone
    {
        public int col, row;
        /// <summary>the game quartier this square lies in (used by the territory plan and for display)</summary>
        public string gameZone = "";
        public float minX, minY, size;

        public GridTurfZone() { }

        public override string GetDisplayName()
        {
            return zoneName;
        }

        public override bool IsLocationInside(string gameZoneName, Vector3 location)
        {
            return location.X >= minX && location.X < minX + size && location.Y >= minY && location.Y < minY + size;
        }

        public override void CreateAttachedBlip(bool withExtras = false)
        {
            if (myBlip != null) return;
            int handle = Function.Call<int>(Hash.ADD_BLIP_FOR_AREA, zoneBlipPosition.X, zoneBlipPosition.Y, zoneBlipPosition.Z, size, size);
            if (handle == 0) return;
            myBlip = new Blip(handle);
            Function.Call(Hash.SET_BLIP_ROTATION, handle, 0);
            myBlip.IsShortRange = false;
        }

        public override void UpdateBlip()
        {
            if (myBlip == null) return;
            Gang owner = GangManager.instance.GetGangByName(ownerGangName);
            if (owner == null)
            {
                myBlip.Color = BlipColor.White;
                myBlip.Alpha = 25;
                myBlip.Name = zoneName + " (neutre)";
            }
            else
            {
                Function.Call(Hash.SET_BLIP_COLOUR, myBlip.Handle, owner.blipColor);
                myBlip.Alpha = 80 + 14 * RandoMath.ClampValue(value, 0, 5);
                myBlip.Name = zoneName + " (" + owner.name + ", niveau " + value + ")";
            }
        }

        public override void UpdateBlipPosition()
        {
            if (myBlip != null) myBlip.Position = zoneBlipPosition;
        }
    }

    public static class EmpireGrid
    {
        public const int DATA_VERSION = 1;
        public const float CELL = 250f;

        /// <summary>areas covered by the grid: Los Santos and the towns of Blaine County</summary>
        private static readonly float[][] Areas =
        {
            new[] { -2150f, -3350f, 1750f, 450f },   // Los Santos
            new[] { 1300f, 3500f, 2200f, 4000f },    // Sandy Shores
            new[] { 1950f, 4500f, 2750f, 5150f },    // Grapeseed
            new[] { -700f, 5900f, 250f, 6600f },     // Paleto Bay / forest
            new[] { 550f, 6350f, 1350f, 6750f },     // Procopio
            new[] { 50f, 2400f, 700f, 2800f },       // Harmony
            new[] { -150f, 3300f, 400f, 3800f },     // Stab City
            new[] { 750f, 2850f, 1300f, 3300f },     // Grand Senora (desert hideout)
        };

        /// <summary>quartiers of Los Santos that become territory (parks, golf, airport, racetrack and mountains are left out)</summary>
        private static readonly HashSet<string> CityZones = new HashSet<string>
        {
            "Alta", "Banning", "Burton", "Chamberlain Hills", "Cypress Flats", "Davis", "Del Perro", "Del Perro Beach", "Downtown",
            "Downtown Vinewood", "East Vinewood", "El Burro Heights", "Elysian Island", "Hawick", "La Mesa", "La Puerta",
            "Legion Square", "Little Seoul", "Little Seoul Construction", "Mirror Park", "Mission Row", "Morningwood",
            "Murrieta Heights", "Pillbox Hill", "Pillbox Hill Construction", "Rancho", "Richman", "Rockford Hills", "Strawberry",
            "Terminal", "Textile City", "Vespucci", "Vespucci Beach", "Vespucci Canals", "West Vinewood", "Vinewood",
            "Maze Bank Arena", "Pacific Bluffs", "Richards Majestic", "Cement Works", "Burton",
        };

        private static readonly Dictionary<long, GridTurfZone> byCell = new Dictionary<long, GridTurfZone>();

        public static bool Active { get { return byCell.Count > 0; } }

        private static long Key(int col, int row) { return ((long)col << 32) ^ (uint)row; }
        private static int ColOf(float x) { return (int)System.Math.Floor((x + 4000f) / CELL); }
        private static int RowOf(float y) { return (int)System.Math.Floor((y + 4000f) / CELL); }

        public static string GameZoneAt(Vector3 p)
        {
            return ZoneManager.LegacyGetZoneName(World.GetZoneDisplayName(p));
        }

        /// <summary>the square at a position (fast lookup), or null outside the grid</summary>
        public static GridTurfZone CellAt(Vector3 p)
        {
            GridTurfZone cell;
            return byCell.TryGetValue(Key(ColOf(p.X), RowOf(p.Y)), out cell) ? cell : null;
        }

        public static string GameZoneOf(TurfZone z)
        {
            var g = z as GridTurfZone;
            return g != null ? g.gameZone : z.zoneName;
        }

        public static List<TurfZone> CellsOfGameZone(string gameZone)
        {
            return ZoneManager.instance.zoneData.zoneList.FindAll(z => GameZoneOf(z) == gameZone);
        }

        /// <summary>centre of a game quartier, from its squares</summary>
        public static Vector3 CentreOfGameZone(string gameZone)
        {
            var cells = CellsOfGameZone(gameZone);
            if (cells.Count == 0) return Vector3.Zero;
            Vector3 sum = Vector3.Zero;
            foreach (TurfZone c in cells) sum += c.zoneBlipPosition;
            return sum / cells.Count;
        }

        /// <summary>builds the fast lookup from the squares already saved (call before anything asks for a square)</summary>
        public static void LoadExisting()
        {
            Index();
        }

        private static void Index()
        {
            byCell.Clear();
            foreach (TurfZone z in ZoneManager.instance.zoneData.zoneList)
            {
                var g = z as GridTurfZone;
                if (g != null) byCell[Key(g.col, g.row)] = g;
            }
        }

        private static string ColName(int col)
        {
            string s = "";
            col += 1;
            while (col > 0) { int m = (col - 1) % 26; s = (char)('A' + m) + s; col = (col - 1) / 26; }
            return s;
        }

        private static bool IsWater(float x, float y)
        {
            OutputArgument h = new OutputArgument();
            return Function.Call<bool>(Hash.GET_WATER_HEIGHT_NO_WAVES, x, y, 150f, h);
        }

        /// <summary>
        /// builds the grid once and converts the old quartiers into squares: each square gets the owner and level of the quartier
        /// at its centre, a square holding a hideout stays with that hideout's gang, and the old quartiers are removed.
        /// Files are backed up first. Called at every start; does nothing if the grid already exists.
        /// </summary>
        public static void EnsureGrid()
        {
            ZoneManager zm = ZoneManager.instance;
            Index();
            if (Active) return;

            Backup();

            // old quartier data, kept for the conversion
            var oldZones = new Dictionary<string, TurfZone>();
            foreach (TurfZone z in zm.zoneData.zoneList)
            {
                if (!(z is GridTurfZone) && !oldZones.ContainsKey(z.zoneName)) oldZones[z.zoneName] = z;
            }

            var cells = new List<GridTurfZone>();
            foreach (float[] a in Areas)
            {
                bool city = a == Areas[0];
                for (int col = ColOf(a[0]); col * CELL - 4000f < a[2]; col++)
                {
                    for (int row = RowOf(a[1]); row * CELL - 4000f < a[3]; row++)
                    {
                        if (byCell.ContainsKey(Key(col, row))) continue;
                        float minX = col * CELL - 4000f, minY = row * CELL - 4000f;
                        Vector3 centre = new Vector3(minX + CELL / 2, minY + CELL / 2, 30f);

                        // majority vote on 5 points: on land and in a quartier that is territory
                        var votes = new Dictionary<string, int>();
                        int land = 0;
                        foreach (Vector2 o in new[] { new Vector2(0, 0), new Vector2(-80, -80), new Vector2(80, -80), new Vector2(-80, 80), new Vector2(80, 80) })
                        {
                            float x = centre.X + o.X, y = centre.Y + o.Y;
                            if (IsWater(x, y)) continue;
                            string gz = GameZoneAt(new Vector3(x, y, 30f));
                            if (city && !CityZones.Contains(gz)) continue;
                            land++;
                            int v; votes.TryGetValue(gz, out v); votes[gz] = v + 1;
                        }
                        if (land < 3) continue;

                        string gameZone = null; int bestVotes = 0;
                        foreach (var kv in votes) if (kv.Value > bestVotes) { bestVotes = kv.Value; gameZone = kv.Key; }

                        TurfZone old;
                        oldZones.TryGetValue(gameZone, out old);
                        float z = old != null ? old.zoneBlipPosition.Z : 30f;
                        float ground;
                        if (World.GetGroundHeight(new Vector3(centre.X, centre.Y, 400f), out ground, GetGroundHeightMode.Normal)) z = ground;

                        var cell = new GridTurfZone
                        {
                            col = col, row = row, size = CELL, minX = minX, minY = minY,
                            gameZone = gameZone,
                            zoneName = gameZone + " " + ColName(col) + (row - RowOf(-3350f) + 1),
                            zoneBlipPosition = new Vector3(centre.X, centre.Y, z),
                            ownerGangName = old != null ? old.ownerGangName : "none",
                        };
                        cell.value = old != null ? old.value : 0;
                        cell.timeNextUpgrade = cell.GetTimeForNextUpgrade();
                        cells.Add(cell);
                        byCell[Key(col, row)] = cell;
                    }
                }
            }

            if (cells.Count == 0)
            {
                Logger.Log("FranklinEmpire: grid generation produced no cell, keeping the old quartiers", 1);
                byCell.Clear();
                return;
            }

            // a square holding a hideout belongs to the gang that owned the hideout's quartier
            if (HideoutManager.instance != null)
            {
                foreach (HideoutDef h in HideoutManager.instance.Map.hideouts)
                {
                    GridTurfZone cell = CellAt(h.position);
                    TurfZone old;
                    if (cell == null || !oldZones.TryGetValue(h.zoneName, out old) || old.ownerGangName == "none") continue;
                    cell.ownerGangName = old.ownerGangName;
                    cell.value = System.Math.Max(cell.value, old.value);
                }
            }

            foreach (TurfZone z in zm.zoneData.zoneList) z.RemoveBlip();
            zm.zoneData.zoneList.Clear();
            zm.zoneData.zoneList.AddRange(cells.ConvertAll(c => (TurfZone)c));
            Index();

            zm.RefreshZoneBlips();
            zm.SaveZoneData(false);
            EmpireCore.Data.gridVersion = DATA_VERSION;
            EmpireCore.Data.AddJournal("Les territoires sont maintenant découpés en " + cells.Count + " carrés.");
            EmpireCore.Data.Save();
            Logger.Log("FranklinEmpire: grid created with " + cells.Count + " cells", 2);
        }

        private static void Backup()
        {
            try
            {
                string dir = System.Windows.Forms.Application.StartupPath + "/gangModData/";
                string bkp = dir + "backup_avant_grille_" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "/";
                Directory.CreateDirectory(bkp);
                foreach (string f in new[] { "GangData.xml", "TurfZoneData.xml", "EmpireData.xml", "EmpireMap.xml" })
                {
                    if (File.Exists(dir + f)) File.Copy(dir + f, bkp + f, true);
                }
            }
            catch (Exception e)
            {
                Logger.Log("FranklinEmpire: grid backup failed: " + e, 1);
            }
        }

        /// <summary>squares around a square (8 neighbours)</summary>
        public static List<GridTurfZone> Neighbours(GridTurfZone c)
        {
            var list = new List<GridTurfZone>();
            for (int dc = -1; dc <= 1; dc++)
                for (int dr = -1; dr <= 1; dr++)
                {
                    if (dc == 0 && dr == 0) continue;
                    GridTurfZone n;
                    if (byCell.TryGetValue(Key(c.col + dc, c.row + dr), out n)) list.Add(n);
                }
            return list;
        }
    }
}
