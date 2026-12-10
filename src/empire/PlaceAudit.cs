using GTA.Math;
using GTA.Native;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — test tour of every hideout and lab.
    /// Franklin is taken to each place in turn; the game checks that the interior is loaded at the right building,
    /// that the entrance (and its map ping) is at that building, and how many ways lead in.
    /// Result: gangModData/Audit_lieux.txt. Franklin is brought back where he started.
    /// </summary>
    public static class PlaceAudit
    {
        private enum Step { idle, travel, wait, settle, check }
        private static bool collisionLoaded;

        private static Step step = Step.idle;
        private static List<HideoutDef> todo;
        private static int index, stepUntil;
        private static Vector3 startPos;
        private static float startHeading;
        private static StringBuilder report;
        private static int okCount;
        private static readonly List<string> failed = new List<string>();

        public static bool Running { get { return step != Step.idle; } }

        public static void Start()
        {
            if (Running || HideoutManager.instance == null || HideoutVisit.current != null) return;
            Ped p = Game.Player.Character;
            startPos = p.Position;
            startHeading = p.Heading;
            todo = new List<HideoutDef>(HideoutManager.instance.Map.hideouts);
            index = 0;
            okCount = 0;
            failed.Clear();
            report = new StringBuilder();
            report.AppendLine("Franklin : L'Empire — audit des lieux (" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ")");
            report.AppendLine("Pour chaque lieu : intérieur chargé ? sol de l'intérieur ? entrée (= ping) près du bâtiment ? portes qui mènent dedans ?");
            report.AppendLine();
            p.IsInvincible = true;
            Game.Player.WantedLevel = 0;
            GTA.UI.Screen.ShowSubtitle("~y~Audit des lieux~s~ : ne touche à rien, Franklin fait le tour (" + todo.Count + " lieux).", 6000);
            step = Step.travel;
        }

        private static int autoStartAt = -1;
        private static bool autoMode;
        private static string FlagPath { get { return System.Windows.Forms.Application.StartupPath + "/gangModData/auto_audit.flag"; } }
        private static string DonePath { get { return System.Windows.Forms.Application.StartupPath + "/gangModData/auto_audit.done"; } }

        /// <summary>unattended test: when gangModData/auto_audit.flag exists, the tour starts by itself ~25 s after the game is playable</summary>
        private static void TickAutoStart(int now)
        {
            if (Running || autoStartAt == -2) return;
            if (autoStartAt == -1)
            {
                if (!File.Exists(FlagPath)) { autoStartAt = -2; return; }
                autoStartAt = now + 25000;
                return;
            }
            Ped p = Game.Player.Character;
            if (now < autoStartAt || !p.Exists() || !Game.Player.CanControlCharacter || HideoutVisit.current != null) return;
            try { File.Delete(FlagPath); } catch { }
            autoStartAt = -2;
            autoMode = true;
            Start();
        }

        public static void Tick(int now)
        {
            TickAutoStart(now);
            if (!Running) return;
            Ped p = Game.Player.Character;
            if (!p.Exists()) return;
            Game.Player.WantedLevel = 0;

            if (index >= todo.Count) { Finish(); return; }
            HideoutDef h = todo[index];
            InteriorDef mlo = HideoutManager.instance.Map.GetInterior(h.interiorId);
            Vector3 target = mlo != null ? mlo.position : h.position;

            switch (step)
            {
                case Step.travel:
                {
                    if (p.IsInVehicle()) p.Task.LeaveVehicle(LeaveVehicleFlags.WarpOut);
                    // 1. next to the building, frozen in the air, while the street and the interior stream in
                    Function.Call(Hash.DO_SCREEN_FADE_OUT, 250);
                    Vector3 near = target + new Vector3(18f, 0, 0);
                    p.IsPositionFrozen = true;
                    p.PositionNoOffset = new Vector3(near.X, near.Y, target.Z + 25f);
                    Function.Call(Hash.REQUEST_COLLISION_AT_COORD, target.X, target.Y, target.Z);
                    Function.Call(Hash.NEW_LOAD_SCENE_START_SPHERE, target.X, target.Y, target.Z, 60f, 0);
                    GTA.UI.Screen.ShowSubtitle("~y~Test des lieux~s~ " + (index + 1) + "/" + todo.Count + " : " + h.label, 8000);
                    loadStart = now;
                    stepUntil = now + 15000;
                    step = Step.wait;
                    break;
                }

                case Step.wait:
                {
                    Function.Call(Hash.REQUEST_COLLISION_AT_COORD, target.X, target.Y, target.Z);
                    bool ready = false;
                    if (mlo != null)
                    {
                        int handle = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, target.X, target.Y, target.Z);
                        if (handle != 0) Function.Call(Hash.PIN_INTERIOR_IN_MEMORY, handle);
                        ready = handle != 0 && Function.Call<bool>(Hash.IS_INTERIOR_READY, handle);
                    }
                    if ((ready && now - loadStart > 3000) || now >= stepUntil)
                    {
                        // 2. inside: on the interior's floor
                        loadSeconds = (now - loadStart) / 1000f;
                        // the floor UNDER the point (starting just above it, never on the roof or a ceiling),
                        // and only a floor whose standing spot is still inside that interior
                        Vector3 spot = target;
                        auditHandle = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, target.X, target.Y, target.Z);
                        foreach (float start in new[] { 0.3f, 1.5f, 3.0f })
                        {
                            RaycastResult floor = World.Raycast(target + new Vector3(0, 0, start), target - new Vector3(0, 0, 6f), IntersectFlags.Map);
                            if (!floor.DidHit) continue;
                            Vector3 stand = floor.HitPosition + new Vector3(0, 0, 1.0f);
                            if (auditHandle != 0 && Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, stand.X, stand.Y, stand.Z) != auditHandle) continue;
                            spot = floor.HitPosition + new Vector3(0, 0, 0.3f);
                            break;
                        }
                        // still frozen: Franklin only drops once the floor around him is really loaded
                        p.PositionNoOffset = spot;
                        insideZ = spot.Z;
                        stepUntil = now + 20000;
                        step = Step.settle;
                    }
                    break;
                }

                case Step.settle:
                {
                    Vector3 here = p.Position;
                    Function.Call(Hash.REQUEST_COLLISION_AT_COORD, here.X, here.Y, here.Z);
                    bool loaded = Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, p);
                    // the interior's own floor streams separately from the map: wait until the game has put Franklin
                    // in the interior AND something solid is right under his feet
                    if (auditHandle != 0)
                    {
                        Function.Call(Hash.PIN_INTERIOR_IN_MEMORY, auditHandle);
                        bool placed = Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, p) == auditHandle;
                        bool floorUnder = World.Raycast(here + new Vector3(0, 0, 0.2f), here - new Vector3(0, 0, 1.8f), IntersectFlags.Map, p).DidHit;
                        loaded = loaded && placed && floorUnder;
                    }
                    if (!loaded && now < stepUntil) break;
                    collisionLoaded = loaded;
                    p.IsPositionFrozen = false;
                    Function.Call(Hash.NEW_LOAD_SCENE_STOP);
                    Function.Call(Hash.DO_SCREEN_FADE_IN, 250);
                    stepUntil = now + 3000;
                    step = Step.check;
                    break;
                }

                case Step.check:
                    if (now < stepUntil) break;
                    // 3. after 3 s: still standing inside the interior?
                    // inside = the game puts Franklin in an interior, or the spot where he stands belongs to this interior
                    int inHandle = Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, p);
                    Vector3 pp = p.Position;
                    int atHandle = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, pp.X, pp.Y, pp.Z + 0.5f);
                    if (inHandle == 0 && auditHandle != 0 && atHandle == auditHandle) inHandle = atHandle;
                    float drop = insideZ - p.Position.Z;
                    if (inHandle == 0) walkResult = "ÉCHEC : Franklin n'est pas dans un intérieur";
                    else if (drop > 3f && auditHandle != 0 && atHandle == auditHandle && p.HeightAboveGround < 2f)
                        walkResult = "ENTRÉE OK";   // appeared a floor too high (basement, mezzanine) and landed inside the same interior
                    else if (drop > 3f) walkResult ="ÉCHEC : Franklin tombe à travers le sol (" + drop.ToString("0") + " m" + (collisionLoaded ? ", alors que l'intérieur était prêt : sol de l'intérieur sans collision" : ", l'intérieur n'a jamais fini de charger en 20 s") + ")";
                    else walkResult = "ENTRÉE OK";
                    Check(h, mlo);
                    index++;
                    step = Step.travel;
                    break;
            }
        }

        private static int loadStart, auditHandle;
        private static float loadSeconds, insideZ;
        private static string walkResult = "";
        private static void Check(HideoutDef h, InteriorDef mlo)
        {
            var problems = new List<string>();
            var facts = new List<string>();
            // the decisive test: Franklin put inside stays standing inside the interior
            bool walkedIn = !walkResult.StartsWith("ÉCHEC");
            if (walkedIn) facts.Add(walkResult + " (chargé en " + loadSeconds.ToString("0") + " s)");
            else problems.Add(walkResult);

            if (mlo == null)
            {
                problems.Add("aucun intérieur défini");
            }
            else
            {
                Vector3 c = mlo.position;
                int handle = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, c.X, c.Y, c.Z);
                bool ready = handle != 0 && Function.Call<bool>(Hash.IS_INTERIOR_READY, handle);
                if (handle == 0) (walkedIn ? facts : problems).Add("INTÉRIEUR ABSENT au point prévu (pack pas chargé, ou mauvaise position)");
                else if (!ready) facts.Add("intérieur pas encore prêt");
                else facts.Add("intérieur OK");

                // a floor inside the interior, close to the expected height
                RaycastResult down = World.Raycast(c + new Vector3(0, 0, 1.5f), c - new Vector3(0, 0, 4f), IntersectFlags.Map);
                if (!down.DidHit) (walkedIn ? facts : problems).Add("pas de sol sous le point mesuré");
                else facts.Add("sol à " + down.HitPosition.Z.ToString("0.0") + " (prévu ~" + c.Z.ToString("0.0") + ")");

                // the building itself: walls around the interior centre
                int walls = 0;
                for (int a = 0; a < 360; a += 45)
                {
                    double r = a * System.Math.PI / 180;
                    Vector3 from = c + new Vector3(0, 0, 0.8f);
                    Vector3 to = from + new Vector3((float)System.Math.Cos(r) * 25f, (float)System.Math.Sin(r) * 25f, 0);
                    if (World.Raycast(from, to, IntersectFlags.Map).DidHit) walls++;
                }
                if (walls < 4) facts.Add("peu de murs proches (" + walls + "/8, grande pièce ?)");
                else facts.Add("murs " + walls + "/8");

                // entrance (= map ping) close to the building
                float d = h.position.DistanceTo2D(c);
                if (d > 40f) problems.Add("ENTRÉE/PING LOIN du bâtiment : " + d.ToString("0") + " m");
                else facts.Add("entrée à " + d.ToString("0") + " m du centre (" + (h.entrySource == "" ? "pas encore placée" : h.entrySource) + ")");

                List<DoorFinder.DoorFront> ways = HideoutManager.MloDoorways(mlo, true);
                int doors = ways.FindAll(w => w.doorModel != 0).Count;
                if (ways.Count == 0) facts.Add("porte non détectée automatiquement (à vérifier à pied)");
                else facts.Add(ways.Count + " accès (" + doors + " portes, " + (ways.Count - doors) + " ouvertures)");

                string zoneHere = HideoutManager.ZoneNameAt(c);
                facts.Add("quartier du jeu : " + zoneHere);
            }

            if (problems.Count == 0) okCount++; else failed.Add(h.label);
            report.AppendLine((problems.Count == 0 ? "OK      " : "PROBLÈME") + "  " + h.id.PadRight(16) + h.label + "  [" + h.interiorId + "]");
            foreach (string s in problems) report.AppendLine("          ! " + s);
            report.AppendLine("          " + string.Join(" · ", facts));
            report.AppendLine("          intérieur prévu " + (mlo != null ? Fmt(mlo.position) : "-") + "   entrée/ping " + Fmt(h.position));
            report.AppendLine();
        }

        private static string Fmt(Vector3 v)
        {
            return "(" + v.X.ToString("0.0") + ", " + v.Y.ToString("0.0") + ", " + v.Z.ToString("0.0") + ")";
        }

        private static void Finish()
        {
            Ped p = Game.Player.Character;
            p.PositionNoOffset = startPos;
            p.Heading = startHeading;
            p.IsInvincible = false;
            p.IsPositionFrozen = false;
            Function.Call(Hash.DO_SCREEN_FADE_IN, 250);
            step = Step.idle;
            report.Insert(0, "Résultat : " + okCount + " / " + todo.Count + " lieux sans problème\r\n\r\n");
            try
            {
                File.WriteAllText(System.Windows.Forms.Application.StartupPath + "/gangModData/Audit_lieux.txt", report.ToString(), Encoding.UTF8);
            }
            catch (System.Exception e) { Logger.Log("FranklinEmpire: audit report not written: " + e.Message, 1); }
            if (autoMode)
            {
                autoMode = false;
                try { File.WriteAllText(DonePath, System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")); } catch { }
            }
            GTA.UI.Screen.ShowSubtitle(failed.Count == 0 ? "~g~Test terminé : les " + todo.Count + " lieux marchent." : "~y~Test terminé~s~ : " + okCount + "/" + todo.Count + " OK. ~r~À revoir : " + string.Join(", ", failed), 15000);
        }
    }
}
