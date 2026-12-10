using GTA.Math;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — central map configuration: where every gang lives and where every hideout is.
    /// This is the ONLY place holding territory plans and hideout coordinates.
    /// Saved to gangModData/EmpireMap.xml on first run, then editable there.
    ///
    /// Coordinate sources:
    ///  - "pointEnregistre": a ground position taken from PotentialSpawnsForWars.xml (positions recorded in-world by the mod author).
    ///  - "provisoire": no recorded position in that area; the game resolves a safe pedestrian position the first time the player comes near.
    /// Every hideout is re-checked in game (zone name, ground) and the result is written to EmpireMap_verification.txt.
    /// </summary>
    public class EmpireMapConfig
    {
        public const string FILE_NAME = "EmpireMap";
        /// <summary>version of this config file (hideouts, interiors, settings)</summary>
        public const int CURRENT_MAP_VERSION = 26;
        /// <summary>version of the territory layout. Only a change here re-deploys the AI gangs of an existing save.</summary>
        public const int TERRITORY_VERSION = 2;

        public int mapVersion = CURRENT_MAP_VERSION;

        // discovery settings (meters)
        public float discoveryRadiusSmall = 35f;
        public float discoveryRadiusMedium = 55f;
        public float discoveryRadiusLarge = 75f;
        /// <summary>if true, a hideout is only discovered when nothing (buildings, terrain) blocks the view</summary>
        public bool requireLineOfSight = true;
        /// <summary>max height difference between player and hideout (stops discoveries from a helicopter or a rooftop far above)</summary>
        public float maxHeightDifference = 25f;
        /// <summary>how close (meters) the player must get before an unverified hideout is checked against the ground</summary>
        public float groundCheckDistance = 200f;

        // stock renewal (real time, so reloading a save never refills a hideout)
        public int restockMinutesNormal = 45;
        public int restockMinutesRare = 180;
        /// <summary>minutes before guards come back after the player cleared a hideout</summary>
        public int guardsReturnMinutes = 30;
        /// <summary>seconds a calm gang member waits before turning hostile, by security level 1..3</summary>
        public int warningSecondsLevel1 = 15, warningSecondsLevel2 = 8, warningSecondsLevel3 = 4;

        public List<GangTerritory> gangs = new List<GangTerritory>();
        public List<HideoutDef> hideouts = new List<HideoutDef>();
        public List<InteriorDef> interiors = new List<InteriorDef>();

        public InteriorDef GetInterior(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return interiors.Find(i => i.id == id);
        }

        public HideoutDef GetHideout(string id)
        {
            return hideouts.Find(h => h.id == id);
        }

        /// <summary>neutral zones sitting between gangs: natural places for future incursions and fights</summary>
        public List<string> transitionZones = new List<string>();

        public float GetDiscoveryRadius(HideoutSize size)
        {
            switch (size)
            {
                case HideoutSize.large: return discoveryRadiusLarge;
                case HideoutSize.medium: return discoveryRadiusMedium;
                default: return discoveryRadiusSmall;
            }
        }

        public GangTerritory GetGang(string gangName)
        {
            return gangs.Find(g => string.Equals(g.name, gangName, System.StringComparison.OrdinalIgnoreCase));
        }

        public HideoutDef GetHideoutInZone(string zoneName)
        {
            return hideouts.Find(h => h.zoneName == zoneName);
        }

        public static EmpireMapConfig Load()
        {
            EmpireMapConfig map = PersistenceHandler.LoadFromFile<EmpireMapConfig>(FILE_NAME);
            if (map == null || map.hideouts.Count == 0)
            {
                map = BuildDefault();
                map.Save();
            }
            else if (map.mapVersion < CURRENT_MAP_VERSION)
            {
                map = UpgradeFrom(map);
                map.Save();
            }
            return map;
        }

        /// <summary>
        /// upgrade an older config: take the new defaults, keep what the game already verified and the player's settings
        /// </summary>
        public static EmpireMapConfig UpgradeFrom(EmpireMapConfig old)
        {
            EmpireMapConfig fresh = BuildDefault();
            foreach (HideoutDef h in fresh.hideouts)
            {
                HideoutDef previous = old.GetHideout(h.id);
                if (previous == null) continue;
                // the hideout moved into another building (e.g. a new MLO interior): start again from the new defaults
                if (previous.interiorId != h.interiorId) continue;
                // add-on interiors: the entrance is placed again at the interior's real door (unless the player placed it)
                if (h.positionSource == "mlo" && previous.entrySource != "placeeParToi") continue;
                h.position = previous.position;
                h.verified = previous.verified;
                h.positionSource = previous.positionSource;
                if (previous.outdoorSlots != null && previous.outdoorSlots.Count > 0) h.outdoorSlots = previous.outdoorSlots;
                h.entryFixed = previous.entryFixed;
                h.entrySource = previous.entrySource;
                h.verified = previous.verified;
                h.entrySource = previous.entrySource;
            }
            foreach (InteriorDef i in fresh.interiors)
            {
                InteriorDef previous = old.GetInterior(i.id);
                if (previous == null) continue;
                // a position found in game is kept only once Franklin really got in there
                if (previous.located && previous.verified) { i.located = true; i.position = previous.position; }
                if (!previous.verified) continue;
                i.verified = true;
                i.spawnPosition = previous.spawnPosition;
                i.slots = previous.slots;
                i.lastCheck = previous.lastCheck;
            }
            fresh.discoveryRadiusSmall = old.discoveryRadiusSmall;
            fresh.discoveryRadiusMedium = old.discoveryRadiusMedium;
            fresh.discoveryRadiusLarge = old.discoveryRadiusLarge;
            fresh.requireLineOfSight = old.requireLineOfSight;
            fresh.maxHeightDifference = old.maxHeightDifference;
            fresh.groundCheckDistance = old.groundCheckDistance;
            return fresh;
        }

        public void Save()
        {
            PersistenceHandler.SaveToFile(this, FILE_NAME, false);
        }

        #region default map

        private static GangTerritory Gang(string name, MapRegion region, int influence, string justification, string[] neighbours, params ZoneClaim[] zones)
        {
            return new GangTerritory
            {
                name = name,
                region = region,
                influence = influence,
                justification = justification,
                neighbours = new List<string>(neighbours),
                zones = new List<ZoneClaim>(zones),
                mainZone = zones[0].zoneName,
            };
        }

        private static ZoneClaim Z(string zoneName, int level) { return new ZoneClaim { zoneName = zoneName, startLevel = level }; }

        private static HideoutDef H(string id, string zoneName, string gangAtStart, HideoutSize size, bool isMain, float x, float y, float z, string source, string label)
        {
            return new HideoutDef
            {
                id = id,
                zoneName = zoneName,
                gangAtStart = gangAtStart,
                size = size,
                isMain = isMain,
                importance = isMain ? 3 : (size == HideoutSize.medium ? 2 : 1),
                position = new Vector3(x, y, z),
                positionSource = source,
                verified = false,
                label = label,
            };
        }

        public static EmpireMapConfig BuildDefault()
        {
            var map = new EmpireMapConfig();

            // ---------------- territories ----------------
            map.gangs.Add(Gang("The Lost MC", MapRegion.nord, 4,
                "Bikers du désert : grand territoire peu rentable autour de leur camp de caravanes de Stab City (Alamo Sea), Sandy Shores et le désert.",
                new[] { "Rednecks", "Grapeseed (zone de transition)", "Harmony (zone de transition)" },
                Z("Stab City", 3), Z("Sandy Shores", 3), Z("Grand Senora Desert", 1)));

            map.gangs.Add(Gang("Rednecks", MapRegion.nordOuest, 2,
                "Bouseux de Paleto : petite bande rurale, beaucoup d'espace mais peu d'argent. Isolés au nord-ouest, ils servent de tampon avec les Lost.",
                new[] { "The Lost MC", "Grapeseed (zone de transition)" },
                Z("Paleto Bay", 2), Z("Procopio Beach", 1), Z("Paleto Forest", 1)));

            map.gangs.Add(Gang("Mafia arménienne", MapRegion.ouest, 4,
                "Peu d'hommes, beaucoup d'argent : arnaques et concessions dans les beaux quartiers de l'ouest (Morningwood, Del Perro, Richman).",
                new[] { "Kkangpae", "Vagos", "Rockford Hills (zone de transition)" },
                Z("Morningwood", 4), Z("Del Perro", 3), Z("Richman", 4)));

            map.gangs.Add(Gang("Kkangpae", MapRegion.centre, 4,
                "Mafia coréenne de Little Seoul : petit territoire très rentable et stratégique, au contact du centre-ville.",
                new[] { "Mafia arménienne", "Mission Row (zone de transition)", "Little Seoul Construction (zone de transition)" },
                Z("Little Seoul", 5), Z("Pillbox Hill", 3)));

            map.gangs.Add(Gang("Vagos", MapRegion.sudOuest, 3,
                "Gang latino de la côte sud-ouest : QG à Vespucci, avant-poste à La Puerta face aux Families. Éloigné de son fief historique de Rancho pour étaler les gangs sur la carte.",
                new[] { "Families", "Mafia arménienne", "Vespucci Beach (zone de transition)" },
                Z("Vespucci", 3), Z("La Puerta", 2), Z("Vespucci Canals", 2)));

            map.gangs.Add(Gang("Ballas", MapRegion.sud, 3,
                "Ennemis historiques des Families : Rancho et le port de Banning, collés à Davis pour garder la rivalité vivante.",
                new[] { "Families", "Marabunta Grande", "Elysian Island (zone de transition)" },
                Z("Rancho", 4), Z("Banning", 3)));

            map.gangs.Add(Gang("Marabunta Grande", MapRegion.est, 3,
                "Gang salvadorien de l'est de Los Santos : collines d'El Burro, Murrieta Heights et la zone industrielle de Cypress Flats.",
                new[] { "Ballas", "La Mesa (zone de transition)", "Mirror Park (zone de transition)" },
                Z("El Burro Heights", 3), Z("Murrieta Heights", 2), Z("Cypress Flats", 2)));

            map.gangs.Add(Gang("Families", MapRegion.sud, 3,
                "Le gang de Grove Street et de Forum Drive : Chamberlain Hills, Strawberry, Davis. Si Franklin prend ce nom, ces quartiers sont les siens.",
                new[] { "Ballas", "Vagos", "Mission Row (zone de transition)" },
                Z("Chamberlain Hills", 3), Z("Strawberry", 2), Z("Davis", 2)));

            map.transitionZones.AddRange(new[]
            {
                "Grapeseed", "Harmony", "Rockford Hills", "Mission Row", "Little Seoul Construction", "Textile City",
                "Vespucci Beach", "Elysian Island", "La Mesa", "Mirror Park", "East Vinewood",
            });

            // ---------------- hideouts ----------------
            const string REC = "pointEnregistre", PROV = "provisoire";

            // NORD — The Lost MC
            map.hideouts.Add(H("lost_stabcity", "Stab City", "The Lost MC", HideoutSize.large, true, 50.1f, 3519.1f, 54.4f, REC, "Camp de caravanes"));
            map.hideouts.Add(H("lost_sandy", "Sandy Shores", "The Lost MC", HideoutSize.medium, false, 1859.6f, 3786.4f, 32.9f, REC, "Garage de Sandy"));
            map.hideouts.Add(H("lost_desert", "Grand Senora Desert", "The Lost MC", HideoutSize.small, false, 975.8f, 3061.8f, 39.3f, REC, "Cache du désert"));

            // NORD-OUEST — Rednecks
            map.hideouts.Add(H("red_paleto", "Paleto Bay", "Rednecks", HideoutSize.medium, true, -233.4f, 6234.5f, 31.5f, REC, "Arrière-cour de Paleto"));
            map.hideouts.Add(H("red_procopio", "Procopio Beach", "Rednecks", HideoutSize.small, false, 862.9f, 6568.0f, 8.0f, REC, "Cabane de la plage"));
            map.hideouts.Add(H("red_forest", "Paleto Forest", "Rednecks", HideoutSize.small, false, -450.0f, 6002.3f, 31.5f, REC, "Cache de la scierie"));

            // OUEST — Mafia arménienne
            map.hideouts.Add(H("arm_morningwood", "Morningwood", "Mafia arménienne", HideoutSize.medium, true, -1323.8f, -252.3f, 42.3f, REC, "Bureau de Morningwood"));
            map.hideouts.Add(H("arm_delperro", "Del Perro", "Mafia arménienne", HideoutSize.small, false, -1306.6f, -704.9f, 25.3f, REC, "Arrière-boutique de Del Perro"));
            map.hideouts.Add(H("arm_richman", "Richman", "Mafia arménienne", HideoutSize.small, false, -1469.6f, 25.0f, 53.6f, REC, "Villa de Richman"));

            // CENTRE — Kkangpae
            map.hideouts.Add(H("kor_littleseoul", "Little Seoul", "Kkangpae", HideoutSize.medium, true, -588.9f, -798.9f, 26.1f, REC, "Karaoké de Little Seoul"));
            map.hideouts.Add(H("kor_pillbox", "Pillbox Hill", "Kkangpae", HideoutSize.small, false, -4.9f, -1086.3f, 26.7f, REC, "Parking de Pillbox"));

            // SUD-OUEST — Vagos
            map.hideouts.Add(H("vag_lapuerta", "La Puerta", "Vagos", HideoutSize.small, false, -374.3f, -1889.2f, 29.9f, REC, "Entrepôt de La Puerta"));
            map.hideouts.Add(H("vag_vespucci", "Vespucci", "Vagos", HideoutSize.medium, true, -1327.2f, -1218.8f, 7.1f, REC, "QG de Vespucci"));
            map.hideouts.Add(H("vag_canals", "Vespucci Canals", "Vagos", HideoutSize.small, false, -993.4f, -1088.9f, 2.2f, REC, "Maison des canaux"));

            // SUD — Ballas
            map.hideouts.Add(H("bal_rancho", "Rancho", "Ballas", HideoutSize.medium, true, 577.0f, -1738.0f, 29.0f, PROV, "QG de Rancho"));
            map.hideouts.Add(H("bal_banning", "Banning", "Ballas", HideoutSize.small, false, 202.4f, -2205.7f, 6.0f, REC, "Hangar de Banning"));

            // EST — Marabunta Grande
            map.hideouts.Add(H("mar_elburro", "El Burro Heights", "Marabunta Grande", HideoutSize.medium, true, 1476.7f, -1917.8f, 71.5f, REC, "Maison d'El Burro"));
            map.hideouts.Add(H("mar_murrieta", "Murrieta Heights", "Marabunta Grande", HideoutSize.small, false, 1131.7f, -1236.2f, 21.5f, REC, "Cache de Murrieta"));
            map.hideouts.Add(H("mar_cypress", "Cypress Flats", "Marabunta Grande", HideoutSize.small, false, 975.3f, -2360.6f, 31.8f, REC, "Dépôt de Cypress Flats"));

            // SUD — Families (Franklin's gang in the current save)
            map.hideouts.Add(H("fam_chamberlain", "Chamberlain Hills", "Families", HideoutSize.large, true, -195.0f, -1556.1f, 35.0f, REC, "QG de Chamberlain"));
            // these two sit on add-on MLO interiors (mods/update/x64/dlcpacks): the entrance starts on the building and moves to its door in game
            map.hideouts.Add(H("fam_strawberry", "Strawberry", "Families", HideoutSize.medium, false, -26.96f, -1403.19f, 29.5f, "mlo", "Entrepôt de Strawberry"));
            map.hideouts.Add(H("fam_davis", "Davis", "Families", HideoutSize.small, false, 80.65f, -1963.42f, 20.2f, "mlo", "Maison de Grove Street"));
            // FiveM MLO converted to a story-mode pack with tools/RpfPack
            map.hideouts.Add(H("fam_basement", "Chamberlain Hills", "Families", HideoutSize.medium, false, -209.0f, -1617.0f, 33.6f, "mlo", "Sous-sol de Chamberlain"));
            // removed 2026-12-10 (motel never usable in game): map.hideouts.Add(H("fam_motel", "Rancho", "Families", HideoutSize.medium, false, 374.8f, -1800.0f, 29.2f, "mlo", "Motel de Rancho"));

            // gangs' own add-on buildings (third pack), owned by their gang whatever the territory
            map.hideouts.Add(H("vag_hideout", "Rancho", "Vagos", HideoutSize.medium, true, 438.5f, -1890.8f, 31.0f, "mlo", "QG des Vagos"));
            map.hideouts.Add(H("kor_tuner", "Little Seoul", "Kkangpae", HideoutSize.medium, true, -598.9f, -1051.2f, 22.0f, "mlo", "Garage de Little Seoul"));
            map.hideouts.Add(H("bal_stash", "Downtown Vinewood", "Ballas", HideoutSize.small, true, 511.8f, 172.4f, 100.0f, "mlo", "Planque des Ballas"));
            // fourth pack: headquarters for the gangs that had none (owners to be reviewed later)
            // removed 2026-12-10: the pack never loads its map in story mode (audit: no interior, no building)
            // map.hideouts.Add(H("arm_mafiabase", "Elysian Island", "Mafia arménienne", HideoutSize.large, true, -81.8f, -2556.0f, 7.0f, "mlo", "Base secrète des docks"));
            // removed 2026-12-10 (interior never found in game): arm_port
            // removed 2026-12-10 (SLTH warehouse failed in game): arm_warehouse
            map.hideouts.Add(H("arm_simeon", "Pillbox Hill", "Mafia arménienne", HideoutSize.large, true, -44.0f, -1097.0f, 26.4f, "mlo", "Concession de Simeon"));
            map.hideouts.Add(H("lost_bar", "Paleto Bay", "The Lost MC", HideoutSize.large, true, -21.0f, 6477.0f, 31.0f, "mlo", "Bar des Lost"));
            // removed 2026-12-10 (trailer pack failed in game)
            map.hideouts.Add(H("red_yellowjack", "Sandy Shores", "Rednecks", HideoutSize.medium, true, 1986.0f, 3051.0f, 47.2f, "mlo", "Yellow Jack Inn"));
            // map.hideouts.Add(H("red_trailer", "Alamo Sea", "Rednecks", HideoutSize.medium, true, 1431.3f, 4373.5f, 44.0f, "mlo", "Caravane de l'Alamo"));
            map.hideouts.Add(H("mar_mirror", "Mirror Park", "Marabunta Grande", HideoutSize.medium, true, 809.0f, -493.7f, 29.0f, "mlo", "Planque de Mirror Park"));
            // third wave (2026-12-10): walk-in interiors of the base game
            map.hideouts.Add(H("lost_clubhouse", "East Vinewood", "The Lost MC", HideoutSize.medium, false, 982.0f, -103.0f, 74.8f, "mlo", "Clubhouse des Lost"));
            map.hideouts.Add(H("red_trevor", "Sandy Shores", "Rednecks", HideoutSize.small, false, 1973.0f, 3816.0f, 33.4f, "mlo", "Caravane de Trevor"));
            map.hideouts.Add(H("vag_ranch", "Tataviam Mountains", "Vagos", HideoutSize.large, false, 1396.0f, 1141.0f, 114.3f, "mlo", "Ranch Madrazo"));
            map.hideouts.Add(H("bal_unicorn", "Strawberry", "Ballas", HideoutSize.medium, false, 120.0f, -1290.0f, 29.3f, "mlo", "Vanilla Unicorn"));
            map.hideouts.Add(H("arm_tequila", "West Vinewood", "Mafia arménienne", HideoutSize.medium, false, -562.0f, 282.0f, 83.0f, "mlo", "Tequi-la-la"));
            foreach (string id in new[] { "vag_hideout", "kor_tuner", "bal_stash", "arm_simeon", "lost_bar", "red_yellowjack", "mar_mirror",
                                          "lost_clubhouse", "red_trevor", "vag_ranch", "bal_unicorn", "arm_tequila" }) map.GetHideout(id).fixedOwner = true;

            AddDefaultInteriors(map);
            AddDefaultBuildings(map);
            AddDefaultLabs(map);
            EnsureAllIndoor(map);

            // only places with real doors you push open (add-on MLO buildings) are kept; the rest is removed
            map.hideouts.RemoveAll(h => { InteriorDef i = map.GetInterior(h.interiorId); return i == null || !i.inPlace; });
            // the Families warehouse becomes the Families headquarters
            HideoutDef hq = map.GetHideout("fam_strawberry");
            if (hq != null) { hq.isMain = true; hq.size = HideoutSize.large; hq.importance = 3; hq.label = "QG de Strawberry"; }
            return map;
        }

        /// <summary>
        /// Online interiors (GTA Online DLC, present in the game files). Coordinates, IPL and entity set names come from
        /// github.com/Bob74/bob74_ipl (dlc_bikers/*.lua, dlc_import/vehicle_warehouse.lua). Whether they load in story mode
        /// is checked by the game at every entry; if one does not load, the hideout falls back to its exterior.
        /// </summary>
        private static void AddDefaultInteriors(EmpireMapConfig map)
        {
            map.interiors.Add(I("meth", "Laboratoire de meth", 1009.5f, -3196.6f, -38.99682f,
                new[] { "bkr_biker_interior_placement_interior_2_biker_dlc_int_ware01_milo" },
                "meth_lab_basic", "meth_lab_upgrade", "meth_lab_empty", "meth_lab_setup", "meth_lab_security_high", "meth_lab_production"));

            var weedSets = new List<string> { "weed_standard_equip", "weed_upgrade_equip", "weed_low_security", "weed_security_upgrade",
                "weed_production", "weed_set_up", "weed_drying", "weed_chairs" };
            foreach (char p in "abcdefghi")
            {
                weedSets.Add("weed_growth" + p + "_stage1"); weedSets.Add("weed_growth" + p + "_stage2"); weedSets.Add("weed_growth" + p + "_stage3");
                weedSets.Add("light_growth" + p + "_stage23_standard"); weedSets.Add("light_growth" + p + "_stage23_upgrade");
                weedSets.Add("weed_hose" + p);
            }
            map.interiors.Add(I("weed", "Ferme de cannabis", 1051.491f, -3196.536f, -39.14842f,
                new[] { "bkr_biker_interior_placement_interior_3_biker_dlc_int_ware02_milo" }, weedSets.ToArray()));

            map.interiors.Add(I("coke", "Atelier de cocaïne", 1093.6f, -3196.6f, -38.99841f,
                new[] { "bkr_biker_interior_placement_interior_4_biker_dlc_int_ware03_milo" },
                "set_up", "equipment_basic", "coke_press_basic", "production_basic", "table_equipment", "security_low", "security_high",
                "coke_cut_01", "coke_cut_02", "coke_cut_03", "coke_cut_04", "coke_cut_05"));

            map.interiors.Add(I("counterfeit", "Imprimerie clandestine", 1121.897f, -3195.338f, -40.4025f,
                new[] { "bkr_biker_interior_placement_interior_5_biker_dlc_int_ware04_milo" },
                "counterfeit_standard_equip_no_prod", "counterfeit_standard_equip", "counterfeit_upgrade_equip_no_prod", "counterfeit_upgrade_equip",
                "counterfeit_low_security", "counterfeit_security", "counterfeit_setup", "special_chairs", "money_cutter", "dryera_on", "counterfeit_cashpile100a"));

            map.interiors.Add(I("documents", "Bureau de faussaires", 1165f, -3196.6f, -39.01306f,
                new[] { "bkr_biker_interior_placement_interior_6_biker_dlc_int_ware05_milo" },
                "interior_basic", "interior_upgrade", "equipment_basic", "equipment_upgrade", "security_low", "security_high",
                "production", "set_up", "clutter", "chair01", "chair02", "chair03", "chair04", "chair05", "chair06", "chair07"));

            var clubStashes1 = new List<string> { "walls_02", "furnishings_01", "decorative_01", "mural_01" };
            foreach (string s in new[] { "meth", "cash", "weed", "coke", "counterfeit", "id" })
                for (int n = 1; n <= 3; n++) clubStashes1.Add(s + "_stash" + n);
            map.interiors.Add(I("clubhouse1", "Clubhouse (version 1)", 1107.04f, -3157.399f, -37.51859f,
                new[] { "bkr_biker_interior_placement_interior_0_biker_dlc_int_01_milo" }, clubStashes1.ToArray()));

            var clubStashes2 = new List<string> { "walls_01", "lower_walls_default", "furnishings_02", "decorative_02", "mural_09", "no_mod_booth", "no_gun_locker" };
            foreach (string s in new[] { "meth", "cash", "weed", "coke", "counterfeit", "id" })
                foreach (string size in new[] { "small", "medium", "large" }) clubStashes2.Add(s + "_" + size);
            map.interiors.Add(I("clubhouse2", "Clubhouse (version 2)", 998.4809f, -3164.711f, -38.90733f,
                new[] { "bkr_biker_interior_placement_interior_1_biker_dlc_int_02_milo" }, clubStashes2.ToArray()));

            map.interiors.Add(I("vehwarehouse_upper", "Entrepôt (étage)", 994.5925f, -3002.594f, -39.64699f,
                new[] { "imp_impexp_interior_placement_interior_1_impexp_intwaremed_milo_" },
                "branded_style_set", "basic_style_set", "urban_style_set", "car_floor_hatch", "door_blocker"));

            map.interiors.Add(I("vehwarehouse_lower", "Entrepôt (sous-sol)", 969.5376f, -3000.411f, -48.64689f,
                new[] { "imp_impexp_interior_placement_interior_3_impexp_int_02_milo_" },
                "pump_01", "pump_02", "pump_03", "pump_04", "pump_05", "pump_06", "pump_07", "pump_08"));

            // add-on MLO interiors by DaMax_xY (gta5-mods.com), installed in mods/update/x64/dlcpacks. They stand inside their real
            // building (no IPL to request); positions are the centres read from their .ymap files. Without the mods folder they fail to
            // load and the hideout falls back to its outdoor version.
            map.interiors.Add(Mlo("mlo_grove", "Maison de Grove Street (sous-sol)", 80.65f, -1963.42f, 20.19f, "gta5-mods.com : [MLO] Ballas Gang House (DaMax_xY)"));
            map.interiors.Add(Mlo("mlo_families", "Entrepôt des Families", -26.96f, -1403.19f, 31.95f, "gta5-mods.com : [MLO] Davis Gang Interior (DaMax_xY)"));

            // second pack (gta5-mods.com): positions read from the .ymap files
            // (the "4x Drug Lab" pack was removed: it crashed the game around La Mesa)
            map.interiors.Add(Mlo("mlo_weedlab", "Labo de beuh caché", 1149.10f, -1657.95f, 37.20f, "gta5-mods.com : [MLO] Hidden Weed Lab (mineride)"));
            map.interiors.Add(Mlo("mlo_outpost", "Avant-poste", 173.70f, 2790.50f, 47.10f, "gta5-mods.com : [MLO] Gang Outpost (United_Place)"));
            // the motel only ships its single-player archive: the game finds the exact interior inside this box the first time Franklin comes near
            var motel = Mlo("mlo_motel", "Motel des Crips", 374.8f, -1800.0f, 29.2f, "gta5-mods.com : [MLO] Crips Gang Motel (Adis12)");
            motel.searchMin = new Vector3(345.0f, -1830.0f, 26.0f);
            motel.searchMax = new Vector3(405.0f, -1770.0f, 38.0f);
            map.interiors.Add(motel);

            // third pack: one building per gang that had none
            map.interiors.Add(Mlo("mlo_pvagos", "QG des Vagos", 438.5f, -1890.8f, 32.9f, "gta5-mods.com : [MLO] Vagos Hideout (PablitoMamutoPaputo)"));
            map.interiors.Add(Mlo("mlo_tuner", "Garage de Little Seoul", -598.9f, -1051.2f, 25.4f, "gta5-mods.com : [MLO] Small Tuner Little Seoul (Herr_joe)"));
            map.interiors.Add(Mlo("mlo_jcstash", "Planque des Ballas", 511.8f, 172.4f, 101.2f, "gta5-mods.com : [MLO] JC's Stash House (Jc3live)"));

            // fourth pack (positions read from the .ymap files)
            map.interiors.Add(Mlo("mlo_mafiabase", "Base secrète des docks", -81.8f, -2556.0f, 7.5f, "gta5-mods.com : [MLO] Secret Weed Plantation / Secret Mafia Base (MrTrue)"));
            // base-game interior (no pack): Simeon's Premium Deluxe Motorsport, the Armenian mob's front
            // second wave of labs: the game finds the rooms inside each box (extents read from the .ymap files)
            AddBoxed(map, "mlo_cokelab", "Labo de coke de Murrieta", 883.2f, -1140.0f, 26.2f, 870.1f, -1149.5f, 23.1f, 896.3f, -1130.4f, 29.3f, "gta5-mods.com : [MLO] Enhanced Coke Lab (dvd6789)");
            // AddBoxed(map, "mlo_bikergarage", "Garage biker de Paleto", 27.3f, 6464.5f, 34.1f, -4.6f, 6432.5f, 30.2f, 59.3f, 6496.4f, 37.9f, "gta5-mods.com : [MLO] Biker Mechanics Paleto");
            AddBoxed(map, "mlo_cave", "Usine de la grotte", 3079.0f, 4015.1f, 63.2f, 3054.1f, 3984.8f, 58.0f, 3103.9f, 4045.5f, 68.3f, "gta5-mods.com : [MLO] Secret Drug Factory (MrTrue)");
            AddBoxed(map, "mlo_drugfarm", "Ferme de la Route 68", -33.8f, 2881.1f, 56.3f, -43.8f, 2870.3f, 50.4f, -23.8f, 2891.9f, 62.1f, "gta5-mods.com : [MLO] Drug Farm (IAKKOISEMY)");
            AddBoxed(map, "mlo_weedfarm", "Ferme de beuh de La Mesa", 988.3f, -1559.6f, 32.9f, 980.3f, -1572.8f, 29.8f, 996.3f, -1546.4f, 36.0f, "gta5-mods.com : [MLO] Weed Farm (ZQ)");
            AddBoxed(map, "mlo_workshop", "Atelier de Sandy Shores", 2526.4f, 4119.3f, 39.9f, 2510.0f, 4100.0f, 35.0f, 2545.0f, 4140.0f, 48.0f, "gta5-mods.com : [MLO] Sandy Shores Workshop (DaMax_xY)");
            // AddBoxed(map, "mlo_rockford", "Réserve de Rockford", -489.9f, 294.4f, 84.1f, -497.0f, 287.0f, 81.0f, -483.0f, 301.0f, 89.0f, "gta5-mods.com : [MLO] Sneaky Storage Stash (Western_), version solo convertie");
            var basement = Mlo("mlo_basement", "Sous-sol de Chamberlain", -209.0f, -1617.0f, 33.6f, "gta5-mods.com : [MLO] Grove Street Gang Basement (Western_), version FiveM convertie");
            basement.searchMin = new Vector3(-216.5f, -1627.0f, 30.0f);
            basement.searchMax = new Vector3(-201.5f, -1607.0f, 37.0f);
            map.interiors.Add(basement);
            var simeon = Mlo("mlo_simeon", "Concession de Simeon", -44.0f, -1097.0f, 27.3f, "jeu de base : Premium Deluxe Motorsport");
            simeon.searchMin = new Vector3(-62.0f, -1118.0f, 25.0f);
            simeon.searchMax = new Vector3(-24.0f, -1084.0f, 32.0f);
            map.interiors.Add(simeon);
            var slth = Mlo("mlo_slth", "Entrepôt de Cypress Flats", 939.9f, -1476.0f, 32.7f, "gta5-mods.com : [MLO] Warehouse Interior (SLTH)");
            // the game finds the rooms inside this box (the file only gives the building's origin)
            slth.searchMin = new Vector3(910.0f, -1506.0f, 27.0f);
            slth.searchMax = new Vector3(970.0f, -1446.0f, 44.0f);
            // map.interiors.Add(slth);  // failed in game
            map.interiors.Add(Mlo("mlo_mirror", "Planque de Mirror Park", 810.0f, -492.2f, 30.7f, "gta5-mods.com : [MLO] Mirror Park Hideout (smeggo)"));
            // base-game interior (no pack): the Yellow Jack Inn, Sandy Shores
            var yj = Mlo("mlo_yellowjack", "Yellow Jack Inn", 1986.0f, 3051.0f, 47.2f, "jeu de base : Yellow Jack Inn");
            yj.searchMin = new Vector3(1972.0f, 3035.0f, 44.0f);
            yj.searchMax = new Vector3(2002.0f, 3065.0f, 53.0f);
            map.interiors.Add(yj);
            // map.interiors.Add(Mlo("mlo_trailer", "Caravane de l'Alamo", 1431.3f, 4373.5f, 45.3f, "gta5-mods.com : [MLO] Meth Lab Trailer (BrunXGDG)"));
            map.interiors.Add(Mlo("mlo_secretmeth", "Labo de meth caché", 2710.7f, 5226.1f, 49.9f, "gta5-mods.com : [MLO] Secret Meth Lab (MrTrue)"));
            // the bar's exact interior is found in game inside its building's box
            var lostBar = Mlo("mlo_lostbar", "Bar des Lost", -21.0f, 6477.0f, 33.0f, "gta5-mods.com : [MLO] Lost MC Bar Paleto Bay (cc-customs)");
            lostBar.searchMin = new Vector3(-31.0f, 6467.9f, 30.4f);
            lostBar.searchMax = new Vector3(-10.0f, 6490.0f, 38.0f);
            map.interiors.Add(lostBar);

            // third wave (2026-12-10): two downloaded weed shops (collisions checked: base names are the live ones)
            map.interiors.Add(Mlo("mlo_legionweed", "Clinique de beuh de Legion", 378.6f, -822.0f, 30.1f, "gta5-mods.com : [MLO] Legion Weed Clinic (Bamboozle)"));
            AddBoxed(map, "mlo_weedshop", "Boutique de Mission Row", 354.5f, -1017.3f, 29.5f, 340.0f, -1032.0f, 26.0f, 370.0f, -1002.0f, 36.0f, "gta5-mods.com : [MLO] Weed Shop (TheSupreme)");
            // and walk-in interiors of the base game (no download, no collision risk); the game finds each one inside its box
            AddBoxed(map, "mlo_lostclub", "Clubhouse des Lost", 982.0f, -103.0f, 74.8f, 962.0f, -125.0f, 70.0f, 1002.0f, -82.0f, 82.0f, "jeu de base : clubhouse des Lost, East Vinewood");
            AddBoxed(map, "mlo_trevorlab", "Labo de Trevor", 1391.0f, 3608.0f, 38.9f, 1378.0f, 3594.0f, 33.0f, 1405.0f, 3622.0f, 44.0f, "jeu de base : labo de meth derrière le Liquor Ace");
            AddBoxed(map, "mlo_trevortrailer", "Caravane de Trevor", 1973.0f, 3816.0f, 33.4f, 1962.0f, 3805.0f, 30.0f, 1984.0f, 3827.0f, 38.0f, "jeu de base : caravane de Trevor");
            AddBoxed(map, "mlo_lester", "Usine de Murrieta", 707.0f, -965.0f, 30.4f, 688.0f, -990.0f, 26.0f, 730.0f, -940.0f, 42.0f, "jeu de base : usine de textile de Lester");
            AddBoxed(map, "mlo_recycle", "Centre de recyclage", -598.0f, -1608.0f, 27.0f, -625.0f, -1640.0f, 22.0f, -570.0f, -1580.0f, 36.0f, "jeu de base : centre de recyclage de La Puerta");
            AddBoxed(map, "mlo_ranch", "Ranch Madrazo", 1396.0f, 1141.0f, 114.3f, 1378.0f, 1122.0f, 109.0f, 1416.0f, 1162.0f, 124.0f, "jeu de base : ranch de Martin Madrazo");
            AddBoxed(map, "mlo_unicorn", "Vanilla Unicorn", 120.0f, -1290.0f, 29.3f, 95.0f, -1312.0f, 25.0f, 138.0f, -1268.0f, 35.0f, "jeu de base : Vanilla Unicorn");
            AddBoxed(map, "mlo_tequila", "Tequi-la-la", -562.0f, 282.0f, 83.0f, -580.0f, 262.0f, 77.0f, -543.0f, 302.0f, 92.0f, "jeu de base : Tequi-la-la");
        }

        private static InteriorDef Mlo(string id, string label, float x, float y, float z, string source)
        {
            return new InteriorDef { id = id, label = label, position = new Vector3(x, y, z), source = source, inPlace = true };
        }

        private static InteriorDef I(string id, string label, float x, float y, float z, string[] ipls, params string[] allSets)
        {
            return new InteriorDef
            {
                id = id, label = label,
                position = new Vector3(x, y, z),
                ipls = new List<string>(ipls),
                allEntitySets = new List<string>(allSets),
                source = "github.com/Bob74/bob74_ipl",
            };
        }

        /// <summary>which building each hideout is, its interior (if any), its look and its security</summary>
        private static void AddDefaultBuildings(EmpireMapConfig map)
        {
            // ---- NORD: The Lost MC
            B(map, "lost_stabcity", BuildingType.clubhouse, "Clubhouse des Lost", 3, "clubhouse2",
                Sets("walls_01", "lower_walls_default", "furnishings_02", "decorative_02", "mural_09", "no_mod_booth", "no_gun_locker", "meth_medium", "cash_small", "weed_small"),
                T("walls_01", 8), T("lower_walls_default", 8), T("furnishings_02", 8));
            B(map, "lost_sandy", BuildingType.garage, "Garage clandestin de Sandy", 2, "vehwarehouse_lower", Sets("pump_01", "pump_02", "pump_03", "pump_04"));
            B(map, "lost_desert", BuildingType.caravane, "Caravane isolée du désert", 1, "", Sets());

            // ---- NORD-OUEST: Rednecks
            B(map, "red_paleto", BuildingType.laboratoire, "Labo de meth de Paleto", 2, "meth", Sets("meth_lab_basic", "meth_lab_setup", "meth_lab_production"));
            B(map, "red_procopio", BuildingType.cabane, "Cabane de pêcheur", 1, "", Sets());
            B(map, "red_forest", BuildingType.cabane, "Camp de la scierie", 0, "", Sets());

            // ---- OUEST: Mafia arménienne
            B(map, "arm_morningwood", BuildingType.bureau, "Bureau de faussaires", 3, "documents",
                Sets("interior_upgrade", "equipment_upgrade", "security_high", "production", "set_up", "clutter", "chair01", "chair02", "chair03", "chair04"));
            B(map, "arm_delperro", BuildingType.commerce, "Imprimerie derrière la boutique", 2, "counterfeit",
                Sets("counterfeit_standard_equip", "counterfeit_low_security", "counterfeit_setup", "special_chairs", "money_cutter", "dryera_on", "counterfeit_cashpile100a"));
            B(map, "arm_richman", BuildingType.villa, "Villa de Richman", 2, "", Sets());

            // ---- CENTRE: Kkangpae
            B(map, "kor_littleseoul", BuildingType.commerce, "Arrière-boutique du karaoké", 3, "coke",
                Sets("set_up", "equipment_basic", "coke_press_basic", "production_basic", "table_equipment", "security_high", "coke_cut_01", "coke_cut_02", "coke_cut_03"));
            B(map, "kor_pillbox", BuildingType.parking, "Parking de Pillbox", 1, "", Sets());

            // ---- SUD-OUEST: Vagos
            B(map, "vag_vespucci", BuildingType.maison, "QG des Vagos", 3, "clubhouse1",
                Sets("walls_02", "furnishings_01", "decorative_01", "mural_01", "meth_stash1", "coke_stash1", "cash_stash1"),
                T("walls_02", 3), T("furnishings_01", 3));
            B(map, "vag_lapuerta", BuildingType.entrepot, "Entrepôt de La Puerta", 2, "vehwarehouse_upper", Sets("basic_style_set", "car_floor_hatch"));
            B(map, "vag_canals", BuildingType.maison, "Maison des canaux", 1, "", Sets());

            // ---- SUD: Ballas
            var ballasWeed = new List<string> { "weed_standard_equip", "weed_low_security", "weed_production", "weed_set_up", "weed_drying", "weed_chairs" };
            foreach (char p in "abcdef") { ballasWeed.Add("weed_growth" + p + "_stage3"); ballasWeed.Add("light_growth" + p + "_stage23_standard"); ballasWeed.Add("weed_hose" + p); }
            B(map, "bal_rancho", BuildingType.laboratoire, "Ferme à beuh de Rancho", 3, "weed", ballasWeed);
            B(map, "bal_banning", BuildingType.hangar, "Hangar du port", 1, "", Sets());

            // ---- EST: Marabunta Grande
            B(map, "mar_elburro", BuildingType.laboratoire, "Labo de la Marabunta", 3, "meth",
                Sets("meth_lab_upgrade", "meth_lab_setup", "meth_lab_security_high", "meth_lab_production"));
            B(map, "mar_murrieta", BuildingType.maison, "Cache de Murrieta", 1, "", Sets());
            B(map, "mar_cypress", BuildingType.entrepot, "Dépôt de Cypress Flats", 2, "vehwarehouse_upper", Sets("urban_style_set"));

            // ---- SUD: Families (Franklin)
            B(map, "fam_chamberlain", BuildingType.maison, "QG de Chamberlain", 2, "clubhouse1",
                Sets("walls_02", "furnishings_01", "decorative_01", "mural_01", "weed_stash1", "cash_stash1"),
                T("walls_02", 3), T("furnishings_01", 3));
            B(map, "fam_strawberry", BuildingType.entrepot, "Entrepôt des Families", 2, "mlo_families", Sets());
            B(map, "fam_davis", BuildingType.maison, "Maison de Grove Street", 2, "mlo_grove", Sets());
            // B(map, "fam_motel", BuildingType.maison, "Motel de Rancho", 2, "mlo_motel", Sets());
            B(map, "vag_hideout", BuildingType.maison, "QG des Vagos", 3, "mlo_pvagos", Sets());
            B(map, "kor_tuner", BuildingType.garage, "Garage de Little Seoul", 3, "mlo_tuner", Sets());
            B(map, "bal_stash", BuildingType.garage, "Planque des Ballas", 2, "mlo_jcstash", Sets());
            B(map, "fam_basement", BuildingType.maison, "Sous-sol de Chamberlain", 2, "mlo_basement", Sets());
            B(map, "arm_simeon", BuildingType.entrepot, "Concession de Simeon", 3, "mlo_simeon", Sets());
            // B(map, "arm_mafiabase", BuildingType.entrepot, "Base secrète des docks", 3, "mlo_mafiabase", Sets());
            B(map, "lost_bar", BuildingType.clubhouse, "Bar des Lost", 3, "mlo_lostbar", Sets());
            B(map, "red_yellowjack", BuildingType.maison, "Yellow Jack Inn", 2, "mlo_yellowjack", Sets());
            // B(map, "red_trailer", BuildingType.caravane, "Caravane de l'Alamo", 2, "mlo_trailer", Sets());
            B(map, "mar_mirror", BuildingType.maison, "Planque de Mirror Park", 2, "mlo_mirror", Sets());
            B(map, "lost_clubhouse", BuildingType.clubhouse, "Clubhouse des Lost", 2, "mlo_lostclub", Sets());
            B(map, "red_trevor", BuildingType.caravane, "Caravane de Trevor", 1, "mlo_trevortrailer", Sets());
            B(map, "vag_ranch", BuildingType.maison, "Ranch Madrazo", 3, "mlo_ranch", Sets());
            B(map, "bal_unicorn", BuildingType.maison, "Vanilla Unicorn", 2, "mlo_unicorn", Sets());
            B(map, "arm_tequila", BuildingType.maison, "Tequi-la-la", 2, "mlo_tequila", Sets());
        }

        /// <summary>
        /// drug labs in the countryside, owned by a gang whatever the territory. Positions are the in-world ground markers of the
        /// old rural quartiers (recorded by the mod author); the entrance moves to a real door or gets checked when Franklin comes near.
        /// </summary>
        private static void AddDefaultLabs(EmpireMapConfig map)
        {
            // labs standing in add-on MLO buildings (doors open, walked into)
            MloLab(map, "lab_route68", "Grand Senora Desert", "The Lost MC", HideoutSize.medium, 173.70f, 2790.50f, 47.10f, "Avant-poste des Lost", "meth", 2, "mlo_outpost");
            MloLab(map, "lab_tongva", "Murrieta Heights", "none", HideoutSize.small, 1149.10f, -1657.95f, 37.20f, "Labo de beuh caché", "cannabis", 0, "mlo_weedlab");
            MloLab(map, "lab_secretmeth", "Grapeseed", "Rednecks", HideoutSize.small, 2710.7f, 5226.1f, 49.0f, "Labo de meth caché", "meth", 2, "mlo_secretmeth");
            // second wave (2026-12-10): positions read from each pack's .ymap; owners provisional
            MloLab(map, "lab_cokelab", "Murrieta Heights", "Vagos", HideoutSize.medium, 883.2f, -1140.0f, 26.2f, "Labo de coke de Murrieta", "cocaine", 2, "mlo_cokelab");
            // removed 2026-12-10: overrides ~150 Rockstar biker assets and shares the cs1_03 block with the Lost bar (texture bugs)
            // MloLab(map, "lab_bikergarage", "Paleto Bay", "The Lost MC", HideoutSize.medium, 27.3f, 6464.5f, 34.1f, "Garage biker de Paleto", "meth", 2, "mlo_bikergarage");
            MloLab(map, "lab_cave", "San Chianski Mountain Range", "Mafia arménienne", HideoutSize.medium, 3079.0f, 4015.1f, 63.2f, "Usine de la grotte", "heroine", 3, "mlo_cave");
            MloLab(map, "lab_drugfarm", "Grand Senora Desert", "Ballas", HideoutSize.medium, -33.8f, 2881.1f, 56.3f, "Ferme de la Route 68", "cannabis", 2, "mlo_drugfarm");
            MloLab(map, "lab_weedfarm", "La Mesa", "Marabunta Grande", HideoutSize.medium, 988.3f, -1559.6f, 32.9f, "Ferme de beuh de La Mesa", "cannabis", 2, "mlo_weedfarm");
            MloLab(map, "lab_workshop", "Sandy Shores", "Kkangpae", HideoutSize.small, 2526.4f, 4119.3f, 39.9f, "Atelier de Sandy Shores", "ecstasy", 1, "mlo_workshop");
            // removed 2026-12-10: no collision in the converted interior (Franklin falls through)
            // MloLab(map, "lab_rockford", "Rockford Hills", "Mafia arménienne", HideoutSize.small, -489.9f, 294.4f, 84.1f, "Réserve de Rockford", "cocaine", 2, "mlo_rockford");

            // third wave (2026-12-10)
            MloLab(map, "lab_legion", "Textile City", "Families", HideoutSize.small, 378.6f, -822.0f, 30.1f, "Clinique de beuh de Legion", "cannabis", 1, "mlo_legionweed");
            MloLab(map, "lab_weedshop", "Mission Row", "none", HideoutSize.small, 354.5f, -1017.3f, 29.5f, "Boutique de Mission Row", "cannabis", 0, "mlo_weedshop");
            MloLab(map, "lab_trevor", "Sandy Shores", "The Lost MC", HideoutSize.small, 1391.0f, 3608.0f, 38.9f, "Labo de Trevor", "meth", 2, "mlo_trevorlab");
            MloLab(map, "lab_lester", "Murrieta Heights", "Marabunta Grande", HideoutSize.medium, 707.0f, -965.0f, 30.4f, "Usine de Murrieta", "cocaine", 2, "mlo_lester");
            MloLab(map, "lab_recycle", "La Puerta", "Vagos", HideoutSize.medium, -598.0f, -1608.0f, 27.0f, "Centre de recyclage", "meth", 2, "mlo_recycle");

            Lab(map, "lab_yellowjack", "Yellow Jack Inn", "The Lost MC", HideoutSize.small, 1996.4f, 3058.6f, 47.0f, "Cuisine derrière le Yellow Jack", "meth", 1, "");
            Lab(map, "lab_davisquartz", "Davis Quartz", "The Lost MC", HideoutSize.small, 2718.8f, 2807.2f, 36.3f, "Labo de la carrière", "meth", 2, "");
            Lab(map, "lab_alamo", "Alamo Sea", "Rednecks", HideoutSize.small, 1068.8f, 3608.4f, 33.1f, "Cabane du lac", "meth", 1, "");
            Lab(map, "lab_braddock", "Braddock Pass", "Rednecks", HideoutSize.small, 2439.6f, 5659.8f, 44.7f, "Campement du col", "meth", 1, "");
            Lab(map, "lab_uniongrain", "Union Grain Supply", "Rednecks", HideoutSize.medium, 2906.3f, 4366.8f, 50.3f, "Plantation du silo", "cannabis", 2, "weed",
                "weed_standard_equip", "weed_low_security", "weed_production", "weed_set_up", "weed_drying", "weed_growtha_stage2", "weed_growthb_stage3", "weed_growthc_stage2", "light_growtha_stage23_standard", "light_growthb_stage23_standard");
            Lab(map, "lab_cartel", "Cartel Estate", "Vagos", HideoutSize.medium, 1381.6f, 1149.1f, 114.3f, "Labo du ranch", "cocaine", 3, "coke",
                "set_up", "equipment_basic", "coke_press_basic", "production_basic", "table_equipment", "security_high", "coke_cut_01", "coke_cut_02");
            Lab(map, "lab_calafia", "Calafia Bridge", "Vagos", HideoutSize.small, -178.2f, 4242.3f, 44.9f, "Planque sous le pont", "cocaine", 1, "");
            Lab(map, "lab_palomino", "Palomino Highlands", "Vagos", HideoutSize.small, 2321.1f, -2099.5f, 5.9f, "Labo des collines", "cocaine", 2, "");
            Lab(map, "lab_zancudo", "Zancudo River", "Marabunta Grande", HideoutSize.small, -230.0f, 3013.9f, 19.6f, "Planque de la rivière", "heroine", 2, "");
            Lab(map, "lab_powerstation", "Palmer-Taylor Power Station", "Ballas", HideoutSize.medium, 2724.1f, 1642.0f, 24.6f, "Labo de la centrale", "crack", 2, "coke",
                "set_up", "equipment_basic", "coke_press_basic", "production_basic", "table_equipment", "security_low", "coke_cut_03");
            Lab(map, "lab_chumash", "Chumash", "Kkangpae", HideoutSize.small, -3183.3f, 1250.4f, 11.0f, "Labo de Chumash", "ecstasy", 2, "");
            Lab(map, "lab_palcove", "Paleto Cove", "Kkangpae", HideoutSize.small, -1631.4f, 5458.9f, 16.3f, "Planque de la crique", "ecstasy", 1, "");
            Lab(map, "lab_josiah", "Mount Josiah", "Mafia arménienne", HideoutSize.medium, -1177.1f, 3004.3f, 43.7f, "Atelier du mont Josiah", "cocaine", 3, "coke",
                "set_up", "equipment_basic", "coke_press_basic", "production_basic", "table_equipment", "security_high");
        }

        private static void Lab(EmpireMapConfig map, string id, string zone, string gang, HideoutSize size, float x, float y, float z,
            string building, string drug, int security, string interiorId, params string[] sets)
        {
            HideoutDef h = H(id, zone, gang, size, size != HideoutSize.small, x, y, z, "pointEnregistre", building);
            h.kind = "labo";
            h.drug = drug;
            h.buildingType = BuildingType.laboratoire;
            h.building = building;
            h.securityLevel = security;
            h.interiorId = interiorId;
            h.interiorSets = new List<string>(sets);
            h.isMain = false;
            map.hideouts.Add(h);
        }

        /// <summary>an add-on MLO whose rooms the game locates inside a box when Franklin comes near</summary>
        private static void AddBoxed(EmpireMapConfig map, string id, string label, float x, float y, float z,
            float minX, float minY, float minZ, float maxX, float maxY, float maxZ, string source)
        {
            InteriorDef i = Mlo(id, label, x, y, z, source);
            i.searchMin = new Vector3(minX, minY, minZ);
            i.searchMax = new Vector3(maxX, maxY, maxZ);
            map.interiors.Add(i);
        }

        /// <summary>a lab inside an add-on MLO building: its entrance moves to the real door in game (any quartier)</summary>
        private static void MloLab(EmpireMapConfig map, string id, string zone, string gang, HideoutSize size, float x, float y, float z,
            string building, string drug, int security, string interiorId)
        {
            Lab(map, id, zone, gang, size, x, y, z, building, drug, security, interiorId);
            map.GetHideout(id).positionSource = "mlo";
        }

        /// <summary>
        /// every hideout and lab is entered: places that had no interior get the one that fits them best
        /// (houses: gang clubhouse, villa: office, garages/car parks/hangars/shacks: warehouse, labs: the lab of their drug)
        /// </summary>
        private static void EnsureAllIndoor(EmpireMapConfig map)
        {
            var overrides = new Dictionary<string, string>
            {
                { "lost_desert", "clubhouse2" }, { "red_forest", "meth" }, { "mar_murrieta", "clubhouse2" },
            };

            foreach (HideoutDef h in map.hideouts)
            {
                if (!string.IsNullOrEmpty(h.interiorId)) continue;
                string id;
                if (!overrides.TryGetValue(h.id, out id))
                {
                    if (h.kind == "labo")
                    {
                        switch (h.drug)
                        {
                            case "cannabis": id = "weed"; break;
                            case "meth": case "ecstasy": id = "meth"; break;
                            default: id = "coke"; break; // cocaine, crack, heroin: powder lab
                        }
                    }
                    else
                    {
                        switch (h.buildingType)
                        {
                            case BuildingType.villa: case BuildingType.bureau: case BuildingType.commerce: id = "documents"; break;
                            case BuildingType.caravane: id = "clubhouse2"; break;
                            case BuildingType.parking: case BuildingType.hangar: case BuildingType.entrepot: id = "vehwarehouse_upper"; break;
                            case BuildingType.cabane: case BuildingType.garage: id = "vehwarehouse_lower"; break;
                            default: id = "clubhouse1"; break;
                        }
                    }
                }

                h.interiorId = id;
                h.interiorSets = DefaultLook(id, h);
                h.interiorTints = id == "clubhouse1" ? new List<SetTint> { T("walls_02", 3), T("furnishings_01", 3) } :
                                  id == "clubhouse2" ? new List<SetTint> { T("walls_01", 8), T("lower_walls_default", 8), T("furnishings_02", 8) } :
                                  new List<SetTint>();
            }
        }

        /// <summary>a furnished look for an interior (entity sets taken from github.com/Bob74/bob74_ipl)</summary>
        private static List<string> DefaultLook(string interiorId, HideoutDef h)
        {
            switch (interiorId)
            {
                case "meth": return Sets("meth_lab_basic", "meth_lab_setup", "meth_lab_production");
                case "weed":
                    var w = Sets("weed_standard_equip", "weed_low_security", "weed_production", "weed_set_up", "weed_drying", "weed_chairs");
                    foreach (char p in "abcd") { w.Add("weed_growth" + p + "_stage2"); w.Add("light_growth" + p + "_stage23_standard"); w.Add("weed_hose" + p); }
                    return w;
                case "coke": return Sets("set_up", "equipment_basic", "coke_press_basic", "production_basic", "table_equipment", "security_low", "coke_cut_01");
                case "counterfeit": return Sets("counterfeit_standard_equip", "counterfeit_low_security", "counterfeit_setup", "special_chairs", "money_cutter");
                case "documents": return Sets("interior_basic", "equipment_basic", "security_low", "production", "set_up", "clutter", "chair01", "chair02");
                case "clubhouse1": return Sets("walls_02", "furnishings_01", "decorative_01", "mural_01", h.kind == "labo" ? "meth_stash1" : "cash_stash1");
                case "clubhouse2": return Sets("walls_01", "lower_walls_default", "furnishings_02", "decorative_02", "mural_09", "no_mod_booth", "no_gun_locker", "cash_small");
                case "vehwarehouse_upper": return Sets("basic_style_set", "car_floor_hatch");
                case "vehwarehouse_lower": return Sets("pump_01", "pump_02", "pump_03");
                default: return Sets();
            }
        }

        private static List<string> Sets(params string[] s) { return new List<string>(s); }
        private static SetTint T(string set, int tint) { return new SetTint { entitySet = set, tint = tint }; }

        private static void B(EmpireMapConfig map, string hideoutId, BuildingType type, string building, int security, string interiorId, List<string> sets, params SetTint[] tints)
        {
            HideoutDef h = map.GetHideout(hideoutId);
            if (h == null) return;
            h.buildingType = type;
            h.building = building;
            h.securityLevel = security;
            h.interiorId = interiorId;
            h.interiorSets = sets;
            h.interiorTints = new List<SetTint>(tints);
        }

        #endregion
    }

    public enum BuildingType
    {
        clubhouse,
        laboratoire,
        entrepot,
        garage,
        bureau,
        commerce,
        maison,
        villa,
        caravane,
        cabane,
        hangar,
        parking,
    }

    public class SetTint
    {
        public string entitySet;
        public int tint;
    }

    /// <summary>
    /// an enterable interior. Spawn point and furniture slots are computed by the game on the first successful visit, then saved here.
    /// </summary>
    public class InteriorDef
    {
        public string id, label, source;
        public Vector3 position;
        public List<string> ipls = new List<string>();
        /// <summary>every entity set this interior knows; all are switched off before a hideout's own look is applied</summary>
        public List<string> allEntitySets = new List<string>();
        /// <summary>add-on MLO standing inside its real building: Franklin can also walk in through the door</summary>
        public bool inPlace;
        /// <summary>when set (and not yet located), the game looks for the interior inside this box and moves position there</summary>
        public Vector3 searchMin, searchMax;
        public bool located;

        // filled in game
        public bool verified;
        /// <summary>set for the current session when the interior failed to load; retried at the next game start</summary>
        [System.Xml.Serialization.XmlIgnore]
        public bool unavailable;
        public string lastCheck = "";
        public Vector3 spawnPosition;
        public List<Vector3> slots = new List<Vector3>();
    }

    public enum MapRegion
    {
        nord,
        nordOuest,
        centre,
        est,
        sud,
        sudOuest,
        ouest,
    }

    public enum HideoutSize
    {
        small,
        medium,
        large,
    }

    /// <summary>how a hideout was found. Only proximity exists today; the others are reserved for future features.</summary>
    public enum DiscoverySource
    {
        proximity,
        ownTerritory,
        npcIntel,
        afterFight,
        infiltrationMission,
        crewTip,
        documents,
    }

    public class ZoneClaim
    {
        public string zoneName;
        public int startLevel;
    }

    public class GangTerritory
    {
        public string name;
        public MapRegion region;
        public string mainZone;
        public List<ZoneClaim> zones = new List<ZoneClaim>();
        public List<string> neighbours = new List<string>();
        /// <summary>1 (weak) to 5 (major): used to tune start money and zone levels</summary>
        public int influence;
        public string justification;
    }

    public class HideoutDef
    {
        public string id;
        public string zoneName;
        /// <summary>the gang this hideout belongs to in the default map. At runtime, a hideout belongs to whoever owns its zone.</summary>
        public string gangAtStart;
        public HideoutSize size;
        public bool isMain;
        public int importance;
        public Vector3 position;
        public string positionSource;
        /// <summary>true once the game confirmed the position (right zone, walkable ground)</summary>
        public bool verified;
        public string label;

        // building
        public BuildingType buildingType;
        public string building = "";
        /// <summary>id of an InteriorDef, or empty for an outdoor hideout (containers and gang members around the entrance)</summary>
        public string interiorId = "";
        public List<string> interiorSets = new List<string>();
        public List<SetTint> interiorTints = new List<SetTint>();
        /// <summary>0 = usually empty, 1 = watched, 2 = guarded, 3 = secured (guards, alarm, safe)</summary>
        public int securityLevel = 1;
        /// <summary>outdoor hideouts: container / gang member spots computed by the game on the first visit</summary>
        public List<Vector3> outdoorSlots = new List<Vector3>();
        /// <summary>true once the entrance sits in front of a real door (found by the game, or placed by the player)</summary>
        public bool entryFixed;
        /// <summary>"planque" (belongs to whoever owns its square) or "labo" (owned by a gang whatever the territory)</summary>
        public string kind = "planque";
        /// <summary>belongs to its gang whatever the territory (a gang's own building outside its quartiers)</summary>
        public bool fixedOwner;
        /// <summary>labs: the drug produced there</summary>
        public string drug = "";
        /// <summary>"porteAuto" (door found by the game) or "placeeParToi" (player placed it from the menu)</summary>
        public string entrySource = "";
    }
}
