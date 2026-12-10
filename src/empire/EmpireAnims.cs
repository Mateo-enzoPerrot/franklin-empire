using GTA.Math;
using GTA.Native;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — animation library for hideouts and labs.
    /// Everything comes from the game's own files (story mode and GTA Online business animations).
    /// Each animation is checked before use (dictionary exists, clip has a length); when the game doesn't have it,
    /// the activity falls back to a standard scenario, so nobody ever stands frozen in a T-pose.
    /// </summary>
    public static class EmpireAnims
    {
        public class Act
        {
            public string name;      // for the log
            public string dict, clip; // animation (optional)
            public string scenario;   // fallback, or the activity itself when no animation is given
            public int weight = 1;
        }

        private static Act A(string name, string dict, string clip, string fallback, int weight = 1)
        {
            return new Act { name = name, dict = dict, clip = clip, scenario = fallback, weight = weight };
        }

        private static Act S(string scenario, int weight = 1)
        {
            return new Act { name = scenario, scenario = scenario, weight = weight };
        }

        // ---------------- gang members inside a hideout ----------------

        /// <summary>what a gang member does at home (indoor), on top of the gang's own street habits</summary>
        public static readonly Act[] IndoorIdle =
        {
            S("WORLD_HUMAN_LEANING", 2),
            S("WORLD_HUMAN_STAND_MOBILE", 2),
            S("WORLD_HUMAN_STAND_MOBILE_UPRIGHT"),
            S("WORLD_HUMAN_DRINKING", 2),
            S("WORLD_HUMAN_SMOKING_POT", 2),
            S("WORLD_HUMAN_SMOKING"),
            A("bras croisés", "amb@world_human_hang_out_street@female_arms_crossed@base", "base", "WORLD_HUMAN_HANG_OUT_STREET", 2),
            A("discute", "amb@world_human_hang_out_street@male_c@base", "base", "WORLD_HUMAN_HANG_OUT_STREET", 2),
            A("compte les billets", "anim@amb@business@cfm@cfm_counting_notes@", "note_counting_v2_counter", "WORLD_HUMAN_CLIPBOARD", 1),
            A("muscu", "amb@world_human_muscle_free_weights@male@barbell@base", "base", "WORLD_HUMAN_MUSCLE_FREE_WEIGHTS", 1),
        };

        public static readonly Act[] Party =
        {
            A("danse", "anim@amb@nightclub@dancers@crowddance_groups@hi_intensity", "hi_dance_crowd_09_v1_male^1", "WORLD_HUMAN_PARTYING", 3),
            A("danse 2", "anim@amb@nightclub@dancers@crowddance_groups@med_intensity", "mi_dance_crowd_13_v2_male^1", "WORLD_HUMAN_PARTYING", 2),
            S("WORLD_HUMAN_PARTYING", 2),
            S("WORLD_HUMAN_DRINKING", 2),
            S("WORLD_HUMAN_SMOKING_POT"),
        };

        public static readonly Act[] Guard =
        {
            S("WORLD_HUMAN_GUARD_STAND", 3),
            A("garde bras croisés", "amb@world_human_stand_guard@male@base", "base", "WORLD_HUMAN_GUARD_STAND", 1),
        };

        /// <summary>sits on a couch or bench (scenario played at an exact seat)</summary>
        public const string SEAT_SCENARIO = "PROP_HUMAN_SEAT_BENCH";

        // ---------------- lab workers (GTA Online business animations) ----------------

        public static readonly Dictionary<string, Act[]> LabWork = new Dictionary<string, Act[]>
        {
            { "coke", new[] {
                A("coupe la coke", "anim@amb@business@coc@coc_unpack_cut_left@", "coke_cut_v5_coccutter", "PROP_HUMAN_PARKING_METER", 3),
                A("presse les pains", "anim@amb@business@coc@coc_packing_hi@", "full_cycle_v1_pressoperator", "PROP_HUMAN_PARKING_METER", 2),
                S("WORLD_HUMAN_CLIPBOARD") } },
            { "meth", new[] {
                A("verse les produits", "anim@amb@business@meth@meth_monitoring_cooking@cooking@", "chemical_pour_long_cooker", "WORLD_HUMAN_CLIPBOARD", 3),
                A("casse et pèse", "anim@amb@business@meth@meth_smash_weight_check@", "break_weigh_v3_char02", "PROP_HUMAN_PARKING_METER", 2),
                S("WORLD_HUMAN_CLIPBOARD") } },
            { "weed", new[] {
                A("inspecte les plants", "anim@amb@business@weed@weed_inspecting_lo_med_hi@", "weed_crouch_checkingleaves_idle_01_inspector", "WORLD_HUMAN_GARDENER_PLANT", 3),
                A("vérifie le séchage", "anim@amb@business@weed@weed_inspecting_high_dry@", "weed_inspecting_high_base_inspector", "WORLD_HUMAN_CLIPBOARD", 2),
                S("WORLD_HUMAN_GARDENER_PLANT") } },
            { "counterfeit", new[] {
                A("compte les billets", "anim@amb@business@cfm@cfm_counting_notes@", "note_counting_v2_counter", "PROP_HUMAN_PARKING_METER", 3),
                A("charge le séchoir", "anim@amb@business@cfm@cfm_drying_notes@", "loading_v3_worker", "PROP_HUMAN_PARKING_METER", 2),
                S("WORLD_HUMAN_CLIPBOARD") } },
            { "documents", new[] {
                A("tape au clavier", "anim@heists@prison_heiststation@cop_reactions", "cop_b_idle", "WORLD_HUMAN_CLIPBOARD", 2),
                S("WORLD_HUMAN_CLIPBOARD", 2),
                S("PROP_HUMAN_PARKING_METER") } },
        };

        // ---------------- gestures ----------------

        public static readonly string[][] Greetings =
        {
            new[] { "gestures@m@standing@casual", "gesture_hello" },
            new[] { "gestures@m@standing@casual", "gesture_nod_yes_soft" },
            new[] { "gestures@m@standing@casual", "gesture_easy_now" },
        };

        // ---------------- Franklin ----------------

        /// <summary>rummaging through something at hand height (cabinet, desk, locker, table)</summary>
        public static readonly string[] SearchStanding = { "anim@gangops@facility@servers@bodysearch@", "player_search" };
        /// <summary>rummaging through something on the floor (crate, boxes, bags, hidden stash)</summary>
        public static readonly string[] SearchLow = { "amb@medic@standing@tendtodead@idle_a", "idle_a" };

        // ---------------- playing ----------------

        private const int FLAG_LOOP = 1, FLAG_UPPER = 16, FLAG_SECONDARY = 32;
        private static readonly HashSet<string> missing = new HashSet<string>();

        /// <summary>loads a dictionary and checks the clip; false if the game doesn't have it (remembered for the session)</summary>
        public static bool Ready(string dict, string clip, int waitMs = 800)
        {
            if (string.IsNullOrEmpty(dict)) return false;
            string key = dict + "/" + clip;
            if (missing.Contains(key)) return false;
            if (!Function.Call<bool>(Hash.DOES_ANIM_DICT_EXIST, dict)) { Missing(key); return false; }
            Function.Call(Hash.REQUEST_ANIM_DICT, dict);
            int until = Game.GameTime + waitMs;
            while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict) && Game.GameTime < until) Script.Yield();
            if (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict)) return false; // not loaded in time: try again next time
            if (Function.Call<float>(Hash.GET_ANIM_DURATION, dict, clip) <= 0f) { Missing(key); return false; }
            return true;
        }

        private static void Missing(string key)
        {
            missing.Add(key);
            Logger.Log("FranklinEmpire: animation absente, remplacée par un scénario : " + key, 2);
        }

        /// <summary>starts an activity: its animation in a loop, or its scenario</summary>
        public static void Start(Ped p, Act a)
        {
            if (p == null || !p.Exists() || a == null) return;
            p.Task.ClearAll();
            if (a.dict != null && Ready(a.dict, a.clip))
            {
                // random start point so a room full of people doesn't move in sync
                Function.Call(Hash.TASK_PLAY_ANIM, p, a.dict, a.clip, 4f, -4f, -1, FLAG_LOOP, (float)RandoMath.CachedRandom.NextDouble(), false, false, false);
                return;
            }
            if (!string.IsNullOrEmpty(a.scenario)) p.Task.StartScenarioInPlace(a.scenario, 0, true);
        }

        /// <summary>sits the ped at an exact seat (couch, bench) facing heading</summary>
        public static void Sit(Ped p, Vector3 seat, float heading)
        {
            if (p == null || !p.Exists()) return;
            p.Task.ClearAll();
            Function.Call(Hash.TASK_START_SCENARIO_AT_POSITION, p, SEAT_SCENARIO, seat.X, seat.Y, seat.Z, heading, 0, true, true);
        }

        /// <summary>one gesture over the current pose (upper body only); false if unavailable</summary>
        public static bool Gesture(Ped p, string[] anim)
        {
            if (p == null || !p.Exists() || !Ready(anim[0], anim[1], 400)) return false;
            Function.Call(Hash.TASK_PLAY_ANIM, p, anim[0], anim[1], 4f, -4f, -1, FLAG_UPPER | FLAG_SECONDARY, 0f, false, false, false);
            return true;
        }

        /// <summary>a full-body animation in a loop (Franklin searching); false if unavailable</summary>
        public static bool Loop(Ped p, string[] anim)
        {
            if (p == null || !p.Exists() || !Ready(anim[0], anim[1])) return false;
            Function.Call(Hash.TASK_PLAY_ANIM, p, anim[0], anim[1], 4f, -4f, -1, FLAG_LOOP, 0f, false, false, false);
            return true;
        }

        public static Act Pick(Act[] pool)
        {
            int total = 0;
            foreach (Act a in pool) total += a.weight;
            int r = RandoMath.CachedRandom.Next(total);
            foreach (Act a in pool)
            {
                if (r < a.weight) return a;
                r -= a.weight;
            }
            return pool[0];
        }
    }
}
