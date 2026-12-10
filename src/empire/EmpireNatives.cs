using GTA.Native;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — ties the game's own street gangs (the Ballas of Grove Street, the Vagos of Rancho, the Lost...)
    /// to the mod's gangs: the game's Ballas are friends of the mod's Ballas and dislike their rivals, the game's Families
    /// side with Franklin's gang when it carries their name. Group names are the game's ambient gang relationship groups.
    /// </summary>
    public static class EmpireNatives
    {
        public static readonly Dictionary<string, string> NativeGroup = new Dictionary<string, string>
        {
            { "Families", "AMBIENT_GANG_FAMILY" },
            { "Ballas", "AMBIENT_GANG_BALLAS" },
            { "Vagos", "AMBIENT_GANG_MEXICAN" },
            { "Marabunta Grande", "AMBIENT_GANG_SALVA" },
            { "The Lost MC", "AMBIENT_GANG_LOST" },
            { "Rednecks", "AMBIENT_GANG_HILLBILLY" },
            { "Kkangpae", "AMBIENT_GANG_KOREAN" },
            { "Mafia arménienne", "AMBIENT_GANG_ARMENIAN" },
        };

        private const int COMPANION = 0, RESPECT = 1, NEUTRAL = 3, DISLIKE = 4;

        private static int H(string name) { return Function.Call<int>(Hash.GET_HASH_KEY, name); }

        private static void Both(int level, int a, int b)
        {
            Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, level, a, b);
            Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, level, b, a);
        }

        /// <summary>sets the links; call at start and whenever gangs change</summary>
        public static void Apply()
        {
            if (!EmpireCore.EmpireActive || GangManager.instance == null) return;
            int playerGroup = Game.Player.Character.RelationshipGroup.Hash;

            foreach (Gang g in GangManager.instance.gangData.gangs)
            {
                string native;
                if (!NativeGroup.TryGetValue(g.name, out native)) continue;
                int n = H(native);
                Both(COMPANION, n, g.relGroup.Hash);              // same gang

                foreach (Gang other in GangManager.instance.gangData.gangs)
                {
                    if (other == g) continue;
                    // rivals of that gang: calm in the street, enemies only while their gangs are at war or angry
                    bool fighting = GangWarManager.instance != null && GangWarManager.instance.AreGangsCurrentlyFightingEachOther(g, other);
                    Both(fighting || EmpireCalm.IsAngry(g) || EmpireCalm.IsAngry(other) ? DISLIKE : NEUTRAL, n, other.relGroup.Hash);
                }

                if (g.isPlayerOwned) Both(RESPECT, n, playerGroup); // Franklin's own street gang respects him
            }
        }
    }
}
