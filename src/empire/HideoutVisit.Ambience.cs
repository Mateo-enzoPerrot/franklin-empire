using GTA.Math;
using GTA.Native;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — the look and life of an interior, built only from what the game already has:
    ///  - lab workers in the GTA Online lab outfits (they work, and hide when shooting starts)
    ///  - a gang lounge: couch facing a TV, coffee table with pizza, bottles and cash
    ///  - lighting in the gang's colour
    ///  - gang cars parked in garages and warehouses
    /// Every model is checked before use; anything the game doesn't have is simply skipped.
    /// </summary>
    public partial class HideoutVisit
    {
        private readonly List<Ped> workers = new List<Ped>();
        private readonly List<Vehicle> parkedCars = new List<Vehicle>();
        private readonly List<Vector3> lightPoints = new List<Vector3>();
        private Color lightColor = Color.White;

        private static readonly Dictionary<string, Color> GangLight = new Dictionary<string, Color>
        {
            { "Ballas", Color.FromArgb(160, 40, 210) },
            { "Families", Color.FromArgb(40, 200, 70) },
            { "Vagos", Color.FromArgb(240, 200, 30) },
            { "Marabunta Grande", Color.FromArgb(40, 140, 230) },
            { "The Lost MC", Color.FromArgb(220, 50, 40) },
            { "Rednecks", Color.FromArgb(230, 140, 40) },
            { "Kkangpae", Color.FromArgb(180, 220, 255) },
            { "Mafia arménienne", Color.FromArgb(240, 180, 110) },
        };

        /// <summary>lab workers by interior: model candidates (GTA Online business staff first, then a generic worker) and what they do</summary>
        private static readonly Dictionary<string, string[]> WorkerModels = new Dictionary<string, string[]>
        {
            { "meth", new[] { "mp_m_meth_01", "mp_f_meth_01", "s_m_y_factory_01" } },
            { "weed", new[] { "mp_m_weed_01", "mp_f_weed_01", "s_m_m_gardener_01" } },
            { "coke", new[] { "mp_m_cocaine_01", "mp_f_cocaine_01", "s_m_y_factory_01" } },
            { "counterfeit", new[] { "mp_m_counterfeit_01", "mp_f_counterfeit_01", "s_m_y_factory_01" } },
            { "documents", new[] { "mp_f_forgery_01", "mp_m_forgery_01", "a_m_y_business_01" } },
        };

        private static readonly Dictionary<string, string[]> WorkerScenarios = new Dictionary<string, string[]>
        {
            { "meth", new[] { "WORLD_HUMAN_CLIPBOARD", "PROP_HUMAN_BUM_BIN" } },
            { "weed", new[] { "WORLD_HUMAN_GARDENER_PLANT", "WORLD_HUMAN_CLIPBOARD" } },
            { "coke", new[] { "PROP_HUMAN_PARKING_METER", "WORLD_HUMAN_CLIPBOARD" } },
            { "counterfeit", new[] { "PROP_HUMAN_PARKING_METER", "WORLD_HUMAN_CLIPBOARD" } },
            { "documents", new[] { "WORLD_HUMAN_CLIPBOARD", "PROP_HUMAN_PARKING_METER" } },
        };

        private bool IsLabInterior { get { return interior != null && WorkKey != null; } }

        /// <summary>which kind of lab work happens here: the interior's own (GTA Online labs) or, for add-on MLO labs, the drug made there</summary>
        private string WorkKey
        {
            get
            {
                if (interior == null) return null;
                if (WorkerModels.ContainsKey(interior.id)) return interior.id;
                if (def.kind != "labo") return null;
                switch (def.drug)
                {
                    case "cannabis": return "weed";
                    case "meth": case "ecstasy": return "meth";
                    default: return "coke";
                }
            }
        }

        /// <summary>called once the containers and gang members are placed; firstFreeSlot is the first spot nobody uses</summary>
        private void SetupAmbience(int firstFreeSlot)
        {
            if (!indoor) return;

            // light in the gang's colour around the room
            Gang g = owner;
            Color c;
            if (g != null && GangLight.TryGetValue(g.name, out c)) lightColor = c;
            else if (g != null && g.isPlayerOwned) lightColor = Color.FromArgb(40, 200, 70);
            else lightColor = Color.FromArgb(230, 200, 160);
            lightPoints.Add(exitPoint);
            for (int i = 0; i < slots.Count && lightPoints.Count < 4; i += 4) lightPoints.Add(slots[i]);

            int slot = firstFreeSlot;
            if (IsLabInterior)
            {
                if (mood != Mood.empty || ours || RandoMath.RandomBool()) slot = SpawnWorkers(slot);
            }
            else if (!interior.inPlace)
            {
                // a real building (MLO) is already furnished by its author: no second couch and TV
                slot = SpawnLounge(slot);
            }

            if (interior.id.StartsWith("vehwarehouse")) ParkGangCars(slot);
        }

        public void TickAmbience()
        {
            foreach (Vector3 p in lightPoints)
            {
                Function.Call(Hash.DRAW_LIGHT_WITH_RANGE, p.X, p.Y, p.Z + 2.3f, (int)lightColor.R, (int)lightColor.G, (int)lightColor.B, 9f, 4f);
            }
        }

        #region lab workers

        private static readonly string[] WorkBenchModels = { "v_ret_ml_tablea", "prop_table_03", "prop_ld_farm_table01" };

        private int SpawnWorkers(int slot)
        {
            string key = WorkKey;
            string[] models = WorkerModels[key];
            string[] scenarios = WorkerScenarios[key];
            int count = def.size == HideoutSize.small ? 2 : 3;
            Vector3 spot;
            for (int i = 0; i < count; i++)
            {
                if (!TrySlot(slot, out spot)) break;
                slot++;
                Ped w = null;
                foreach (string name in models)
                {
                    Model m = new Model(name);
                    if (!m.IsInCdImage || !m.Request(1500)) continue;
                    w = World.CreatePed(m, spot, (float)(RandoMath.CachedRandom.NextDouble() * 360));
                    m.MarkAsNoLongerNeeded();
                    if (w != null) break;
                }
                if (w == null) continue;
                w.IsPersistent = true;
                w.RelationshipGroup = calmGroup;
                w.BlockPermanentEvents = true;

                EmpireAnims.Act[] work;
                EmpireAnims.Act job = EmpireAnims.LabWork.TryGetValue(key, out work)
                    ? EmpireAnims.Pick(work)
                    : new EmpireAnims.Act { scenario = RandoMath.RandomElement(scenarios) };

                // bench work happens at a table in front of the worker (not for the plants)
                if (job.dict != null && key != "weed")
                {
                    Vector3 front = spot + w.ForwardVector * 0.75f;
                    if (PathIsClear(spot, front))
                    {
                        Prop bench = SpawnProp(WorkBenchModels, front, true);
                        if (bench != null) bench.Heading = w.Heading;
                    }
                }
                EmpireAnims.Start(w, job);
                workers.Add(w);
            }
            return slot;
        }

        /// <summary>when shooting starts, the cooks drop everything and hide</summary>
        private void PanicWorkers()
        {
            foreach (Ped w in workers)
            {
                if (w == null || !w.Exists() || w.IsDead) continue;
                w.BlockPermanentEvents = false;
                w.Task.ClearAll();
                w.Task.Cower(-1);
            }
        }

        #endregion

        #region gang lounge

        private static readonly string[] CouchModels = { "prop_couch_lg_05", "prop_couch_03", "prop_couch_01", "v_res_tre_sofa_mess_a", "v_res_mp_sofa" };
        private static readonly string[] TvModels = { "prop_tv_flat_01", "prop_tv_flat_02", "prop_tv_03" };
        private static readonly string[] CoffeeTableModels = { "prop_table_03", "prop_table_04", "prop_ld_farm_table01" };
        private static readonly string[][] TableClutter =
        {
            new[] { "prop_pizza_box_01", "prop_pizza_box_02" },
            new[] { "prop_cs_beer_bot_40oz", "prop_beer_bottle", "prop_amb_beer_bottle" },
            new[] { "prop_cash_pile_01", "prop_anim_cash_pile_01" },
            new[] { "prop_cs_beer_bot_40oz", "prop_beer_bottle" },
        };

        private static float HeadingTowards(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            return (float)(System.Math.Atan2(-d.X, d.Y) * 180.0 / System.Math.PI);
        }

        /// <summary>couch facing a TV across a coffee table with pizza, bottles and cash; each piece only if it fits (no wall in the way)</summary>
        private int SpawnLounge(int slot)
        {
            Vector3 anchor;
            if (!TrySlot(slot, out anchor)) return slot;
            slot++;

            Vector3 toRoom = exitPoint - anchor;
            toRoom.Z = 0;
            if (toRoom.Length() < 0.5f) toRoom = new Vector3(0, 1, 0);
            toRoom.Normalize();

            Prop table = SpawnProp(CoffeeTableModels, anchor, true);
            Vector3 couchPos = anchor - toRoom * 1.5f;
            Vector3 tvPos = anchor + toRoom * 1.8f;

            if (PathIsClear(anchor, couchPos))
            {
                Prop couch = SpawnProp(CouchModels, couchPos, true);
                if (couch != null)
                {
                    couch.Heading = HeadingTowards(couchPos, anchor);
                    // two seats on the couch, facing the TV
                    var dims = couch.Model.Dimensions;
                    float halfWidth = System.Math.Max(dims.Item2.X - dims.Item1.X, dims.Item2.Y - dims.Item1.Y) * 0.25f;
                    foreach (float side in new[] { -halfWidth, halfWidth })
                    {
                        Vector3 seatPos = couch.GetOffsetPosition(new Vector3(side, 0.05f, 0.5f));
                        seats.Add(new Seat { pos = seatPos, heading = couch.Heading });
                    }
                }
            }
            if (PathIsClear(anchor, tvPos))
            {
                Prop tv = SpawnProp(TvModels, tvPos, true);
                if (tv != null) tv.Heading = HeadingTowards(tvPos, anchor);
            }

            if (table != null)
            {
                var dims = table.Model.Dimensions;
                Vector3 size = dims.Item2 - dims.Item1;
                float[] along = { -0.3f, -0.05f, 0.15f, 0.32f };
                for (int i = 0; i < TableClutter.Length; i++)
                {
                    float a = along[i] * System.Math.Max(size.X, size.Y);
                    Vector3 local = size.X >= size.Y ? new Vector3(a, 0, dims.Item2.Z + 0.02f) : new Vector3(0, a, dims.Item2.Z + 0.02f);
                    SpawnProp(TableClutter[i], table.GetOffsetPosition(local), true, false);
                }
            }
            return slot;
        }

        #endregion

        #region parked cars

        private void ParkGangCars(int slot)
        {
            Gang g = owner ?? GangManager.instance.GetGangByName(def.gangAtStart);
            if (g == null || g.carVariations.Count == 0) return;
            var cars = g.carVariations.FindAll(v => v.knownVehicleType != VehicleType.heli && v.knownVehicleType != VehicleType.plane);
            if (cars.Count == 0) return;

            Vector3 spot;
            for (int i = 0; i < 2; i++)
            {
                if (!TrySlot(slot + i * 2, out spot)) break;
                if (spot.DistanceTo(exitPoint) < 6f) continue;
                Model m = new Model(RandoMath.RandomElement(cars).modelHash);
                if (!m.IsInCdImage || !m.Request(1500)) continue;
                Vehicle v = World.CreateVehicle(m, spot, (float)(RandoMath.CachedRandom.NextDouble() * 360));
                m.MarkAsNoLongerNeeded();
                if (v == null) continue;
                v.Mods.PrimaryColor = g.vehicleColor;
                v.PlaceOnGround();
                parkedCars.Add(v);
            }
        }

        #endregion

        private void EndAmbience()
        {
            foreach (Ped w in workers) if (w != null && w.Exists()) w.Delete();
            workers.Clear();
            foreach (Vehicle v in parkedCars)
            {
                if (v == null || !v.Exists()) continue;
                if (Game.Player.Character.IsInVehicle(v)) v.MarkAsNoLongerNeeded(); // Franklin took it: it's his now
                else v.Delete();
            }
            parkedCars.Clear();
            lightPoints.Clear();
            seats.Clear();
            seated.Clear();
            activity.Clear();
            resumeAt.Clear();
            greetedAt.Clear();
            warned.Clear();
        }
    }
}
