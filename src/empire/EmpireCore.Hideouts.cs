using GTA.Native;
using GTA.UI;
using LemonUI.Menus;
using System;
using System.Collections.Generic;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — menus for the bag and for Franklin's own hideouts (storage, armory, equipment, upgrades, crew).
    /// </summary>
    public partial class EmpireCore
    {
        private NativeMenu bagMenu, phMenu, phStockMenu, phArmoryMenu, phEquipMenu, phUpgradesMenu, labMenu, labUpgradesMenu, sellDrugMenu, sellTargetMenu;
        private PlayerHideoutState sellFrom; // null: any of Franklin's hideouts (phone)
        private GTA.Math.Vector3 sellOrigin;
        private string sellDrug;
        private HideoutVisit phVisit;

        private static readonly int[] StorageCost = { 0, 0, 15000, 40000 };
        private static readonly int[] SecurityCost = { 0, 0, 20000, 50000 };
        private static readonly int[] EquipmentCost = { 0, 0, 25000, 60000 };
        private static readonly int[] LabCapacityCost = { 0, 0, 20000, 45000 };
        private static readonly int[] LabDeliveryCost = { 0, 0, 15000, 35000 };

        private void BuildHideoutMenus()
        {
            bagMenu = NewMenu("Mon sac");
            phMenu = NewMenu("Ma planque");
            phStockMenu = NewMenu("Stock de la planque");
            phArmoryMenu = NewMenu("Armurerie");
            phEquipMenu = NewMenu("Équipement");
            phUpgradesMenu = NewMenu("Améliorations");
            labMenu = NewMenu("Mon labo");
            labUpgradesMenu = NewMenu("Améliorations du labo");
            sellDrugMenu = NewMenu("Vendre");
            sellTargetMenu = NewMenu("Où vendre ?");
        }

        #region bag

        private void RefreshBagMenu()
        {
            bagMenu.Clear();
            int total = 0;
            foreach (ItemStack s in new List<ItemStack>(Data.inventory))
            {
                ItemDef d = Items.Get(s.itemId);
                if (d == null) continue;
                total += d.value * s.qty;
                string extra = s.itemId == "cle" ? " (" + KeyOwnerLabel(s.keyFor) + ")" : "";
                var item = new NativeItem(d.label + extra, UseHint(d)) { AltTitle = "x" + s.qty + (d.value > 0 ? " · $" + d.value * s.qty : "") };
                ItemStack stack = s;
                item.Activated += (o, e) => UseFromBag(stack);
                bagMenu.Add(item);
            }
            if (Data.inventory.Count == 0) bagMenu.Add(new NativeItem("Sac vide", "Fouille les planques pour remplir ton sac."));
            bagMenu.Name = "Valeur : $" + total;
        }

        private static string KeyOwnerLabel(string hideoutId)
        {
            HideoutDef h = HideoutManager.instance.Map.GetHideout(hideoutId);
            return h != null ? h.building : hideoutId;
        }

        private static string UseHint(ItemDef d)
        {
            switch (d.category)
            {
                case ItemCategory.armure: return "Entrée : enfiler un gilet.";
                case ItemCategory.soin: return "Entrée : te soigner.";
                case ItemCategory.munitions: return "Entrée : recharger tes armes.";
                case ItemCategory.cle: return "Ouvre le coffre-fort de cette planque.";
                default: return "Se stocke dans tes planques, s'écoule dans ton quartier général.";
            }
        }

        private void UseFromBag(ItemStack s)
        {
            Ped p = Game.Player.Character;
            switch (s.itemId)
            {
                case "gilet":
                    if (p.Armor >= 100) { GTA.UI.Screen.ShowSubtitle("Ton gilet est déjà intact."); return; }
                    if (Data.TakeFromBag("gilet", 1) == 1) p.Armor = 100;
                    break;
                case "soins":
                    if (p.Health >= p.MaxHealth) { GTA.UI.Screen.ShowSubtitle("Tu n'es pas blessé."); return; }
                    if (Data.TakeFromBag("soins", 1) == 1) p.Health = p.MaxHealth;
                    break;
                case "munitions":
                    if (!HideoutContent.GiveAmmo(p, 1)) { GTA.UI.Screen.ShowSubtitle("Sors une arme à feu d'abord."); return; }
                    Data.TakeFromBag("munitions", 1);
                    break;
                default:
                    return;
            }
            Data.Save();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PICK_UP", "HUD_FRONTEND_DEFAULT_SOUNDSET", false);
            RefreshBagMenu();
        }

        #endregion

        #region own hideout

        internal static int Capacity(HideoutDef h, PlayerHideoutState s)
        {
            int baseCap = h.size == HideoutSize.large ? 60 : h.size == HideoutSize.medium ? 30 : 15;
            return baseCap * s.storageLevel;
        }

        internal static int Used(PlayerHideoutState s)
        {
            int used = s.weapons.Count * 2;
            foreach (ItemStack i in s.items) used += i.qty;
            return used;
        }

        private static int MaxLevel(HideoutDef h) { return h.size == HideoutSize.small ? 2 : 3; }

        public void OpenPlayerHideoutMenu(HideoutVisit visit) { OpenPlayerHideoutMenu(visit, false); }

        /// <summary>the place's management app: on the headquarters' computer when Franklin sits at its desk, otherwise on the place's tablet</summary>
        public void OpenPlayerHideoutMenu(HideoutVisit visit, bool computer)
        {
            if (IsMenuOpen) return;
            phVisit = visit;
            RefreshPlayerHideoutMenu();
            // the headquarters' office has its computer; the other places their tablet
            EmpireScreen.Mode = computer ? EmpireScreen.Device.computer : EmpireScreen.Device.desk;
            (EmpireLabs.IsLab(visit.def) ? labMenu : phMenu).Visible = true;
        }

        private void RefreshPlayerHideoutMenu()
        {
            if (phVisit == null) return;
            if (EmpireLabs.IsLab(phVisit.def)) RefreshLabMenu();
            else RefreshHideoutHome();
        }

        /// <summary>a hideout: storage, armory, equipment, upgrades, crew, and the money business at the headquarters. No drugs are made here.</summary>
        private void RefreshHideoutHome()
        {
            HideoutDef h = phVisit.def;
            PlayerHideoutState s = phVisit.playerState;
            phMenu.Name = h.building;
            phMenu.Clear();
            EmpireScreen.SetHome(phMenu, h.building, (h.isMain ? "Quartier général" : "Planque") + " · " + h.zoneName,
                "Stockage " + Used(s) + "/" + Capacity(h, s) + " · Sécurité niv " + s.securityLevel + " · Équipement niv " + s.equipmentLevel, EmpireScreen.Theme.hideout);

            // stock
            phStockMenu.Clear();
            foreach (ItemStack st in new List<ItemStack>(s.items))
            {
                ItemDef d = Items.Get(st.itemId);
                ItemStack stack = st;
                var it = new NativeItem((d != null ? d.label : st.itemId), "Entrée : tout reprendre dans ton sac.") { AltTitle = "x" + st.qty };
                it.Activated += (o, e) =>
                {
                    if (!s.items.Remove(stack)) return;
                    Data.AddToBag(stack);
                    Data.Save();
                    RefreshPlayerHideoutMenu();
                };
                phStockMenu.Add(it);
            }
            if (s.items.Count == 0) phStockMenu.Add(new NativeItem("Rien en stock", "Dépose ton sac depuis l'accueil."));
            phMenu.AddSubMenu(phStockMenu).Title = "Stock";
            phMenu.Items[phMenu.Items.Count - 1].AltTitle = Used(s) + "/" + Capacity(h, s);

            var deposit = new NativeItem("Déposer le sac", "Range drogue, marchandises, objets de valeur, gilets et trousses (dans la limite de la place).");
            deposit.Activated += (o, e) => DepositBag(h, s);
            phMenu.Add(deposit);

            // armory
            phArmoryMenu.Clear();
            var store = new NativeItem("Déposer l'arme en main", "Range l'arme que tu tiens, avec ses munitions.");
            store.Activated += (o, e) => StoreCurrentWeapon(h, s);
            phArmoryMenu.Add(store);
            foreach (StoredWeapon w in new List<StoredWeapon>(s.weapons))
            {
                StoredWeapon weapon = w;
                var it = new NativeItem(Items.WeaponName(w.weaponHash), "Entrée : reprendre cette arme.") { AltTitle = w.ammo + " balles" };
                it.Activated += (o, e) =>
                {
                    if (!s.weapons.Remove(weapon)) return;
                    Ped p = Game.Player.Character;
                    WeaponHash wh = (WeaponHash)weapon.weaponHash;
                    if (p.Weapons.HasWeapon(wh)) p.Weapons[wh].Ammo += weapon.ammo;
                    else p.Weapons.Give(wh, weapon.ammo, true, true);
                    Data.Save();
                    RefreshPlayerHideoutMenu();
                };
                phArmoryMenu.Add(it);
            }
            phMenu.AddSubMenu(phArmoryMenu).Title = "Armurerie";
            phMenu.Items[phMenu.Items.Count - 1].AltTitle = s.weapons.Count + " armes";

            // equipment unlocked by upgrades
            phEquipMenu.Clear();
            var ammo = new NativeItem("Munitions", s.equipmentLevel >= 2 ? "Gratuit, une fois par heure." : "Débloqué avec l'équipement niveau 2.") { Enabled = s.equipmentLevel >= 2 };
            ammo.Activated += (o, e) =>
            {
                if (DateTime.UtcNow.Ticks < s.nextFreeAmmoTicks) { GTA.UI.Screen.ShowSubtitle("Pas encore réapprovisionné."); return; }
                if (!HideoutContent.GiveAmmo(Game.Player.Character, 2)) { GTA.UI.Screen.ShowSubtitle("Sors une arme à feu d'abord."); return; }
                s.nextFreeAmmoTicks = DateTime.UtcNow.AddHours(1).Ticks;
                Data.Save();
                GTA.UI.Screen.ShowSubtitle("Armes rechargées.");
            };
            phEquipMenu.Add(ammo);
            var vest = new NativeItem("Gilet pare-balles", s.equipmentLevel >= 3 ? "Gratuit, une fois par heure." : "Débloqué avec l'équipement niveau 3.") { Enabled = s.equipmentLevel >= 3 };
            vest.Activated += (o, e) =>
            {
                if (DateTime.UtcNow.Ticks < s.nextFreeVestTicks) { GTA.UI.Screen.ShowSubtitle("Pas encore réapprovisionné."); return; }
                Game.Player.Character.Armor = 100;
                s.nextFreeVestTicks = DateTime.UtcNow.AddHours(1).Ticks;
                Data.Save();
                GTA.UI.Screen.ShowSubtitle("Gilet enfilé.");
            };
            phEquipMenu.Add(vest);
            phMenu.AddSubMenu(phEquipMenu).Title = "Équipement";

            // upgrades
            phUpgradesMenu.Clear();
            AddUpgrade(phUpgradesMenu, h, s, "Stockage", s.storageLevel, StorageCost, () => s.storageLevel++);
            AddUpgrade(phUpgradesMenu, h, s, "Gardes", s.securityLevel, SecurityCost, () => s.securityLevel++);
            AddUpgrade(phUpgradesMenu, h, s, "Équipement", s.equipmentLevel, EquipmentCost, () => s.equipmentLevel++);
            phMenu.AddSubMenu(phUpgradesMenu).Title = "Améliorations";

            // send men to sell what this hideout has in stock: the map app (pins on the squares)
            var sellTile = new NativeItem("Vendre", "Ouvre la carte : place des points là où tes hommes vont vendre la drogue de ce stock, avec combien d'hommes et de doses.");
            sellTile.Activated += (o, e) => EmpireMapApp.OpenSell(SellableDrugs(s), d => s, h.position, phMenu);
            phMenu.Add(sellTile);

            if (h.isMain)
            {
                var wash = new NativeItem("Blanchir", "Tout l'argent sale part au lavage. Il revient propre petit à petit (" + EmpireMoney.RatePerHour() + " $/h, temps réel), moins 25 %. Plus de stockage au QG = lavage plus rapide.")
                { AltTitle = EmpireMoney.Describe() };
                wash.Activated += (o, e) =>
                {
                    int n = EmpireMoney.StartLaundering();
                    GTA.UI.Screen.ShowSubtitle(n > 0 ? "$" + n + " au lavage." : "Pas d'argent sale à blanchir.");
                    RefreshPlayerHideoutMenu();
                };
                phMenu.Add(wash);

                int value = SaleValue(Data.inventory) + SaleValue(s.items);
                var sell = new NativeItem("Écouler", "Vend la drogue, les marchandises et les objets de valeur du sac et du stock.") { AltTitle = "$" + value };
                sell.Activated += (o, e) => SellGoods(s);
                phMenu.Add(sell);
            }

            AddCrewItem(phMenu);

            // a lab installed here by an older version of the mod: production is now done in the labs only
            if (!string.IsNullOrEmpty(s.labDrug))
            {
                EmpireDrugs.UpdateLab(h, s);
                var dismantle = new NativeItem("Ancien labo", "Les planques ne produisent plus : la drogue se fait dans les labos. Entrée : reprendre ce qu'il reste et démonter.") { AltTitle = s.labStock + " doses" };
                dismantle.Activated += (o, e) =>
                {
                    if (s.labStock > 0) Data.AddToBag(new ItemStack(s.labDrug, s.labStock));
                    s.labStock = 0; s.labDrug = ""; s.labLevel = 0;
                    Data.Save();
                    RefreshPlayerHideoutMenu();
                };
                phMenu.Add(dismantle);
            }
        }

        /// <summary>a lab: it produces its drug; the boss collects, improves production and security. No storage or armory here.</summary>
        private void RefreshLabMenu()
        {
            HideoutDef h = phVisit.def;
            PlayerHideoutState s = phVisit.playerState;
            if (string.IsNullOrEmpty(s.labDrug))
            {
                // a lab that was already ours at the start of the campaign
                s.labDrug = string.IsNullOrEmpty(h.drug) ? "meth" : h.drug;
                if (s.labLevel < 1) s.labLevel = 1;
                s.labLastTicks = DateTime.UtcNow.Ticks;
                Data.Save();
            }
            EmpireDrugs.UpdateLab(h, s);
            ItemDef drug = Items.Get(s.labDrug);

            labMenu.Name = h.building;
            labMenu.Clear();
            EmpireScreen.SetHome(labMenu, h.building, "Labo · " + drug.label + " · " + h.zoneName,
                "Production " + EmpireDrugs.LabRatePerHour(h, s) + "/h · Stock " + s.labStock + "/" + EmpireDrugs.LabCapacity(s) + " · Niveau " + s.labLevel, EmpireScreen.Theme.lab);

            var harvest = new NativeItem("Récolter", drug.label + " produit ici, en continu même quand tu n'es pas là. Entrée : tout mettre dans ton sac.") { AltTitle = s.labStock + "/" + EmpireDrugs.LabCapacity(s) };
            harvest.Activated += (o, e) =>
            {
                if (s.labStock <= 0) { GTA.UI.Screen.ShowSubtitle("Rien à récolter pour l'instant."); return; }
                int n = s.labStock;
                s.labStock = 0; // first, so it can't be taken twice
                Data.AddToBag(new ItemStack(s.labDrug, n));
                Data.Save();
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PICK_UP", "HUD_FRONTEND_DEFAULT_SOUNDSET", false);
                GTA.UI.Screen.ShowSubtitle(drug.label + " x" + n + " dans ton sac.");
                RefreshPlayerHideoutMenu();
            };
            labMenu.Add(harvest);

            labMenu.Add(new NativeItem("Production", "Doses fabriquées par heure (temps réel). Améliore le labo pour produire plus.") { AltTitle = EmpireDrugs.LabRatePerHour(h, s) + " / h" });
            labMenu.Add(new NativeItem("Livraisons", "Tes hommes livrent la production à ta planque la plus proche (dans son stock), toutes les " + EmpireLogistics.DeliveryMinutes(s) + " min (temps réel). Plus rapide avec l'amélioration Livraisons.") { AltTitle = EmpireLogistics.DeliveryMinutes(s) + " min" });

            labUpgradesMenu.Clear();
            if (s.labLevel < 3)
            {
                int cost = s.labLevel == 1 ? 30000 : 70000;
                var up = new NativeItem("Production", "Double puis triple la production et la capacité.") { AltTitle = "niv " + (s.labLevel + 1) + " · $" + cost };
                up.Activated += (o, e) =>
                {
                    if (!MindControl.AddOrSubtractMoneyToProtagonist(-cost, true)) { GTA.UI.Screen.ShowSubtitle("Il te faut $" + cost + "."); return; }
                    MindControl.AddOrSubtractMoneyToProtagonist(-cost);
                    EmpireDrugs.UpdateLab(h, s);
                    s.labLevel++;
                    Data.AddJournal(h.building + " : production niveau " + s.labLevel + ".");
                    Data.Save();
                    Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PROPERTY_PURCHASE", "HUD_AWARDS", false);
                    RefreshPlayerHideoutMenu();
                };
                labUpgradesMenu.Add(up);
            }
            else labUpgradesMenu.Add(new NativeItem("Production", "Niveau maximum.") { AltTitle = "max" });
            AddUpgrade(labUpgradesMenu, h, s, "Capacité", s.storageLevel, LabCapacityCost, () => s.storageLevel++);
            AddUpgrade(labUpgradesMenu, h, s, "Livraisons", s.equipmentLevel, LabDeliveryCost, () => s.equipmentLevel++);
            AddUpgrade(labUpgradesMenu, h, s, "Gardes du labo", s.securityLevel, SecurityCost, () => s.securityLevel++);
            labMenu.AddSubMenu(labUpgradesMenu).Title = "Améliorations";

            AddCrewItem(labMenu);
        }

        private void AddCrewItem(NativeMenu menu)
        {
            var crew = new NativeItem("Équipe", "Deux de tes hommes d'ici te suivent à la sortie (touche de groupe habituelle pour les renvoyer).");
            crew.Activated += (o, e) =>
            {
                int n = phVisit.RecruitOwnMembers(2);
                GTA.UI.Screen.ShowSubtitle(n > 0 ? n + " membre(s) te suivent." : "Personne de disponible.");
            };
            menu.Add(crew);
        }

        private void AddUpgrade(NativeMenu menu, HideoutDef h, PlayerHideoutState s, string name, int level, int[] costs, Action apply)
        {
            if (level >= MaxLevel(h))
            {
                menu.Add(new NativeItem(name, "Niveau maximum pour ce lieu.") { AltTitle = "max" });
                return;
            }
            int cost = costs[level + 1];
            var item = new NativeItem(name, UpgradeHint(name, level + 1)) { AltTitle = "niv " + (level + 1) + " · $" + cost };
            item.Activated += (o, e) =>
            {
                if (!MindControl.AddOrSubtractMoneyToProtagonist(-cost, true)) { GTA.UI.Screen.ShowSubtitle("Il te faut $" + cost + "."); return; }
                MindControl.AddOrSubtractMoneyToProtagonist(-cost);
                apply();
                Data.AddJournal(h.building + " : " + name + " niveau " + (level + 1) + ".");
                Data.Save();
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PROPERTY_PURCHASE", "HUD_AWARDS", false);
                RefreshPlayerHideoutMenu();
            };
            menu.Add(item);
        }

        private static string UpgradeHint(string name, int next)
        {
            switch (name)
            {
                case "Stockage": return "Plus de place pour tes marchandises et tes armes.";
                case "Gardes": return "Plus de tes hommes en permanence dans la planque.";
                case "Gardes du labo": return "Plus d'hommes pour protéger le labo.";
                case "Capacité": return "Le labo garde plus de production en attendant la livraison.";
                case "Livraisons": return next == 2 ? "Livraison à la planque toutes les 15 min au lieu de 30." : "Livraison toutes les 5 min.";
                default: return next == 2 ? "Débloque des munitions gratuites." : "Débloque un gilet pare-balles gratuit.";
            }
        }

        #region selling from the stock

        /// <summary>drugs available to sell: this hideout's stock, or every hideout of Franklin's (phone)</summary>
        private Dictionary<string, int> SellableDrugs(PlayerHideoutState from)
        {
            var totals = new Dictionary<string, int>();
            var sources = new List<PlayerHideoutState>();
            if (from != null) sources.Add(from);
            else
            {
                Gang pg = GangManager.instance.PlayerGang;
                foreach (HideoutDef h in HideoutManager.instance.Map.hideouts)
                    if (!EmpireLabs.IsLab(h) && HideoutManager.instance.GetOwner(h) == pg) sources.Add(Data.GetPlayerHideout(h.id));
            }
            foreach (PlayerHideoutState s in sources)
                foreach (ItemStack st in s.items)
                {
                    ItemDef d = Items.Get(st.itemId);
                    if (d == null || d.category != ItemCategory.drogue) continue;
                    int q; totals.TryGetValue(st.itemId, out q); totals[st.itemId] = q + st.qty;
                }
            return totals;
        }

        private void FillSellDrugMenu(PlayerHideoutState from, GTA.Math.Vector3 origin)
        {
            sellFrom = from;
            sellOrigin = origin;
            sellDrugMenu.Name = from != null ? "Vendre depuis ce stock" : "Vendre depuis mes planques";
            sellDrugMenu.Clear();
            var drugs = SellableDrugs(from);
            foreach (var kv in drugs)
            {
                string id = kv.Key;
                var item = sellDrugMenu.AddSubMenu(sellTargetMenu);
                item.Title = Items.Get(id).label;
                item.AltTitle = "x" + kv.Value;
                item.Description = "Choisis ensuite le territoire. Une équipe part avec jusqu'à 25 doses.";
                item.Activated += (o, e) => FillSellTargetMenu(id);
            }
            if (drugs.Count == 0) sellDrugMenu.Add(new NativeItem("Pas de drogue en stock", "Tes labos livrent leur production dans le stock de ta planque la plus proche."));
        }

        private void FillSellTargetMenu(string drug)
        {
            sellDrug = drug;
            Gang pg = GangManager.instance.PlayerGang;
            sellTargetMenu.Name = "Vendre : " + Items.Get(drug).label;
            sellTargetMenu.Clear();
            foreach (GridTurfZone c in EmpireLogistics.SaleTargets(sellOrigin, 14))
            {
                GridTurfZone cell = c;
                bool mine = c.ownerGangName == pg.name;
                var it = new NativeItem(c.zoneName, mine
                    ? "Chez toi : tes hommes vendent tranquillement. Argent sale seulement."
                    : "Chez les " + c.ownerGangName + " : argent sale + influence. À 100 %, le carré est à toi. Ils peuvent repérer tes dealers.")
                { AltTitle = mine ? "chez toi" : c.ownerGangName };
                it.Activated += (o, e) =>
                {
                    PlayerHideoutState src = sellFrom ?? RichestStock(drug);
                    if (src == null) { GTA.UI.Screen.ShowSubtitle("Plus de stock."); return; }
                    string msg;
                    bool ok = EmpireLogistics.SendDealers(cell, sellDrug, src, out msg);
                    GTA.UI.Screen.ShowSubtitle(msg, 6000);
                    if (ok) sellTargetMenu.Visible = false;
                };
                sellTargetMenu.Add(it);
            }
        }

        private PlayerHideoutState RichestStock(string drug)
        {
            Gang pg = GangManager.instance.PlayerGang;
            PlayerHideoutState best = null; int bestQty = 0;
            foreach (HideoutDef h in HideoutManager.instance.Map.hideouts)
            {
                if (EmpireLabs.IsLab(h) || HideoutManager.instance.GetOwner(h) != pg) continue;
                PlayerHideoutState s = Data.GetPlayerHideout(h.id);
                ItemStack st = s.items.Find(i => i.itemId == drug);
                if (st != null && st.qty > bestQty) { bestQty = st.qty; best = s; }
            }
            return best;
        }

        #endregion

        private static bool Storable(ItemStack s)
        {
            ItemDef d = Items.Get(s.itemId);
            return d != null && d.category != ItemCategory.cle;
        }

        private void DepositBag(HideoutDef h, PlayerHideoutState s)
        {
            int free = Capacity(h, s) - Used(s);
            int moved = 0;
            foreach (ItemStack st in new List<ItemStack>(Data.inventory))
            {
                if (free <= 0) break;
                if (!Storable(st)) continue;
                int n = System.Math.Min(free, st.qty);
                int taken = Data.TakeFromBag(st.itemId, n);
                if (taken <= 0) continue;
                ItemStack existing = s.items.Find(i => i.itemId == st.itemId);
                if (existing != null) existing.qty += taken; else s.items.Add(new ItemStack(st.itemId, taken));
                free -= taken;
                moved += taken;
            }
            Data.Save();
            GTA.UI.Screen.ShowSubtitle(moved > 0 ? moved + " objet(s) rangé(s)." + (free <= 0 ? " La planque est pleine." : "") : "Rien à ranger (ou plus de place).");
            RefreshPlayerHideoutMenu();
        }

        private void StoreCurrentWeapon(HideoutDef h, PlayerHideoutState s)
        {
            Ped p = Game.Player.Character;
            Weapon w = p.Weapons.Current;
            if (w == null || w.Hash == WeaponHash.Unarmed) { GTA.UI.Screen.ShowSubtitle("Tu n'as rien en main."); return; }
            if (Capacity(h, s) - Used(s) < 2) { GTA.UI.Screen.ShowSubtitle("Plus de place dans l'armurerie."); return; }

            var stored = new StoredWeapon { weaponHash = (int)w.Hash, ammo = w.Ammo };
            p.Weapons.Remove(w);
            s.weapons.Add(stored);
            Data.Save();
            GTA.UI.Screen.ShowSubtitle(Items.WeaponName(stored.weaponHash) + " rangé.");
            RefreshPlayerHideoutMenu();
        }

        private static int SaleValue(List<ItemStack> list)
        {
            int v = 0;
            foreach (ItemStack s in list)
            {
                ItemDef d = Items.Get(s.itemId);
                if (d != null && (d.category == ItemCategory.drogue || d.category == ItemCategory.marchandise || d.category == ItemCategory.valeur))
                    v += d.value * s.qty;
            }
            return v;
        }

        private void SellGoods(PlayerHideoutState s)
        {
            int value = SaleValue(Data.inventory) + SaleValue(s.items);
            if (value <= 0) { GTA.UI.Screen.ShowSubtitle("Rien à écouler."); return; }

            Predicate<ItemStack> sellable = st =>
            {
                ItemDef d = Items.Get(st.itemId);
                return d != null && (d.category == ItemCategory.drogue || d.category == ItemCategory.marchandise || d.category == ItemCategory.valeur);
            };
            // remove first, then pay, then save: no window where goods could be sold twice
            Data.inventory.RemoveAll(sellable);
            s.items.RemoveAll(sellable);
            EmpireMoney.AddDirty(value, show: false); // selling goods brings dirty cash
            Data.AddJournal("Marchandise écoulée : $" + value + ".");
            Data.Save();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PROPERTY_PURCHASE", "HUD_AWARDS", false);
            Notification.Show("Marchandise écoulée : ~o~$" + value + " d'argent sale~s~ (blanchis-le au QG).");
            RefreshPlayerHideoutMenu();
        }

        #endregion
    }
}
