using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — the gangs of Los Santos as seen in the story, their turf,
    /// and the crew presets Franklin can pick for his own gang.
    /// </summary>
    public static class LoreGangs
    {
        public class LoreGangDef
        {
            public string name;
            public PotentialGangMember.MemberColor color;
            public PotentialGangMember.DressStyle style;
            public string[] pedModels;
            public string[] carModels;
            public Gang.AIUpgradeTendency tendency;
            public int moneyFactor;
        }

        public class CrewPreset
        {
            public string label, description;
            public PotentialGangMember.DressStyle style;
            public string[] pedModels;
            public string[] carModels;
        }

        public class StartZone
        {
            public string zoneName, description;
        }

        public static readonly LoreGangDef[] Gangs =
        {
            new LoreGangDef {
                name = "Families", color = PotentialGangMember.MemberColor.green, style = PotentialGangMember.DressStyle.street,
                pedModels = new[] { "g_m_y_famca_01", "g_m_y_famdnf_01", "g_m_y_famfor_01", "g_f_y_families_01" },
                carModels = new[] { "emperor", "manana", "primo" },
                tendency = Gang.AIUpgradeTendency.balanced, moneyFactor = 5 },
            new LoreGangDef {
                name = "Ballas", color = PotentialGangMember.MemberColor.purple, style = PotentialGangMember.DressStyle.street,
                pedModels = new[] { "g_m_y_ballaorig_01", "g_m_y_ballaeast_01", "g_m_y_ballasout_01", "g_f_y_ballas_01" },
                carModels = new[] { "baller", "buccaneer", "peyote" },
                tendency = Gang.AIUpgradeTendency.moreExpansion, moneyFactor = 7 },
            new LoreGangDef {
                name = "Vagos", color = PotentialGangMember.MemberColor.yellow, style = PotentialGangMember.DressStyle.street,
                pedModels = new[] { "g_m_y_mexgoon_01", "g_m_y_mexgoon_02", "g_m_y_mexgoon_03", "g_m_y_mexgang_01", "g_f_y_vagos_01" },
                carModels = new[] { "chino", "voodoo", "tornado" },
                tendency = Gang.AIUpgradeTendency.toughTurf, moneyFactor = 7 },
            new LoreGangDef {
                name = "Marabunta Grande", color = PotentialGangMember.MemberColor.blue, style = PotentialGangMember.DressStyle.street,
                pedModels = new[] { "g_m_y_salvagoon_01", "g_m_y_salvagoon_02", "g_m_y_salvagoon_03", "g_m_y_salvaboss_01" },
                carModels = new[] { "tornado", "emperor" },
                tendency = Gang.AIUpgradeTendency.bigGuns, moneyFactor = 5 },
            new LoreGangDef {
                name = "The Lost MC", color = PotentialGangMember.MemberColor.black, style = PotentialGangMember.DressStyle.special,
                pedModels = new[] { "g_m_y_lost_01", "g_m_y_lost_02", "g_m_y_lost_03", "g_f_y_lost_01" },
                carModels = new[] { "daemon", "hexer", "gburrito" },
                tendency = Gang.AIUpgradeTendency.toughMembers, moneyFactor = 8 },
            new LoreGangDef {
                name = "Kkangpae", color = PotentialGangMember.MemberColor.white, style = PotentialGangMember.DressStyle.business,
                pedModels = new[] { "g_m_y_korean_01", "g_m_y_korean_02", "g_m_y_korlieut_01", "g_m_m_korboss_01" },
                carModels = new[] { "sultan", "fugitive", "intruder" },
                tendency = Gang.AIUpgradeTendency.balanced, moneyFactor = 9 },
            new LoreGangDef {
                name = "Rednecks", color = PotentialGangMember.MemberColor.red, style = PotentialGangMember.DressStyle.special,
                pedModels = new[] { "a_m_m_hillbilly_01", "a_m_m_hillbilly_02", "a_m_m_rurmeth_01", "a_m_y_methhead_01", "a_f_y_rurmeth_01" },
                carModels = new[] { "rebel", "bodhi2", "sadler" },
                tendency = Gang.AIUpgradeTendency.toughMembers, moneyFactor = 3 },
            new LoreGangDef {
                name = "Mafia arménienne", color = PotentialGangMember.MemberColor.gray, style = PotentialGangMember.DressStyle.business,
                pedModels = new[] { "g_m_m_armboss_01", "g_m_m_armgoon_01", "g_m_m_armlieut_01", "g_m_y_armgoon_02" },
                carModels = new[] { "cavalcade", "tailgater" },
                tendency = Gang.AIUpgradeTendency.bigGuns, moneyFactor = 10 },
        };

        public static readonly CrewPreset[] Crews =
        {
            new CrewPreset {
                label = "Rue", description = "Les gars du quartier : survêts, casquettes, grosses cylindrées.",
                style = PotentialGangMember.DressStyle.street,
                pedModels = new[] { "a_m_y_soucent_01", "a_m_y_soucent_02", "a_m_y_soucent_03", "a_m_y_soucent_04", "a_m_y_stbla_01", "a_m_y_stbla_02" },
                carModels = new[] { "buffalo", "fugitive" } },
            new CrewPreset {
                label = "Business", description = "Costards, berlines noires : un empire qui se cache derrière des affaires propres.",
                style = PotentialGangMember.DressStyle.business,
                pedModels = new[] { "a_m_y_business_01", "a_m_y_business_02", "a_m_y_business_03", "s_m_m_highsec_01" },
                carModels = new[] { "schafter2", "oracle" } },
            new CrewPreset {
                label = "Tactique", description = "Équipe armée, gilets et 4x4 : on ne discute pas, on tient le terrain.",
                style = PotentialGangMember.DressStyle.special,
                pedModels = new[] { "s_m_m_chemsec_01", "s_m_y_blackops_01", "s_m_y_blackops_02", "s_m_m_highsec_02" },
                carModels = new[] { "granger", "mesa" } },
        };

        public static readonly StartZone[] StartZones =
        {
            new StartZone { zoneName = "Strawberry", description = "Le quartier de Franklin. Les Families y traînent encore." },
            new StartZone { zoneName = "Chamberlain Hills", description = "Le cœur des Families. Démarrage tendu mais respecté." },
            new StartZone { zoneName = "Davis", description = "Grove Street, collé aux Ballas de Rancho. Pour ceux qui veulent la guerre tout de suite." },
            new StartZone { zoneName = "Vespucci", description = "La côte des Vagos. Démarrage disputé, loin du sud de la ville." },
            new StartZone { zoneName = "La Mesa", description = "Zone de transition entre la Marabunta et le centre-ville." },
            new StartZone { zoneName = "Mirror Park", description = "Quartier neutre de l'est, facile à tenir au départ." },
            new StartZone { zoneName = "Sandy Shores", description = "Le désert, territoire des Lost. Loin de tout." },
        };

        public static readonly string[] ColorLabels =
            { "Blanc", "Noir", "Rouge", "Vert", "Bleu", "Jaune", "Gris", "Rose", "Violet" };

        /// <summary>
        /// builds a Gang object for a lore gang. Zones are assigned separately.
        /// </summary>
        public static Gang BuildGang(LoreGangDef def)
        {
            var colorInfo = ModOptions.instance.GetGangColorTranslation(def.color);
            int money = RandoMath.CachedRandom.Next(def.moneyFactor, def.moneyFactor * 2) * ModOptions.instance.baseCostToTakeTurf;

            Gang g = new Gang(def.name, colorInfo.vehicleColors[0], false, money)
            {
                blipColor = colorInfo.blipColors[0],
                upgradeTendency = def.tendency,
                secondaryVehicleColor = colorInfo.vehicleColors[0],
            };

            foreach (string model in def.pedModels)
            {
                g.memberVariations.Add(new PotentialGangMember(Game.GenerateHash(model), def.style, def.color));
            }

            foreach (string car in def.carModels)
            {
                g.carVariations.Add(new PotentialGangVehicle(Game.GenerateHash(car)));
            }

            g.GetPistolIfOptionsRequire();
            WeaponHash[] kit;
            if (EmpireWar.GangKits.TryGetValue(def.name, out kit)) EmpireWar.GiveKit(g, kit);
            string[] extra;
            if (EmpireWar.GangExtraVehicles.TryGetValue(def.name, out extra)) EmpireWar.GiveVehicles(g, extra);
            g.SetPreferredWeapons();
            return g;
        }

        /// <summary>
        /// turns the player's gang into Franklin's crew with the chosen look
        /// </summary>
        public static void ApplyCrewToPlayerGang(Gang playerGang, string gangName, CrewPreset crew, PotentialGangMember.MemberColor color)
        {
            var colorInfo = ModOptions.instance.GetGangColorTranslation(color);

            playerGang.name = gangName;
            playerGang.blipColor = colorInfo.blipColors[0];
            playerGang.vehicleColor = colorInfo.vehicleColors[0];
            playerGang.secondaryVehicleColor = colorInfo.vehicleColors[0];
            playerGang.hasBeenCreatedByPlayer = true;

            playerGang.memberVariations.Clear();
            foreach (string model in crew.pedModels)
            {
                playerGang.memberVariations.Add(new PotentialGangMember(Game.GenerateHash(model), crew.style, color));
            }

            playerGang.carVariations.Clear();
            foreach (string car in crew.carModels)
            {
                playerGang.carVariations.Add(new PotentialGangVehicle(Game.GenerateHash(car)));
            }

            if (!playerGang.gangWeaponHashes.Contains(WeaponHash.Pistol))
            {
                playerGang.gangWeaponHashes.Add(WeaponHash.Pistol);
            }

            int style = System.Math.Max(0, System.Array.IndexOf(Crews, crew));
            EmpireWar.GiveKit(playerGang, EmpireWar.CrewKits[System.Math.Min(style, EmpireWar.CrewKits.Length - 1)]);
            WeaponHash[] loreKit;
            if (EmpireWar.GangKits.TryGetValue(gangName, out loreKit)) EmpireWar.GiveKit(playerGang, loreKit);
            EmpireWar.GiveVehicles(playerGang, EmpireWar.CrewExtraVehicles[System.Math.Min(style, EmpireWar.CrewExtraVehicles.Length - 1)]);
        }
    }
}
