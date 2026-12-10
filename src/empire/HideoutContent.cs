using GTA.Native;
using System;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — what is inside a hideout: containers, their stock, restocking, and moving loot to the player.
    /// All stock lives in EmpireData (saved atomically right after every change), so nothing can be looted twice.
    /// </summary>
    public static class HideoutContent
    {
        public class ContainerKind
        {
            public string label;          // "la table"
            public float searchSeconds;
            public string scenario;       // player animation while searching
            public string[] props;        // first model that exists is used
        }

        public static readonly Dictionary<ContainerType, ContainerKind> Kinds = new Dictionary<ContainerType, ContainerKind>
        {
            { ContainerType.armoire,    new ContainerKind { label = "l'armoire",      searchSeconds = 2.5f, scenario = "PROP_HUMAN_BUM_BIN",        props = new[] { "prop_cabinet_01b", "prop_box_wood05a" } } },
            { ContainerType.coffre,     new ContainerKind { label = "la malle",       searchSeconds = 2.2f, scenario = "CODE_HUMAN_MEDIC_KNEEL",    props = new[] { "prop_mil_crate_01", "prop_box_wood02a" } } },
            { ContainerType.table,      new ContainerKind { label = "la table",       searchSeconds = 1.5f, scenario = "PROP_HUMAN_BUM_BIN",        props = new[] { "prop_table_03", "prop_box_wood05a" } } },
            { ContainerType.cartons,    new ContainerKind { label = "les cartons",    searchSeconds = 2.5f, scenario = "CODE_HUMAN_MEDIC_KNEEL",    props = new[] { "prop_cardbordbox_04a", "prop_cs_cardbox_01", "prop_box_wood02a" } } },
            { ContainerType.sacs,       new ContainerKind { label = "les sacs",       searchSeconds = 2.0f, scenario = "CODE_HUMAN_MEDIC_KNEEL",    props = new[] { "prop_cs_heist_bag_02", "prop_ld_case_01", "prop_box_wood02a" } } },
            { ContainerType.casier,     new ContainerKind { label = "le casier",      searchSeconds = 2.2f, scenario = "PROP_HUMAN_PARKING_METER",  props = new[] { "prop_toolchest_01", "prop_tool_box_04", "prop_box_wood02a" } } },
            { ContainerType.bureau,     new ContainerKind { label = "le bureau",      searchSeconds = 2.8f, scenario = "PROP_HUMAN_PARKING_METER",  props = new[] { "prop_office_desk_01", "prop_box_wood05a" } } },
            { ContainerType.reserve,    new ContainerKind { label = "la réserve",     searchSeconds = 3.0f, scenario = "PROP_HUMAN_BUM_BIN",        props = new[] { "prop_boxpile_07d", "prop_box_wood02a" } } },
            { ContainerType.coffreFort, new ContainerKind { label = "le coffre-fort", searchSeconds = 2.5f, scenario = "CODE_HUMAN_MEDIC_KNEEL",    props = new[] { "prop_ld_int_safe_01", "p_v_43_safe_s", "prop_mil_crate_01" } } },
            { ContainerType.cache,      new ContainerKind { label = "la cache",       searchSeconds = 3.0f, scenario = "CODE_HUMAN_MEDIC_KNEEL",    props = new[] { "prop_ld_case_01", "prop_box_wood02a" } } },
        };

        public const float FORCE_SAFE_SECONDS = 7f;
        public const string FORCE_SAFE_SCENARIO = "WORLD_HUMAN_WELDING";

        /// <summary>props shown next to a full container, by what is inside</summary>
        public static string[] ContentProps(ItemStack s)
        {
            switch (s.itemId)
            {
                case "cannabis": return new[] { "prop_weed_block_01", "prop_weed_bottle" };
                case "meth": return new[] { "prop_meth_bag_01", "prop_drug_package" };
                case "cocaine": return new[] { "prop_coke_block_01", "prop_drug_package" };
                case "crack": return new[] { "prop_meth_bag_01", "prop_drug_package" };
                case "heroine": return new[] { "prop_drug_package_02", "prop_drug_package" };
                case "ecstasy": return new[] { "prop_cs_pills", "prop_drug_package" };
                case "cash": return new[] { "prop_cash_pile_01", "prop_anim_cash_pile_01" };
                case "arme": return new[] { "prop_gun_case_01", "prop_box_guncase_01a" };
                case "munitions": return new[] { "prop_box_ammo03a", "prop_box_ammo04a" };
                case "bijoux": return new[] { "prop_jewel_02a", "prop_ld_case_01" };
                case "documents": case "carnet": return new[] { "prop_cs_documents_01", "prop_notepad_01" };
                case "telephone": return new[] { "prop_npc_phone", "prop_phone_ing" };
                default: return new[] { "prop_cs_cardbox_01" };
            }
        }

        private static ContainerType[] PoolFor(BuildingType b)
        {
            switch (b)
            {
                case BuildingType.clubhouse: return new[] { ContainerType.casier, ContainerType.armoire, ContainerType.table, ContainerType.sacs, ContainerType.cartons };
                case BuildingType.laboratoire: return new[] { ContainerType.table, ContainerType.cartons, ContainerType.reserve, ContainerType.sacs, ContainerType.casier };
                case BuildingType.entrepot:
                case BuildingType.garage:
                case BuildingType.hangar: return new[] { ContainerType.cartons, ContainerType.reserve, ContainerType.casier, ContainerType.coffre, ContainerType.sacs };
                case BuildingType.bureau:
                case BuildingType.commerce: return new[] { ContainerType.bureau, ContainerType.armoire, ContainerType.casier, ContainerType.cartons, ContainerType.table };
                case BuildingType.maison:
                case BuildingType.villa: return new[] { ContainerType.armoire, ContainerType.bureau, ContainerType.sacs, ContainerType.table, ContainerType.cartons };
                case BuildingType.parking: return new[] { ContainerType.coffre, ContainerType.sacs, ContainerType.cartons };
                default: return new[] { ContainerType.coffre, ContainerType.sacs, ContainerType.cartons, ContainerType.table };
            }
        }

        private static long Now { get { return DateTime.UtcNow.Ticks; } }

        #region generation / restock

        /// <summary>
        /// gets the saved state of an enemy or abandoned hideout, creating it on the first visit, and refills containers whose timer expired
        /// </summary>
        public static HideoutState GetOrCreateState(HideoutDef h, Gang owner)
        {
            HideoutState state = EmpireCore.Data.GetHideoutState(h.id);
            if (state == null)
            {
                state = new HideoutState { id = h.id };
                int visible = h.size == HideoutSize.large ? 5 : h.size == HideoutSize.medium ? 4 : 3;
                ContainerType[] pool = PoolFor(h.buildingType);
                var rnd = RandoMath.CachedRandom;

                for (int i = 0; i < visible; i++)
                {
                    state.containers.Add(new ContainerState { index = state.containers.Count, type = pool[(i + rnd.Next(pool.Length)) % pool.Length] });
                }
                if (h.size != HideoutSize.small)
                {
                    state.containers.Add(new ContainerState { index = state.containers.Count, type = ContainerType.cache, hidden = true, rare = true });
                }
                if (h.securityLevel >= 3)
                {
                    state.containers.Add(new ContainerState { index = state.containers.Count, type = ContainerType.coffreFort, locked = true, rare = true });
                }

                foreach (ContainerState c in state.containers) Fill(h, c, owner);
                PlaceKeyIfNeeded(h, state);
                EmpireCore.Data.hideoutStates.Add(state);
                EmpireCore.Data.Save();
                return state;
            }

            // refill: only empty containers whose timer is over, only when the player arrives
            bool changed = false;
            foreach (ContainerState c in state.containers)
            {
                if (c.items.Count == 0 && c.restockAtTicks != 0 && Now >= c.restockAtTicks)
                {
                    Fill(h, c, owner);
                    c.restockAtTicks = 0;
                    c.searched = false;
                    if (c.type == ContainerType.coffreFort) c.locked = true;
                    changed = true;
                }
            }
            if (changed)
            {
                PlaceKeyIfNeeded(h, state);
                EmpireCore.Data.Save();
            }
            return state;
        }

        private static void PlaceKeyIfNeeded(HideoutDef h, HideoutState state)
        {
            ContainerState safe = state.containers.Find(c => c.type == ContainerType.coffreFort);
            if (safe == null || !safe.locked || safe.items.Count == 0) return;

            bool keyExists = EmpireCore.Data.inventory.Exists(s => s.itemId == "cle" && s.keyFor == h.id) ||
                state.containers.Exists(c => c.items.Exists(s => s.itemId == "cle" && s.keyFor == h.id));
            if (keyExists) return;

            var candidates = state.containers.FindAll(c => c.type != ContainerType.coffreFort && c.items.Count > 0);
            if (candidates.Count == 0) return;
            RandoMath.RandomElement(candidates).items.Add(new ItemStack("cle", 1) { keyFor = h.id });
        }

        private static void Fill(HideoutDef h, ContainerState c, Gang owner)
        {
            c.items.Clear();
            var rnd = RandoMath.CachedRandom;
            List<Items.LootEntry> profile = Items.GetProfile(owner != null ? owner.name : h.gangAtStart);
            bool abandoned = owner == null;

            int stacks = c.type == ContainerType.coffreFort ? rnd.Next(2, 4) : c.type == ContainerType.cache ? rnd.Next(1, 3) : rnd.Next(1, 3);
            if (abandoned) stacks = 1;

            int total = 0;
            foreach (var e in profile) total += e.weight;

            for (int i = 0; i < stacks; i++)
            {
                Items.LootEntry pick = null;
                for (int attempt = 0; attempt < 6 && pick == null; attempt++)
                {
                    int roll = rnd.Next(total);
                    foreach (var e in profile)
                    {
                        roll -= e.weight;
                        if (roll < 0) { pick = e; break; }
                    }
                    ItemDef def = pick != null ? Items.Get(pick.itemId) : null;
                    // rare goods mostly in safes and caches; ordinary containers rarely get them
                    if (def != null && def.rare && !c.rare && rnd.Next(100) > 25) pick = null;
                }
                if (pick == null) continue;

                int qty = rnd.Next(pick.minQty, pick.maxQty + 1);
                if (c.rare) qty = (int)(qty * 1.6f) + (pick.itemId == "cash" ? 0 : 1);
                if (abandoned) qty = System.Math.Max(1, qty / 2);
                if (pick.itemId == "cash") qty = (qty / 10) * 10;

                var stack = new ItemStack(pick.itemId, qty);
                if (pick.itemId == "arme")
                {
                    stack.qty = 1;
                    stack.weaponHash = (int)PickWeapon(owner);
                }
                if (pick.itemId == "arme" && c.items.Exists(s => s.itemId == "arme")) continue;
                c.items.Add(stack);
            }

            if (abandoned && rnd.Next(100) < 50) c.items.Add(new ItemStack("documents", 1));
        }

        private static WeaponHash PickWeapon(Gang owner)
        {
            if (owner != null)
            {
                var guns = owner.gangWeaponHashes.FindAll(w => w != WeaponHash.Unarmed);
                if (guns.Count > 0) return RandoMath.RandomElement(guns);
            }
            return WeaponHash.Pistol;
        }

        #endregion

        #region taking

        /// <summary>
        /// moves everything in the container to the player. The container is emptied and the save is written BEFORE returning,
        /// so a reload can never bring the items back. Returns a short summary for the notification.
        /// </summary>
        public static string TakeAll(HideoutDef h, ContainerState c, Gang owner, EmpireMapConfig map)
        {
            if (c.items.Count == 0) return "";

            var taken = new List<string>();
            var stacks = new List<ItemStack>(c.items);

            // 1. empty the container and set its refill timer first
            c.items.Clear();
            c.restockAtTicks = Now + TimeSpan.FromMinutes(c.rare ? map.restockMinutesRare : map.restockMinutesNormal).Ticks;
            HideoutState state = EmpireCore.Data.GetHideoutState(h.id);
            if (state != null) state.timesLooted++;

            // 2. give the loot
            foreach (ItemStack s in stacks)
            {
                string d = GiveStack(s, owner);
                if (d != null) taken.Add(d);
            }

            // 3. persist right away
            EmpireCore.Data.Save();
            return string.Join(", ", taken);
        }

        /// <summary>
        /// takes only the first item of a container (items are picked up one by one). Same order as TakeAll: the container is
        /// updated first, then the item is given, then the save is written.
        /// </summary>
        public static string TakeOne(HideoutDef h, ContainerState c, Gang owner, EmpireMapConfig map)
        {
            if (c.items.Count == 0) return "";
            ItemStack s = c.items[0];
            c.items.RemoveAt(0);
            if (c.items.Count == 0)
            {
                c.restockAtTicks = Now + TimeSpan.FromMinutes(c.rare ? map.restockMinutesRare : map.restockMinutesNormal).Ticks;
                HideoutState state = EmpireCore.Data.GetHideoutState(h.id);
                if (state != null) state.timesLooted++;
            }
            string taken = GiveStack(s, owner) ?? "";
            EmpireCore.Data.Save();
            return taken;
        }

        /// <summary>gives one stack to the player (weapons, money, gear applied; the rest goes to the bag); returns its description</summary>
        private static string GiveStack(ItemStack s, Gang owner)
        {
            Ped player = Game.Player.Character;
            ItemDef def = Items.Get(s.itemId);
            if (def == null) return null;

            switch (def.category)
            {
                case ItemCategory.argent:
                    int amount = s.qty;
                    if (owner != null && !owner.isPlayerOwned)
                    {
                        owner.AddMoney(-System.Math.Min(amount, System.Math.Max(0, owner.moneyAvailable)));
                        GangManager.instance.SaveGangData(false);
                    }
                    EmpireMoney.AddDirty(amount, show: false);
                    return "$" + amount + " (sale)";

                case ItemCategory.arme:
                    WeaponHash wh = (WeaponHash)s.weaponHash;
                    if (player.Weapons.HasWeapon(wh)) player.Weapons[wh].Ammo += 60;
                    else player.Weapons.Give(wh, 60, false, true);
                    return Items.WeaponName(s.weaponHash);

                case ItemCategory.munitions:
                    if (!GiveAmmo(player, s.qty)) EmpireCore.Data.AddToBag(s);
                    return def.label + (s.qty > 1 ? " x" + s.qty : "");

                case ItemCategory.armure:
                    int vests = s.qty;
                    if (player.Armor < 100) { player.Armor = 100; vests--; }
                    if (vests > 0) EmpireCore.Data.AddToBag(new ItemStack("gilet", vests));
                    return def.label + (s.qty > 1 ? " x" + s.qty : "");

                case ItemCategory.soin:
                    int kits = s.qty;
                    if (player.Health < player.MaxHealth) { player.Health = player.MaxHealth; kits--; }
                    if (kits > 0) EmpireCore.Data.AddToBag(new ItemStack("soins", kits));
                    return def.label + (s.qty > 1 ? " x" + s.qty : "");

                case ItemCategory.information:
                    ReadInformation(def, s.qty, owner);
                    return def.label;

                default:
                    EmpireCore.Data.AddToBag(s);
                    return def.category == ItemCategory.cle ? "Clé du coffre-fort" : Items.Describe(s);
            }
        }
        /// <summary>adds ammo to the weapon in hand and the best weapon. False if the player has no gun.</summary>
        public static bool GiveAmmo(Ped player, int boxes)
        {
            bool given = false;
            Weapon current = player.Weapons.Current;
            if (current != null && current.Hash != WeaponHash.Unarmed && current.Group != WeaponGroup.Melee)
            {
                current.Ammo += 90 * boxes;
                given = true;
            }
            Weapon best = player.Weapons.BestWeapon;
            if (best != null && best.Hash != WeaponHash.Unarmed && best.Group != WeaponGroup.Melee && (current == null || best.Hash != current.Hash))
            {
                best.Ammo += 90 * boxes;
                given = true;
            }
            return given;
        }

        /// <summary>documents, phones and ledgers can point to other hideouts of the same gang (ledgers: any gang)</summary>
        private static void ReadInformation(ItemDef def, int count, Gang owner)
        {
            var rnd = RandoMath.CachedRandom;
            int reveals = 0;
            for (int i = 0; i < count; i++)
            {
                if (rnd.Next(100) < def.revealChance) reveals += def.revealCount;
            }

            int revealed = 0;
            var candidates = new List<HideoutDef>();
            foreach (HideoutDef other in HideoutManager.instance.Map.hideouts)
            {
                if (HideoutManager.instance.IsKnown(other)) continue;
                Gang otherOwner = HideoutManager.instance.GetOwner(other);
                if (otherOwner == null || otherOwner.isPlayerOwned) continue;
                if (def.id != "carnet" && owner != null && otherOwner != owner) continue;
                candidates.Add(other);
            }

            while (revealed < reveals && candidates.Count > 0)
            {
                HideoutDef pick = RandoMath.RandomElement(candidates);
                candidates.Remove(pick);
                HideoutManager.instance.Discover(pick, DiscoverySource.documents);
                revealed++;
            }

            if (revealed == 0)
            {
                EmpireCore.Data.AddJournal(def.label + " fouillé : rien d'utile.");
            }
        }

        #endregion
    }
}
