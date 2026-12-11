using GTA.Native;
using GTA.UI;
using LemonUI.Menus;
using System;
using System.Collections.Generic;
using System.IO;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — the "Empire" phone app: status, territory map, backup, gang garage.
    /// Opened by calling the "Empire" contact (FranklinEmpirePhone.dll, via iFruitAddon2) or from the B menu.
    /// </summary>
    public partial class EmpireCore
    {
        private const string PHONE_REQUEST_KEY = "FranklinEmpire.OpenApp";
        private NativeMenu appMenu, garageMenu, streetMenu, gangInfoMenu, labsMenu, missionsMenu, dealersMenu, backupMenu, settingsMenu;
        private long lastPhoneRequest = 0;
        private int nextPhoneCheck = 0, appOpenAt = 0;

        private class GarageEntry
        {
            public string model, label, category;
            public int price;
            public GarageEntry(string model, string label, string category, int price) { this.model = model; this.label = label; this.category = category; this.price = price; }
        }

        private static readonly GarageEntry[] Garage =
        {
            new GarageEntry("bmx", "BMX", "Vélo", 500),
            new GarageEntry("cruiser", "Cruiser", "Vélo", 400),
            new GarageEntry("faggio", "Faggio", "Scooter", 2500),
            new GarageEntry("sanchez", "Sanchez", "Moto", 8000),
            new GarageEntry("pcj", "PCJ 600", "Moto", 9000),
            new GarageEntry("akuma", "Akuma", "Moto", 9000),
            new GarageEntry("daemon", "Daemon", "Moto", 14000),
            new GarageEntry("bagger", "Bagger", "Moto", 16000),
            new GarageEntry("emperor", "Emperor", "Voiture de rue", 4000),
            new GarageEntry("voodoo2", "Voodoo", "Voiture de rue", 5500),
            new GarageEntry("manana", "Manana", "Voiture de rue", 7000),
            new GarageEntry("primo", "Primo", "Voiture de rue", 9000),
            new GarageEntry("sultan", "Sultan", "Voiture de rue", 12000),
            new GarageEntry("chino", "Chino", "Voiture de rue", 22000),
            new GarageEntry("fugitive", "Fugitive", "Voiture de rue", 24000),
            new GarageEntry("buccaneer", "Buccaneer", "Voiture de rue", 29000),
            new GarageEntry("tornado", "Tornado", "Voiture de rue", 30000),
            new GarageEntry("buffalo", "Buffalo", "Voiture de rue", 35000),
            new GarageEntry("peyote", "Peyote", "Voiture de rue", 38000),
            new GarageEntry("mesa", "Mesa", "4x4", 16000),
            new GarageEntry("rebel", "Rebel", "4x4", 22000),
            new GarageEntry("granger", "Granger", "4x4", 35000),
            new GarageEntry("cavalcade", "Cavalcade", "4x4", 60000),
            new GarageEntry("baller", "Baller", "4x4", 90000),
            new GarageEntry("speedo", "Speedo", "Fourgon", 30000),
            new GarageEntry("gburrito", "Gang Burrito", "Fourgon", 65000),
            new GarageEntry("tailgater", "Tailgater", "Berline", 55000),
            new GarageEntry("schafter2", "Schafter", "Berline", 65000),
            new GarageEntry("oracle", "Oracle", "Berline", 80000),
        };

        private void BuildAppMenus()
        {
            appMenu = NewMenu("iFruit · Empire");
            garageMenu = NewMenu("Garage du gang");
            streetMenu = NewMenu("La rue");
            gangInfoMenu = NewMenu("Mon gang");
            labsMenu = NewMenu("Mes labos");
            missionsMenu = NewMenu("Missions");
            dealersMenu = NewMenu("Dealers");
            backupMenu = NewMenu("Renforts");
            settingsMenu = NewMenu("Réglages");
        }

        /// <summary>checks whether the phone module asked to open the app (shared AppDomain value, or the flag file)</summary>
        private void TickPhoneRequests(int now)
        {
            if (appOpenAt > 0 && now >= appOpenAt)
            {
                appOpenAt = 0;
                OpenApp();
            }

            if (now < nextPhoneCheck) return;
            nextPhoneCheck = now + 300;

            bool requested = false;
            object value = AppDomain.CurrentDomain.GetData(PHONE_REQUEST_KEY);
            if (value is long && (long)value > lastPhoneRequest)
            {
                lastPhoneRequest = (long)value;
                requested = true;
            }

            try
            {
                string flag = System.Windows.Forms.Application.StartupPath + "/gangModData/phone_open_app.flag";
                if (File.Exists(flag))
                {
                    long ticks;
                    long.TryParse(File.ReadAllText(flag).Trim(), out ticks);
                    File.Delete(flag);
                    if (ticks > 0 && ticks >= lastPhoneRequest)
                    {
                        lastPhoneRequest = ticks;
                        requested = true;
                    }
                }
            }
            catch (Exception) { }

            if (requested) appOpenAt = now + 1300; // let the phone finish closing
        }

        public void OpenApp()
        {
            if (IsMenuOpen) return;
            if (!EmpireActive)
            {
                OpenMainMenu(); // founding wizard
                return;
            }
            if (!PlayerIsBoss)
            {
                GTA.UI.Screen.ShowSubtitle("L'appli Empire, c'est celle de ~g~Franklin~s~.");
                return;
            }
            RefreshAppMenu();
            appMenu.Visible = true;
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Menu_Accept", "Phone_SoundSet_Default", false);
        }

        /// <summary>
        /// the Empire app on Franklin's phone: everything is run from here (gang, territories, rivals, hideouts, labs, missions,
        /// dealers, backup, garage, bag, news, journal, settings). Each tile of the home screen opens its page.
        /// </summary>
        private void RefreshAppMenu()
        {
            Gang pg = GangManager.instance.PlayerGang;
            RefreshMainMenu(); // fills the territories, rivals, hideouts and journal pages
            List<TurfZone> mine = ZoneManager.instance.GetZonesControlledByGang(pg.name);
            int income = 0;
            foreach (TurfZone z in mine) income += GangCalculations.CalculateRewardForZone(z, mine.Count);
            int wars = GangWarManager.instance.GetAllCurrentWarsInvolvingGang(pg).Count;

            appMenu.Name = pg.name;
            appMenu.Clear();
            EmpireScreen.SetHome(appMenu, "Empire", pg.name + " · " + EmpireArmy.Current(pg) + " hommes",
                mine.Count + " carrés · $" + income + " par collecte · sale " + EmpireMoney.Describe() + (wars > 0 ? " · " + wars + " guerre(s)" : ""), EmpireScreen.Theme.phone);

            // my gang
            gangInfoMenu.Clear();
            gangInfoMenu.Add(new NativeItem("Territoires", "Carrés tenus par ton gang.") { AltTitle = mine.Count + " carrés" });
            gangInfoMenu.Add(new NativeItem("Revenu par collecte", "Ce que tes carrés rapportent à chaque collecte.") { AltTitle = "$" + income });
            gangInfoMenu.Add(new NativeItem("Argent sale", "À blanchir au QG avant de pouvoir le dépenser.") { AltTitle = EmpireMoney.Describe() });
            gangInfoMenu.Add(new NativeItem("Effectif", "Hommes disponibles. Les morts au combat sont perdus ; le gang recrute petit à petit.") { AltTitle = EmpireArmy.Describe(pg) });
            gangInfoMenu.Add(new NativeItem("Membres", "Niveau de tes hommes.") { AltTitle = "Santé " + pg.memberHealth + " · Armure " + pg.memberArmor });
            gangInfoMenu.Add(new NativeItem("Bilan", "Quartiers défendus / perdus.") { AltTitle = Data.zonesDefended + " / " + (Data.zonesLostInFight + Data.zonesLostToAbandon) });
            gangInfoMenu.Add(new NativeItem("Guerres en cours", "Combats impliquant ton gang en ce moment.") { AltTitle = wars > 0 ? wars.ToString() : "aucune" });
            var manage = new NativeItem("Améliorer le gang", "Santé, armure, précision, armes et voitures du gang (menu détaillé du mod).");
            manage.Activated += (s, e) => { appMenu.Visible = false; gangInfoMenu.Visible = false; MenuScript.instance.OpenGangMenu(); };
            gangInfoMenu.Add(manage);
            var zone = new NativeItem("Quartier actuel", "Infos sur le quartier où tu te trouves, et prise de contrôle.");
            zone.Activated += (s, e) => { appMenu.Visible = false; gangInfoMenu.Visible = false; MenuScript.instance.OpenZoneMenu(); };
            gangInfoMenu.Add(zone);
            appMenu.AddSubMenu(gangInfoMenu).Title = "Mon gang";

            appMenu.AddSubMenu(zonesMenu).Title = "Territoires";
            appMenu.Items[appMenu.Items.Count - 1].AltTitle = mine.Count.ToString();
            var attack = new NativeItem("Attaquer", "Ouvre la carte : choisis le carré d'un gang rival et lance l'attaque d'ici.");
            attack.Activated += (s, e) => EmpireMapApp.OpenAttack(Game.Player.Character.Position, appMenu);
            appMenu.Add(attack);
            appMenu.AddSubMenu(rivalsMenu).Title = "Rivaux";
            appMenu.AddSubMenu(hideoutsMenu).Title = "Planques";

            // labs
            labsMenu.Clear();
            List<HideoutDef> myLabs = EmpireLabs.LabsOf(pg);
            foreach (HideoutDef lab in myLabs)
            {
                HideoutDef l = lab;
                PlayerHideoutState st = Data.GetPlayerHideout(l.id);
                if (!string.IsNullOrEmpty(st.labDrug)) EmpireDrugs.UpdateLab(l, st);
                string what = !string.IsNullOrEmpty(st.labDrug) ? Items.Get(st.labDrug).label : Items.Get(string.IsNullOrEmpty(l.drug) ? "meth" : l.drug).label;
                var it = new NativeItem(l.building, what + " · " + l.zoneName + ". La récolte se fait sur place, sur la tablette du labo. Entrée : GPS.") { AltTitle = st.labStock + " doses" };
                it.Activated += (s, e) => { World.WaypointPosition = HideoutManager.instance.GpsTarget(l); GTA.UI.Screen.ShowSubtitle("GPS : ~y~" + l.building); };
                labsMenu.Add(it);
            }
            if (myLabs.Count == 0) labsMenu.Add(new NativeItem("Aucun labo", "Prends un labo ennemi ou abandonné : vide-le, puis prends-le sur place."));
            appMenu.AddSubMenu(labsMenu).Title = "Labos";
            appMenu.Items[appMenu.Items.Count - 1].AltTitle = myLabs.Count.ToString();

            // missions offered by Lamar
            missionsMenu.Clear();
            var mission = EmpireMissions.Current;
            if (mission != null && !mission.active)
            {
                var accept = new NativeItem("Accepter : " + mission.target.building,
                    "Descente chez les " + mission.gang.name + " (" + mission.target.zoneName + "). Nettoie les lieux, vide-les ou prends le labo. Prime $" + mission.reward + ", 15 min.") { AltTitle = "$" + mission.reward };
                accept.Activated += (s, e) => { EmpireMissions.Accept(); missionsMenu.Visible = false; };
                missionsMenu.Add(accept);
                var decline = new NativeItem("Refuser la mission");
                decline.Activated += (s, e) => { EmpireMissions.Decline(); RefreshAppMenu(); };
                missionsMenu.Add(decline);
            }
            else if (mission != null && mission.active)
            {
                var gps = new NativeItem("GPS : " + mission.target.building, "Mission en cours. Entrée : GPS vers la cible.") { AltTitle = "$" + mission.reward };
                gps.Activated += (s, e) => { World.WaypointPosition = HideoutManager.instance.GpsTarget(mission.target); };
                missionsMenu.Add(gps);
                var quit = new NativeItem("Abandonner la mission");
                quit.Activated += (s, e) => { EmpireMissions.Abandon(); RefreshAppMenu(); };
                missionsMenu.Add(quit);
            }
            else missionsMenu.Add(new NativeItem("Aucune mission", "Lamar te proposera des descentes sur des labos ou des planques. Garde ton téléphone."));
            appMenu.AddSubMenu(missionsMenu).Title = "Missions";
            if (mission != null) appMenu.Items[appMenu.Items.Count - 1].AltTitle = mission.active ? "en cours" : "1 offre";

            // drug trade
            dealersMenu.Clear();
            var deal = new NativeItem("Envoyer des dealers ici", "Tes dealers vendent dans le carré où tu te trouves : argent + influence. À 100 %, le carré est à toi. Il faut 5 doses dans ton sac et 2 hommes.");
            deal.Activated += (s, e) => { string msg; EmpireDrugs.StartPlayerOp(out msg); GTA.UI.Screen.ShowSubtitle(msg, 5000); RefreshAppMenu(); };
            dealersMenu.Add(deal);
            var sendFromStock = new NativeItem("Vendre depuis mes planques", "Ouvre la carte : place des points là où tes hommes vont vendre la drogue du stock de tes planques.");
            sendFromStock.Activated += (s, e) => EmpireMapApp.OpenSell(SellableDrugs(null), RichestStock, Game.Player.Character.Position, dealersMenu);
            dealersMenu.Add(sendFromStock);
            foreach (DealerOp op in Data.dealerOps)
            {
                bool ours = op.gang == pg.name;
                dealersMenu.Add(new NativeItem((ours ? "Mes dealers à " : "Dealers des " + op.gang + " à ") + op.cell,
                    ours ? Items.Get(op.drug).label + " : " + op.stock + " restant(s), " + op.men + " hommes." : "Ils grignotent ton carré. Va les chasser (icône sur la carte).")
                { AltTitle = op.influence + " %" });
            }
            appMenu.AddSubMenu(dealersMenu).Title = "Dealers";

            // backup
            backupMenu.Clear();
            var car = new NativeItem("Envoyer une voiture", "Des membres arrivent dans un véhicule du garage du gang.") { AltTitle = "$" + ModOptions.instance.costToCallBackupCar };
            car.Activated += (s, e) => { backupMenu.Visible = false; GangManager.instance.CallCarBackup(); };
            backupMenu.Add(car);
            var para = new NativeItem("Renfort parachuté", "Un membre saute en parachute près de toi.") { AltTitle = "$" + ModOptions.instance.costToCallParachutingMember };
            para.Activated += (s, e) => { backupMenu.Visible = false; GangManager.instance.CallParachutingBackup(); };
            backupMenu.Add(para);
            appMenu.AddSubMenu(backupMenu).Title = "Renforts";

            RefreshGarageMenu();
            appMenu.AddSubMenu(garageMenu).Title = "Garage";
            RefreshBagMenu();
            appMenu.AddSubMenu(bagMenu).Title = "Sac";

            // what's happening in the city
            streetMenu.Clear();
            for (int i = Data.rumours.Count - 1; i >= 0; i--)
            {
                string r = Data.rumours[i];
                streetMenu.Add(new NativeItem(r.Length > 60 ? r.Substring(0, 57) + "…" : r, r));
            }
            if (Data.rumours.Count == 0) streetMenu.Add(new NativeItem("Rien pour l'instant", "Lamar te prévient dès qu'il se passe quelque chose."));
            appMenu.AddSubMenu(streetMenu).Title = "La rue";
            appMenu.AddSubMenu(journalMenu).Title = "Journal";

            // settings
            settingsMenu.Clear();
            bool shown = ZoneManager.instance.curBlipDisplay == ZoneManager.ZoneBlipDisplay.allZones;
            var map = new NativeCheckboxItem("Carte des territoires", "Les carrés de chaque gang, dans sa couleur, sur la carte et la mini-carte.", shown);
            map.CheckboxChanged += (s, e) => ZoneManager.instance.ChangeBlipDisplay(map.Checked ? ZoneManager.ZoneBlipDisplay.allZones : ZoneManager.ZoneBlipDisplay.none);
            settingsMenu.Add(map);
            var timerChoices = new[] { "2 min", "3 min", "5 min" };
            int[] timerValues = { 120, 180, 300 };
            var timerItem = new NativeListItem<string>("Délai pour défendre", "Temps pour rejoindre un quartier attaqué avant de le perdre.", timerChoices);
            timerItem.SelectedIndex = System.Math.Max(0, Array.IndexOf(timerValues, Data.defenseTimerSeconds));
            timerItem.ItemChanged += (s, e) => { Data.defenseTimerSeconds = timerValues[timerItem.SelectedIndex]; MarkDirty(); };
            settingsMenu.Add(timerItem);
            var audit = new NativeItem("Test : vérifier tous les lieux", "Franklin fait le tour des planques et labos (ne touche à rien). Le rapport est écrit dans gangModData\\Audit_lieux.txt.");
            audit.Activated += (s, e) => { settingsMenu.Visible = false; PlaceAudit.Start(); };
            settingsMenu.Add(audit);
            var refound = new NativeItem("Refonder le gang", "Recommence la campagne : nouveau nom, nouveau style, nouveau quartier. Tous les territoires sont redistribués.");
            refound.Activated += (s, e) => { settingsMenu.Visible = false; wizName = pg.name; BuildWizard(); wizardMenu.Visible = true; };
            settingsMenu.Add(refound);
            appMenu.AddSubMenu(settingsMenu).Title = "Réglages";
        }

        private void RefreshGarageMenu()
        {
            Gang pg = GangManager.instance.PlayerGang;
            garageMenu.Clear();
            garageMenu.Name = "Véhicules utilisés par tes hommes";

            foreach (GarageEntry entry in Garage)
            {
                int hash = Game.GenerateHash(entry.model);
                if (!new Model(hash).IsInCdImage) continue;
                bool owned = pg.carVariations.Exists(c => c.modelHash == hash);
                GarageEntry e2 = entry;

                var item = new NativeItem(entry.label,
                    entry.category + (owned ? " · tes hommes l'utilisent. Entrée : le retirer du garage." : " · Entrée : l'acheter pour le gang."))
                {
                    AltTitle = owned ? "~g~possédé" : "$" + entry.price
                };
                item.Activated += (s, e) =>
                {
                    if (owned)
                    {
                        if (pg.carVariations.Count <= 1) { GTA.UI.Screen.ShowSubtitle("Garde au moins un véhicule."); return; }
                        pg.RemoveGangCar(new PotentialGangVehicle(hash));
                        GTA.UI.Screen.ShowSubtitle(e2.label + " retiré du garage.");
                    }
                    else
                    {
                        if (!MindControl.AddOrSubtractMoneyToProtagonist(-e2.price, true)) { GTA.UI.Screen.ShowSubtitle("Il te faut $" + e2.price + "."); return; }
                        MindControl.AddOrSubtractMoneyToProtagonist(-e2.price);
                        pg.AddGangCar(new PotentialGangVehicle(hash));
                        Data.AddJournal("Garage : " + e2.label + " acheté pour le gang.");
                        Data.Save();
                        Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PROPERTY_PURCHASE", "HUD_AWARDS", false);
                        GTA.UI.Screen.ShowSubtitle(e2.label + " ajouté : tes hommes vont l'utiliser.");
                    }
                    RefreshGarageMenu();
                };
                garageMenu.Add(item);
            }
        }
    }
}
