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
        private NativeMenu bagMenu, phMenu, phStockMenu, phArmoryMenu;
        private HideoutVisit phVisit;

        private static readonly int[] StorageCost = { 0, 0, 15000, 40000 };
        private static readonly int[] SecurityCost = { 0, 0, 20000, 50000 };
        private static readonly int[] EquipmentCost = { 0, 0, 25000, 60000 };

        private void BuildHideoutMenus()
        {
            bagMenu = NewMenu("Mon sac");
            phMenu = NewMenu("Ma planque");
            phStockMenu = NewMenu("Stock de la planque");
            phArmoryMenu = NewMenu("Armurerie");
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

        private int Capacity(HideoutDef h, PlayerHideoutState s)
        {
            int baseCap = h.size == HideoutSize.large ? 60 : h.size == HideoutSize.medium ? 30 : 15;
            return baseCap * s.storageLevel;
        }

        private static int Used(PlayerHideoutState s)
        {
            int used = s.weapons.Count * 2;
            foreach (ItemStack i in s.items) used += i.qty;
            return used;
        }

        private static int MaxLevel(HideoutDef h) { return h.size == HideoutSize.small ? 2 : 3; }

        public void OpenPlayerHideoutMenu(HideoutVisit visit)
        {
            if (IsMenuOpen) return;
            phVisit = visit;
            RefreshPlayerHideoutMenu();
            EmpireScreen.Mode = EmpireScreen.Device.desk; // the hideout's own machine, not the phone
            phMenu.Visible = true;
        }

        private void RefreshPlayerHideoutMenu()
        {
            HideoutDef h = phVisit.def;
            PlayerHideoutState s = phVisit.playerState;
            phMenu.Name = h.building;
            phMenu.Clear();

            phMenu.Add(new NativeItem("Stockage", "Place utilisée / capacité. Une arme compte pour 2.") { AltTitle = Used(s) + " / " + Capacity(h, s) });
            phMenu.Add(new NativeItem("Niveaux", "Stockage · sécurité · équipement (max " + MaxLevel(h) + " ici).")
            {
                AltTitle = s.storageLevel + " · " + s.securityLevel + " · " + s.equipmentLevel
            });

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
            if (s.items.Count == 0) phStockMenu.Add(new NativeItem("Rien en stock"));
            phMenu.AddSubMenu(phStockMenu).Title = "Consulter le stock";

            var deposit = new NativeItem("Déposer tout le sac", "Range drogue, marchandises, objets de valeur, gilets et trousses (dans la limite de la place).");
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

            // equipment unlocked by upgrades
            if (s.equipmentLevel >= 2)
            {
                var ammo = new NativeItem("Prendre des munitions", "Gratuit, une fois par heure.");
                ammo.Activated += (o, e) =>
                {
                    if (DateTime.UtcNow.Ticks < s.nextFreeAmmoTicks) { GTA.UI.Screen.ShowSubtitle("Pas encore réapprovisionné."); return; }
                    if (!HideoutContent.GiveAmmo(Game.Player.Character, 2)) { GTA.UI.Screen.ShowSubtitle("Sors une arme à feu d'abord."); return; }
                    s.nextFreeAmmoTicks = DateTime.UtcNow.AddHours(1).Ticks;
                    Data.Save();
                    GTA.UI.Screen.ShowSubtitle("Armes rechargées.");
                };
                phMenu.Add(ammo);
            }
            if (s.equipmentLevel >= 3)
            {
                var vest = new NativeItem("Prendre un gilet pare-balles", "Gratuit, une fois par heure.");
                vest.Activated += (o, e) =>
                {
                    if (DateTime.UtcNow.Ticks < s.nextFreeVestTicks) { GTA.UI.Screen.ShowSubtitle("Pas encore réapprovisionné."); return; }
                    Game.Player.Character.Armor = 100;
                    s.nextFreeVestTicks = DateTime.UtcNow.AddHours(1).Ticks;
                    Data.Save();
                    GTA.UI.Screen.ShowSubtitle("Gilet enfilé.");
                };
                phMenu.Add(vest);
            }

            // drug lab
            EmpireDrugs.UpdateLab(h, s);
            if (string.IsNullOrEmpty(s.labDrug))
            {
                foreach (EmpireDrugs.LabType lab in EmpireDrugs.Labs)
                {
                    if (h.size == HideoutSize.small && !lab.smallOk) continue;
                    EmpireDrugs.LabType l = lab;
                    var install = new NativeItem("Installer : " + lab.label, "Produit du " + Items.Get(lab.drug).label.ToLower() + " en continu, même quand tu n'es pas là.") { AltTitle = "$" + lab.price };
                    install.Activated += (o, e) =>
                    {
                        if (!MindControl.AddOrSubtractMoneyToProtagonist(-l.price, true)) { GTA.UI.Screen.ShowSubtitle("Il te faut $" + l.price + "."); return; }
                        MindControl.AddOrSubtractMoneyToProtagonist(-l.price);
                        s.labDrug = l.drug; s.labLevel = 1; s.labStock = 0; s.labProgress = 0; s.labLastTicks = DateTime.UtcNow.Ticks;
                        Data.AddJournal(h.building + " : " + l.label + " installé.");
                        Data.Save();
                        Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PROPERTY_PURCHASE", "HUD_AWARDS", false);
                        RefreshPlayerHideoutMenu();
                    };
                    phMenu.Add(install);
                }
            }
            else
            {
                ItemDef drug = Items.Get(s.labDrug);
                var harvest = new NativeItem("Labo : récolter", drug.label + " · " + EmpireDrugs.LabRatePerHour(h, s) + " par heure (temps réel) · niveau " + s.labLevel) { AltTitle = s.labStock + " / " + EmpireDrugs.LabCapacity(s) };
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
                phMenu.Add(harvest);
                if (s.labLevel < 3)
                {
                    int cost = s.labLevel == 1 ? 30000 : 70000;
                    var up = new NativeItem("Labo : améliorer", "Double puis triple la production et la capacité.") { AltTitle = "niv " + (s.labLevel + 1) + " · $" + cost };
                    up.Activated += (o, e) =>
                    {
                        if (!MindControl.AddOrSubtractMoneyToProtagonist(-cost, true)) { GTA.UI.Screen.ShowSubtitle("Il te faut $" + cost + "."); return; }
                        MindControl.AddOrSubtractMoneyToProtagonist(-cost);
                        EmpireDrugs.UpdateLab(h, s);
                        s.labLevel++;
                        Data.Save();
                        RefreshPlayerHideoutMenu();
                    };
                    phMenu.Add(up);
                }
            }

            if (h.isMain)
            {
                var wash = new NativeItem("Blanchir l'argent sale", "Tout l'argent sale part au lavage. Il revient propre petit à petit (" + EmpireMoney.RatePerHour() + " $/h, temps réel), moins 25 %. Plus de stockage au QG = lavage plus rapide.")
                { AltTitle = EmpireMoney.Describe() };
                wash.Activated += (o, e) =>
                {
                    int n = EmpireMoney.StartLaundering();
                    GTA.UI.Screen.ShowSubtitle(n > 0 ? "$" + n + " au lavage." : "Pas d'argent sale à blanchir.");
                    RefreshPlayerHideoutMenu();
                };
                phMenu.Add(wash);

                int value = SaleValue(Data.inventory) + SaleValue(s.items);
                var sell = new NativeItem("Écouler la marchandise", "Vend la drogue, les marchandises et les objets de valeur du sac et du stock.") { AltTitle = "$" + value };
                sell.Activated += (o, e) => SellGoods(s);
                phMenu.Add(sell);
            }

            AddUpgrade(h, s, "Stockage", s.storageLevel, StorageCost, () => s.storageLevel++);
            AddUpgrade(h, s, "Sécurité", s.securityLevel, SecurityCost, () => s.securityLevel++);
            AddUpgrade(h, s, "Équipement", s.equipmentLevel, EquipmentCost, () => s.equipmentLevel++);

            var crew = new NativeItem("Emmener 2 membres avec toi", "Ils te suivent à la sortie (touche de groupe habituelle pour les renvoyer).");
            crew.Activated += (o, e) =>
            {
                int n = phVisit.RecruitOwnMembers(2);
                GTA.UI.Screen.ShowSubtitle(n > 0 ? n + " membre(s) te suivent." : "Personne de disponible.");
            };
            phMenu.Add(crew);
        }

        private void AddUpgrade(HideoutDef h, PlayerHideoutState s, string name, int level, int[] costs, Action apply)
        {
            if (level >= MaxLevel(h))
            {
                phMenu.Add(new NativeItem("Améliorer : " + name, "Niveau maximum pour cette planque.") { AltTitle = "max" });
                return;
            }
            int cost = costs[level + 1];
            var item = new NativeItem("Améliorer : " + name, UpgradeHint(name, level + 1)) { AltTitle = "niv " + (level + 1) + " · $" + cost };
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
            phMenu.Add(item);
        }

        private static string UpgradeHint(string name, int next)
        {
            switch (name)
            {
                case "Stockage": return "Plus de place pour tes marchandises et tes armes.";
                case "Sécurité": return "Plus de tes hommes en permanence dans la planque.";
                default: return next == 2 ? "Débloque des munitions gratuites." : "Débloque un gilet pare-balles gratuit.";
            }
        }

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
