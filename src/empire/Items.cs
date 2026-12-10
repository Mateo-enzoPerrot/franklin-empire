using GTA.Native;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    public enum ItemCategory
    {
        drogue,
        marchandise,
        arme,
        munitions,
        armure,
        argent,
        information,
        valeur,
        cle,
        soin,
    }

    /// <summary>
    /// Franklin : L'Empire — catalog of everything that can be found in a hideout.
    /// Where each category ends up:
    ///  - arme, munitions: the player's real weapon inventory (the game's own)
    ///  - argent: the player's money
    ///  - armure, soin: applied to the player right away, or kept in the bag if not needed
    ///  - information: read on the spot (can reveal other hideouts), then archived in the journal
    ///  - drogue, marchandise, valeur, cle: the Empire bag (EmpireData.inventory), storable in Franklin's hideouts
    /// </summary>
    public class ItemDef
    {
        public string id, label;
        public ItemCategory category;
        /// <summary>street value of one unit, in $</summary>
        public int value;
        public bool rare;
        /// <summary>information items: % chance to reveal an enemy hideout</summary>
        public int revealChance;
        public int revealCount = 1;
    }

    public class ItemStack
    {
        public string itemId;
        public int qty;
        /// <summary>only for weapons</summary>
        public int weaponHash;
        /// <summary>only for keys: the hideout whose safe it opens</summary>
        public string keyFor = "";

        public ItemStack() { }

        public ItemStack(string itemId, int qty)
        {
            this.itemId = itemId;
            this.qty = qty;
        }

        public ItemStack Clone()
        {
            return new ItemStack { itemId = itemId, qty = qty, weaponHash = weaponHash, keyFor = keyFor };
        }
    }

    public class StoredWeapon
    {
        public int weaponHash;
        public int ammo;
    }

    public static class Items
    {
        public static readonly ItemDef[] All =
        {
            new ItemDef { id = "cannabis",   label = "Pochons de cannabis",          category = ItemCategory.drogue,      value = 120 },
            new ItemDef { id = "meth",       label = "Sachets de meth",              category = ItemCategory.drogue,      value = 450 },
            new ItemDef { id = "cocaine",    label = "Pains de cocaïne",             category = ItemCategory.drogue,      value = 900, rare = true },
            new ItemDef { id = "crack",      label = "Galettes de crack",            category = ItemCategory.drogue,      value = 300 },
            new ItemDef { id = "heroine",    label = "Sachets d'héroïne",           category = ItemCategory.drogue,      value = 800, rare = true },
            new ItemDef { id = "ecstasy",    label = "Cachets d'ecstasy",           category = ItemCategory.drogue,      value = 350 },
            new ItemDef { id = "marchandise",label = "Caisse de marchandises volées", category = ItemCategory.marchandise, value = 350 },
            new ItemDef { id = "contrebande",label = "Cartouches de contrebande",    category = ItemCategory.marchandise, value = 150 },
            new ItemDef { id = "pieces",     label = "Pièces détachées",             category = ItemCategory.marchandise, value = 250 },
            new ItemDef { id = "bijoux",     label = "Bijoux et montres",            category = ItemCategory.valeur,      value = 700, rare = true },
            new ItemDef { id = "cash",       label = "Argent liquide",               category = ItemCategory.argent,      value = 1 },
            new ItemDef { id = "telephone",  label = "Téléphone",                    category = ItemCategory.information, value = 0, revealChance = 35 },
            new ItemDef { id = "documents",  label = "Documents",                    category = ItemCategory.information, value = 0, revealChance = 60 },
            new ItemDef { id = "carnet",     label = "Carnet de comptes",            category = ItemCategory.information, value = 0, revealChance = 100, revealCount = 2, rare = true },
            new ItemDef { id = "cle",        label = "Clé de coffre",                category = ItemCategory.cle,         value = 0 },
            new ItemDef { id = "gilet",      label = "Gilet pare-balles",            category = ItemCategory.armure,      value = 0 },
            new ItemDef { id = "soins",      label = "Trousse de soins",             category = ItemCategory.soin,        value = 0 },
            new ItemDef { id = "munitions",  label = "Boîte de munitions",           category = ItemCategory.munitions,   value = 0 },
            new ItemDef { id = "arme",       label = "Arme",                         category = ItemCategory.arme,        value = 0 },
        };

        public static ItemDef Get(string id)
        {
            foreach (ItemDef d in All) if (d.id == id) return d;
            return null;
        }

        public static string Describe(ItemStack s)
        {
            ItemDef d = Get(s.itemId);
            if (d == null) return s.itemId;
            if (d.category == ItemCategory.argent) return "$" + s.qty;
            if (d.category == ItemCategory.arme) return WeaponName(s.weaponHash);
            return s.qty > 1 ? d.label + " x" + s.qty : d.label;
        }

        public static string WeaponName(int hash)
        {
            string name = Weapon.GetHumanNameFromHash((WeaponHash)hash);
            return string.IsNullOrEmpty(name) ? "Arme" : name;
        }

        #region loot profiles

        public class LootEntry
        {
            public string itemId;
            public int weight, minQty, maxQty;
            public LootEntry(string id, int w, int min, int max) { itemId = id; weight = w; minQty = min; maxQty = max; }
        }

        /// <summary>what each gang keeps in its hideouts (activities and identity)</summary>
        public static List<LootEntry> GetProfile(string gangName)
        {
            switch (gangName)
            {
                case "Ballas":
                    return P(E("crack", 30, 2, 6), E("cannabis", 10, 1, 4), E("cash", 20, 300, 1500), E("telephone", 10, 1, 1),
                             E("documents", 5, 1, 1), E("munitions", 12, 1, 2), E("arme", 8, 1, 1), E("gilet", 6, 1, 1), E("contrebande", 4, 1, 3));
                case "Vagos":
                    return P(E("cocaine", 25, 1, 3), E("meth", 6, 1, 2), E("cash", 20, 300, 1400), E("contrebande", 10, 1, 4),
                             E("munitions", 12, 1, 2), E("arme", 9, 1, 1), E("telephone", 8, 1, 1), E("gilet", 5, 1, 1));
                case "Marabunta Grande":
                    return P(E("heroine", 24, 1, 3), E("marchandise", 15, 1, 3), E("cash", 18, 200, 1200), E("munitions", 14, 1, 3),
                             E("arme", 10, 1, 1), E("gilet", 8, 1, 1), E("telephone", 8, 1, 1), E("soins", 5, 1, 1));
                case "The Lost MC":
                    return P(E("meth", 25, 2, 5), E("pieces", 18, 1, 3), E("cash", 15, 200, 1000), E("munitions", 15, 1, 3),
                             E("arme", 10, 1, 1), E("gilet", 8, 1, 1), E("soins", 5, 1, 2), E("documents", 4, 1, 1));
                case "Rednecks":
                    return P(E("meth", 25, 1, 3), E("munitions", 20, 1, 3), E("arme", 12, 1, 1), E("soins", 10, 1, 2),
                             E("pieces", 10, 1, 2), E("cash", 12, 100, 600), E("telephone", 5, 1, 1));
                case "Kkangpae":
                    return P(E("ecstasy", 25, 2, 6), E("bijoux", 10, 1, 2), E("cash", 25, 600, 2500), E("contrebande", 12, 2, 5),
                             E("carnet", 4, 1, 1), E("documents", 10, 1, 1), E("telephone", 8, 1, 1), E("arme", 6, 1, 1), E("munitions", 8, 1, 2));
                case "Mafia arménienne":
                    return P(E("cocaine", 14, 1, 2), E("documents", 15, 1, 1), E("carnet", 6, 1, 1), E("bijoux", 14, 1, 2), E("cash", 25, 800, 3000),
                             E("marchandise", 10, 1, 3), E("telephone", 10, 1, 1), E("arme", 6, 1, 1), E("gilet", 5, 1, 1));
                case "Families":
                    return P(E("cannabis", 25, 2, 5), E("cash", 20, 200, 1200), E("telephone", 10, 1, 1), E("munitions", 14, 1, 2),
                             E("arme", 8, 1, 1), E("gilet", 8, 1, 1), E("bijoux", 4, 1, 1), E("soins", 6, 1, 1));
                default:
                    return P(E("cash", 25, 200, 1000), E("cannabis", 15, 1, 4), E("marchandise", 12, 1, 2), E("munitions", 15, 1, 2),
                             E("arme", 8, 1, 1), E("telephone", 10, 1, 1), E("gilet", 6, 1, 1), E("soins", 6, 1, 1));
            }
        }

        private static LootEntry E(string id, int w, int min, int max) { return new LootEntry(id, w, min, max); }
        private static List<LootEntry> P(params LootEntry[] e) { return new List<LootEntry>(e); }

        #endregion
    }
}
