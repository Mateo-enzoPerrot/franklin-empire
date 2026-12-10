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
        private NativeMenu appMenu, garageMenu, streetMenu;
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
            streetMenu = NewMenu("Dans la rue");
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

        private void RefreshAppMenu()
        {
            Gang pg = GangManager.instance.PlayerGang;
            List<TurfZone> mine = ZoneManager.instance.GetZonesControlledByGang(pg.name);
            int income = 0;
            foreach (TurfZone z in mine) income += GangCalculations.CalculateRewardForZone(z, mine.Count);
            int known = 0;
            foreach (HideoutDef h in HideoutManager.instance.Map.hideouts) if (HideoutManager.instance.IsKnown(h)) known++;
            int wars = GangWarManager.instance.GetAllCurrentWarsInvolvingGang(pg).Count;

            appMenu.Name = pg.name + " · " + EmpireArmy.Current(pg) + " hommes";
            appMenu.Clear();

            // status
            appMenu.Add(new NativeItem("Territoires", "Carrés tenus par ton gang.") { AltTitle = mine.Count + " carrés" });
            appMenu.Add(new NativeItem("Effectif", "Hommes disponibles. Les morts au combat sont perdus ; le gang recrute petit à petit.") { AltTitle = EmpireArmy.Describe(pg) });
            appMenu.Add(new NativeItem("Argent sale", "À blanchir au QG (menu du bureau) avant de pouvoir le dépenser.") { AltTitle = EmpireMoney.Describe() });
            appMenu.Add(new NativeItem("Revenu par collecte", "Ce que tes carrés rapportent à chaque collecte.") { AltTitle = "$" + income });
            appMenu.Add(new NativeItem("Planques connues", "Les tiennes et celles que tu as repérées.") { AltTitle = known.ToString() });
            appMenu.Add(new NativeItem("Guerres en cours", "Combats impliquant ton gang en ce moment.") { AltTitle = wars > 0 ? "~r~" + wars : "aucune" });

            // what's happening in the city
            streetMenu.Clear();
            for (int i = Data.rumours.Count - 1; i >= 0; i--)
            {
                string r = Data.rumours[i];
                streetMenu.Add(new NativeItem(r.Length > 60 ? r.Substring(0, 57) + "…" : r, r));
            }
            if (Data.rumours.Count == 0) streetMenu.Add(new NativeItem("Rien pour l'instant", "Lamar te prévient dès qu'il se passe quelque chose."));
            appMenu.AddSubMenu(streetMenu).Title = "Dans la rue";

            // map
            bool shown = ZoneManager.instance.curBlipDisplay == ZoneManager.ZoneBlipDisplay.allZones;
            var map = new NativeCheckboxItem("Carte des territoires", "Les carrés de chaque gang, dans sa couleur, sur la carte et la mini-carte.", shown);
            map.CheckboxChanged += (s, e) => ZoneManager.instance.ChangeBlipDisplay(map.Checked ? ZoneManager.ZoneBlipDisplay.allZones : ZoneManager.ZoneBlipDisplay.none);
            appMenu.Add(map);

            // backup (existing mod features)
            var car = new NativeItem("Envoyer une voiture", "Des membres arrivent dans un véhicule du garage du gang. $" + ModOptions.instance.costToCallBackupCar);
            car.Activated += (s, e) => { appMenu.Visible = false; GangManager.instance.CallCarBackup(); };
            appMenu.Add(car);
            var para = new NativeItem("Renfort parachuté", "Un membre saute en parachute près de toi. $" + ModOptions.instance.costToCallParachutingMember);
            para.Activated += (s, e) => { appMenu.Visible = false; GangManager.instance.CallParachutingBackup(); };
            appMenu.Add(para);

            // missions offered by Lamar
            var mission = EmpireMissions.Current;
            if (mission != null && !mission.active)
            {
                var accept = new NativeItem("~y~Mission : " + mission.target.building,
                    "Descente organisée chez les " + mission.gang.name + " (" + mission.target.zoneName + "). Nettoie les lieux, vide-les ou prends le labo. Prime $" + mission.reward + ", 15 min.")
                { AltTitle = "Accepter" };
                accept.Activated += (s, e) => { EmpireMissions.Accept(); appMenu.Visible = false; };
                appMenu.Add(accept);
                var decline = new NativeItem("   Refuser la mission");
                decline.Activated += (s, e) => { EmpireMissions.Decline(); RefreshAppMenu(); };
                appMenu.Add(decline);
            }
            else if (mission != null && mission.active)
            {
                var gps = new NativeItem("~y~Mission en cours : " + mission.target.building, "Entrée : GPS vers la cible.") { AltTitle = "$" + mission.reward };
                gps.Activated += (s, e) => { World.WaypointPosition = HideoutManager.instance.GpsTarget(mission.target); };
                appMenu.Add(gps);
                var quit = new NativeItem("   Abandonner la mission");
                quit.Activated += (s, e) => { EmpireMissions.Abandon(); RefreshAppMenu(); };
                appMenu.Add(quit);
            }
            else
            {
                appMenu.Add(new NativeItem("Missions", "Lamar te proposera des descentes sur des labos ou des planques. Garde ton téléphone.") { AltTitle = "aucune" });
            }

            if (EmpireGoFast.Active)
            {
                var stop = new NativeItem("~y~Go fast en cours", "Entrée : abandonner le go fast.") { AltTitle = "Abandonner" };
                stop.Activated += (s, e) => { EmpireGoFast.Abandon(); RefreshAppMenu(); };
                appMenu.Add(stop);
            }
            else
            {
                var deliver = new NativeItem("Faire un go fast", "Livre une voiture chargée à plus de 7 km. Un gang rival te poursuit, et la police aussi si elle te repère. Plus la voiture est abîmée, moins ça paie.");
                deliver.Activated += (s, e) => { appMenu.Visible = false; EmpireGoFast.Start(); };
                appMenu.Add(deliver);
            }

            int myLabs = EmpireLabs.LabsOf(pg).Count;
            appMenu.Add(new NativeItem("Labos", "Tes labos de campagne (pris aux autres gangs). Récolte depuis leur bureau.") { AltTitle = myLabs.ToString() });

            // drug trade
            var deal = new NativeItem("Envoyer des dealers ici", "Tes dealers vendent dans le carré où tu te trouves : argent + influence. À 100 %, le carré est à toi. Il faut 5 doses dans ton sac et 2 hommes. Le propriétaire peut les repérer.");
            deal.Activated += (s, e) => { string msg; EmpireDrugs.StartPlayerOp(out msg); GTA.UI.Screen.ShowSubtitle(msg, 5000); RefreshAppMenu(); };
            appMenu.Add(deal);
            foreach (DealerOp op in Data.dealerOps)
            {
                bool ours = op.gang == pg.name;
                appMenu.Add(new NativeItem((ours ? "   Dealers à " : "   ~r~Dealers des " + op.gang + "~s~ à ") + op.cell,
                    ours ? Items.Get(op.drug).label + " : " + op.stock + " restant(s), " + op.men + " hommes." : "Ils grignotent ton carré. Va les chasser (icône sur la carte).")
                { AltTitle = op.influence + " %" });
            }

            // garage
            RefreshGarageMenu();
            appMenu.AddSubMenu(garageMenu).Title = "Garage du gang";

            RefreshBagMenu();
            appMenu.AddSubMenu(bagMenu).Title = "Mon sac";

            var audit = new NativeItem("~y~Test : vérifier tous les lieux", "Franklin fait le tour des planques et labos (environ 2 minutes, ne touche à rien). Le rapport est écrit dans gangModData\\Audit_lieux.txt.");
            audit.Activated += (s, e) => { appMenu.Visible = false; PlaceAudit.Start(); };
            appMenu.Add(audit);

            var full = new NativeItem("Gestion complète", "Le menu complet de l'Empire (touche " + ModOptions.instance.openGangMenuKey + ").");
            full.Activated += (s, e) => { appMenu.Visible = false; RefreshMainMenu(); mainMenu.Visible = true; };
            appMenu.Add(full);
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
