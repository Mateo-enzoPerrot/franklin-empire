using GTA.Math;
using GTA.Native;
using GTA.UI;
using LemonUI;
using LemonUI.Menus;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — campaign layer on top of Gang and Turf.
    /// Phase 1: founding wizard, Los Santos gangs, Empire menu, attack alerts with a defense timer,
    /// Franklin-only control and income kept for Franklin.
    /// </summary>
    public partial class EmpireCore : Script
    {
        public static EmpireCore instance;

        private static EmpireData data;

        public static EmpireData Data
        {
            get
            {
                if (data == null) data = EmpireData.Load();
                return data;
            }
        }

        /// <summary>true once Franklin has founded his gang</summary>
        public static bool EmpireActive { get { return Data.setupDone; } }

        /// <summary>true if the player is Franklin (or a gang member Franklin is mind-controlling)</summary>
        public static bool PlayerIsBoss
        {
            get
            {
                Ped boss = MindControl.HasChangedBody ? MindControl.theOriginalPed : Game.Player.Character;
                return boss != null && boss.Exists() && boss.Model == new Model(PedHash.Franklin);
            }
        }

        public bool IsMenuOpen { get { return pool.AreAnyVisible || keyboardOpen; } }

        private readonly ObjectPool pool = new ObjectPool();
        private NativeMenu wizardMenu, mainMenu, zonesMenu, rivalsMenu, journalMenu, hideoutsMenu;

        // wizard state
        private string wizName = "Clinton Crew";
        private int wizColor = 3, wizCrew = 0, wizZone = 0;
        private bool keyboardOpen = false;

        // defense alerts
        private class DefenseAlert
        {
            public GangWar war;
            public string zoneName, attackerName;
            public int deadline;
            public bool arrived, abandoned;
        }

        private readonly List<DefenseAlert> alerts = new List<DefenseAlert>();
        private TextElement timerText, warHudText;

        private EmpireModule[] alwaysModules, empireModules;
        private bool initialized = false;
        private int startTime = 0;
        private bool introShown = false;
        private bool dataDirty = false;
        private int lastSaveTime = 0;

        public EmpireCore()
        {
            instance = this;
            Tick += OnTick;
            Aborted += OnAbort;
        }

        #region tick

        private void Init()
        {
            initialized = true;
            startTime = Game.GameTime;

            timerText = new TextElement("", new Point(), 0.6f, Color.FromArgb(255, 230, 60, 60))
            {
                Alignment = Alignment.Center,
                Outline = true,
                Position = new Point((int)GTA.UI.Screen.Width / 2, 50),
            };

            EmpireGrid.LoadExisting();
            new HideoutManager();
            bool hadGrid = EmpireGrid.Active || Data.gridVersion >= EmpireGrid.DATA_VERSION;
            EmpireGrid.EnsureGrid();
            if (!hadGrid && EmpireGrid.Active)
            {
                ZoneManager.instance.ChangeBlipDisplay(ZoneManager.ZoneBlipDisplay.allZones);
                QueueNotice(() => Notification.Show(NotificationIcon.Lamar, "Lamar", "Nouvelle carte",
                    "Les territoires sont maintenant des carrés. Ouvre la carte : chaque gang a sa couleur. (Menu ~b~" + ModOptions.instance.openGangMenuKey + "~s~ pour masquer ou afficher)"));
            }
            MigrateMapIfNeeded();
            if (EmpireActive && EmpireGrid.Active) EmpireDrugs.RefreshBlips();
            EmpireWar.UpgradeExistingCampaign();
            EmpireWar.ApplyWarOptions();
            ModOptions.OnModOptionsReloaded += EmpireWar.ApplyWarOptions;

            warHudText = new TextElement("", new Point(), 0.45f, Color.White)
            {
                Alignment = Alignment.Center,
                Outline = true,
                Position = new Point((int)GTA.UI.Screen.Width / 2, 50),
            };
            HideoutManager.instance.RefreshBlips();

            BuildMenus();
            BuildModules();
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!ModCore.doneStarting) return;
            if (!initialized) Init();

            int now = Game.GameTime;
            foreach (EmpireModule m in alwaysModules) m.Tick(now);

            if (!EmpireActive)
            {
                if (!introShown && PlayerIsBoss && now - startTime > 15000)
                {
                    introShown = true;
                    Notification.Show(NotificationIcon.Lamar, "Lamar", "Ton propre gang",
                        "Franklin, il est temps de monter ton propre gang. Appuie sur ~b~" + ModOptions.instance.openGangMenuKey + "~s~ pour le fonder.");
                }
                return;
            }

            foreach (EmpireModule m in empireModules) m.Tick(now);
        }

        /// <summary>
        /// everything the script runs each frame, in order. Each module is protected: an error in one of them
        /// never stops the others (an error leaving OnTick would make ScriptHookVDotNet stop the whole Empire).
        /// </summary>
        private void BuildModules()
        {
            alwaysModules = new[]
            {
                new EmpireModule("Menus", n => pool.Process()),
                new EmpireModule("Clavier", n => TickKeyboard()),
                new EmpireModule("Messages", TickPendingNotices),
                new EmpireModule("Téléphone", TickPhoneRequests),
            };
            empireModules = new[]
            {
                new EmpireModule("Alertes de défense", TickDefenseAlerts),
                new EmpireModule("Revenus", n => TickPendingIncome()),
                new EmpireModule("Effectifs", EmpireArmy.Tick),
                new EmpireModule("Événements", EmpireWorld.Tick),
                new EmpireModule("Drogue", EmpireDrugs.Tick),
                new EmpireModule("Labos", EmpireLabs.Tick),
                new EmpireModule("Missions", EmpireMissions.Tick),
                new EmpireModule("Argent", EmpireMoney.Tick),
                new EmpireModule("Gangs calmes", EmpireCalm.Tick),
                new EmpireModule("Test des lieux", PlaceAudit.Tick),
                new EmpireModule("Gangs du jeu", TickNativeLink),
                new EmpireModule("Affichage de guerre", TickWarHud),
                new EmpireModule("Planques", n => HideoutManager.instance.Tick(n)),
                new EmpireModule("Visite de planque", HideoutVisit.TickManager),
                new EmpireModule("Territoires", TickTerritoryAnnounce),
                new EmpireModule("Sauvegarde", TickSave),
            };
        }

        private void TickNativeLink(int now)
        {
            if (now < nextNativeLink) return;
            nextNativeLink = now + 30000;
            EmpireNatives.Apply();
        }

        private void TickWarHud(int now)
        {
            GangWar fw = GangWarManager.instance.focusedWar;
            if (fw == null || string.IsNullOrEmpty(fw.empireHudText)) return;
            warHudText.Caption = fw.empireHudText;
            warHudText.Position = new Point((int)GTA.UI.Screen.Width / 2, alerts.Exists(a => !a.arrived) ? 85 : 50);
            warHudText.Draw();
        }

        private void TickSave(int now)
        {
            if (!dataDirty || now - lastSaveTime <= 5000) return;
            Data.Save();
            dataDirty = false;
            lastSaveTime = now;
        }

        private void OnAbort(object sender, EventArgs e)
        {
            if (data != null && dataDirty) data.Save();
            HideoutVisit.AbortCurrent();
            EmpireWorld.Abort();
            EmpireDrugs.Abort();
            if (HideoutManager.instance != null) HideoutManager.instance.RemoveAllBlips();
            foreach (var alert in alerts)
            {
                if (alert.war != null) alert.war.holdAutoResolve = false;
            }
        }

        private void MarkDirty() { dataDirty = true; }

        /// <summary>asks for EmpireData to be saved within a few seconds</summary>
        public static void RequestSave() { if (instance != null) instance.MarkDirty(); }

        /// <summary>messages raised while the game is still loading; shown once Franklin is really playable</summary>
        private readonly List<Action> pendingNotices = new List<Action>();
        private int nextNoticeTime = 0;

        private void QueueNotice(Action show)
        {
            pendingNotices.Add(show);
        }

        private void TickPendingNotices(int now)
        {
            if (pendingNotices.Count == 0 || now < nextNoticeTime) return;
            bool ready = now - startTime > 8000 && !Game.IsLoading && GTA.UI.Screen.IsFadedIn &&
                Game.Player.CanControlCharacter && Game.Player.Character.IsAlive;
            if (!ready) return;
            pendingNotices[0]();
            pendingNotices.RemoveAt(0);
            nextNoticeTime = now + 4000; // one at a time
        }

        private int nextNativeLink = 0;
        private string lastTerritoryOwner = null;
        private int nextTerritoryCheck = 0;

        /// <summary>a short line when Franklin crosses into another gang's square</summary>
        private void TickTerritoryAnnounce(int now)
        {
            if (now < nextTerritoryCheck || !EmpireGrid.Active || HideoutVisit.current != null) return;
            nextTerritoryCheck = now + 1000;
            if (!PlayerIsBoss) return;

            TurfZone cell = EmpireGrid.CellAt(Game.Player.Character.Position);
            string owner = cell == null ? "" : cell.ownerGangName;
            if (lastTerritoryOwner == null) { lastTerritoryOwner = owner; return; }
            if (owner == lastTerritoryOwner) return;
            lastTerritoryOwner = owner;

            if (cell == null) return;
            Gang g = GangManager.instance.GetGangByName(owner);
            string text = g == null ? "~c~Territoire neutre" : g.isPlayerOwned ? "~g~Ton territoire" : "Territoire des ~r~" + g.name + "~s~ (niveau " + cell.value + ")";
            GTA.UI.Screen.ShowSubtitle(text, 2500);
        }

        #endregion

        #region income

        public static void StorePendingIncome(int amount)
        {
            Data.pendingIncome += amount;
            if (instance != null) instance.MarkDirty();
        }

        private void TickPendingIncome()
        {
            if (Data.pendingIncome > 0 && PlayerIsBoss && !MindControl.HasChangedBody)
            {
                int amount = Data.pendingIncome;
                Data.pendingIncome = 0;
                MindControl.AddOrSubtractMoneyToProtagonist(amount);
                Notification.Show(NotificationIcon.Lamar, "Lamar", "Recette du gang",
                    "Pendant ton absence, nos quartiers ont rapporté ~g~$" + amount + "~s~.");
                MarkDirty();
            }
        }

        #endregion

        #region defense alerts

        private void TickDefenseAlerts(int now)
        {
            List<GangWar> wars = GangWarManager.instance.ActiveWars;
            Gang playerGang = GangManager.instance.PlayerGang;

            // new attacks on Franklin's turf
            foreach (GangWar war in wars)
            {
                if (war.defendingGang != playerGang || alerts.Exists(a => a.war == war)) continue;

                var alert = new DefenseAlert
                {
                    war = war,
                    zoneName = war.warZone.zoneName,
                    attackerName = war.attackingGang.name,
                    deadline = now + Data.defenseTimerSeconds * 1000,
                    arrived = war.playerNearWarzone,
                };
                war.holdAutoResolve = !alert.arrived;
                alerts.Add(alert);

                if (!alert.arrived)
                {
                    World.WaypointPosition = war.warZone.zoneBlipPosition;
                    Notification.Show(NotificationIcon.Lamar, "Lamar", "On se fait attaquer !",
                        "Les ~r~" + alert.attackerName + "~s~ débarquent sur ~y~" + alert.zoneName +
                        "~s~ ! Ramène-toi avant qu'on perde le quartier. (GPS activé)", false, true);
                    Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "CHECKPOINT_MISSED", "HUD_MINI_GAME_SOUNDSET", false);
                }
            }

            DefenseAlert mostUrgent = null;

            for (int i = alerts.Count - 1; i >= 0; i--)
            {
                DefenseAlert alert = alerts[i];

                // war over: record the result
                if (!wars.Contains(alert.war) || alert.war.defendingGang != playerGang || alert.war.warZone.zoneName != alert.zoneName)
                {
                    TurfZone zone = ZoneManager.instance.zoneData.zoneList.Find(z => z.zoneName == alert.zoneName);
                    bool kept = zone != null && zone.ownerGangName == playerGang.name;
                    if (kept)
                    {
                        Data.zonesDefended++;
                        Data.AddJournal(alert.zoneName + " défendu contre les " + alert.attackerName + ".");
                    }
                    else if (alert.abandoned)
                    {
                        Data.zonesLostToAbandon++;
                        Data.AddJournal(alert.zoneName + " abandonné aux " + alert.attackerName + ".");
                    }
                    else
                    {
                        Data.zonesLostInFight++;
                        Data.AddJournal(alert.zoneName + " perdu face aux " + alert.attackerName + ".");
                    }
                    MarkDirty();
                    alerts.RemoveAt(i);
                    continue;
                }

                if (alert.arrived) continue;

                if (alert.war.playerNearWarzone)
                {
                    alert.arrived = true;
                    alert.war.holdAutoResolve = false;
                    GTA.UI.Screen.ShowSubtitle("Défends ~y~" + alert.zoneName + "~s~ ! Repousse les ~r~" + alert.attackerName + "~s~.", 6000);
                    continue;
                }

                if (now > alert.deadline)
                {
                    alert.abandoned = true;
                    alert.war.holdAutoResolve = false;
                    Notification.Show(NotificationIcon.Lamar, "Lamar", "Quartier perdu",
                        "Personne n'est venu défendre ~y~" + alert.zoneName + "~s~. Les ~r~" + alert.attackerName + "~s~ l'ont pris.");
                    alert.war.EndWar(false);
                    continue;
                }

                if (mostUrgent == null || alert.deadline < mostUrgent.deadline) mostUrgent = alert;
            }

            if (mostUrgent != null)
            {
                int secondsLeft = System.Math.Max(0, (mostUrgent.deadline - now) / 1000);
                timerText.Caption = string.Format("DÉFENDS {0} : {1}:{2:00}", mostUrgent.zoneName.ToUpper(), secondsLeft / 60, secondsLeft % 60);
                timerText.Draw();
            }
        }

        #endregion

        #region menus

        private NativeMenu NewMenu(string subtitle)
        {
            var menu = new NativeMenu("L'Empire", subtitle)
            {
                MouseBehavior = MenuMouseBehavior.Disabled,
            };
            pool.Add(menu);
            return menu;
        }

        private void BuildMenus()
        {
            wizardMenu = NewMenu("Fonder ton gang");
            mainMenu = NewMenu("Le gang de Franklin");
            zonesMenu = NewMenu("Mes territoires");
            rivalsMenu = NewMenu("Gangs de Los Santos");
            journalMenu = NewMenu("Journal");
            hideoutsMenu = NewMenu("Planques connues");
            BuildHideoutMenus();
            BuildAppMenus();
            BuildWizard();
        }

        /// <summary>called with the gang menu key (B by default)</summary>
        public void OpenMainMenu()
        {
            if (IsMenuOpen || MenuScript.instance.curInputType != MenuScript.DesiredInputType.none) return;

            if (!EmpireActive)
            {
                BuildWizard();
                wizardMenu.Visible = true;
                return;
            }

            RefreshMainMenu();
            mainMenu.Visible = true;
        }

        private void BuildWizard()
        {
            wizardMenu.Clear();

            var nameItem = new NativeItem("Nom du gang", "Appuie sur Entrée pour choisir le nom.") { AltTitle = wizName };
            nameItem.Activated += (s, e) => OpenKeyboard(nameItem);
            wizardMenu.Add(nameItem);

            var colorItem = new NativeListItem<string>("Couleur", "La couleur du gang sur la carte, sur les voitures et pour les membres.", LoreGangs.ColorLabels);
            colorItem.SelectedIndex = wizColor;
            colorItem.ItemChanged += (s, e) => wizColor = colorItem.SelectedIndex;
            wizardMenu.Add(colorItem);

            var crewLabels = new List<string>();
            foreach (var c in LoreGangs.Crews) crewLabels.Add(c.label);
            var crewItem = new NativeListItem<string>("Style de l'équipe", LoreGangs.Crews[wizCrew].description, crewLabels.ToArray());
            crewItem.SelectedIndex = wizCrew;
            crewItem.ItemChanged += (s, e) =>
            {
                wizCrew = crewItem.SelectedIndex;
                crewItem.Description = LoreGangs.Crews[wizCrew].description;
            };
            wizardMenu.Add(crewItem);

            var zoneLabels = new List<string>();
            foreach (var z in LoreGangs.StartZones) zoneLabels.Add(z.zoneName);
            var zoneItem = new NativeListItem<string>("Territoire de départ", LoreGangs.StartZones[wizZone].description, zoneLabels.ToArray());
            zoneItem.SelectedIndex = wizZone;
            zoneItem.ItemChanged += (s, e) =>
            {
                wizZone = zoneItem.SelectedIndex;
                zoneItem.Description = LoreGangs.StartZones[wizZone].description;
            };
            wizardMenu.Add(zoneItem);

            var foundItem = new NativeItem("~g~Fonder le gang",
                "Remplace les gangs actuels du mod par ceux de Los Santos (Families, Ballas, Vagos, Marabunta, Lost MC, Kkangpae). " +
                "Les anciens fichiers sont sauvegardés avant.");
            foundItem.Activated += (s, e) =>
            {
                wizardMenu.Visible = false;
                FoundEmpire();
            };
            wizardMenu.Add(foundItem);
        }

        private NativeItem keyboardTarget;

        private void OpenKeyboard(NativeItem target)
        {
            keyboardTarget = target;
            wizardMenu.Visible = false;
            Function.Call(Hash.DISPLAY_ONSCREEN_KEYBOARD, 0, "FMMC_KEY_TIP8", "", wizName, "", "", "", 30);
            keyboardOpen = true;
        }

        private void TickKeyboard()
        {
            if (!keyboardOpen) return;

            int state = Function.Call<int>(Hash.UPDATE_ONSCREEN_KEYBOARD);
            if (state == 0) return; // still typing

            if (state == 1)
            {
                string typed = Function.Call<string>(Hash.GET_ONSCREEN_KEYBOARD_RESULT);
                if (!string.IsNullOrWhiteSpace(typed))
                {
                    wizName = typed.Trim();
                    if (keyboardTarget != null) keyboardTarget.AltTitle = wizName;
                }
            }

            keyboardOpen = false;
            wizardMenu.Visible = true;
        }

        private void RefreshMainMenu()
        {
            Gang pg = GangManager.instance.PlayerGang;
            List<TurfZone> myZones = ZoneManager.instance.GetZonesControlledByGang(pg.name);

            mainMenu.Name = pg.name + " · " + EmpireArmy.Current(pg) + " hommes";
            mainMenu.Clear();

            int income = 0;
            foreach (TurfZone z in myZones) income += GangCalculations.CalculateRewardForZone(z, myZones.Count);

            mainMenu.Add(new NativeItem("Territoires", "Nombre de quartiers tenus par ton gang.") { AltTitle = myZones.Count.ToString() });
            mainMenu.Add(new NativeItem("Revenu par collecte", "Ce que tes quartiers rapportent à chaque collecte.") { AltTitle = "$" + income });
            mainMenu.Add(new NativeItem("Argent sale", "Butin, ventes de drogue, missions. Il faut le blanchir au QG (menu du bureau) pour pouvoir le dépenser.") { AltTitle = EmpireMoney.Describe() });
            mainMenu.Add(new NativeItem("Effectif", "Tes hommes disponibles. Les morts au combat sont perdus ; le gang recrute petit à petit, plus vite avec plus de territoire.")
            {
                AltTitle = EmpireArmy.Describe(pg)
            });
            mainMenu.Add(new NativeItem("Membres", "Niveau de tes hommes (améliorable dans « Gérer le gang »).")
            {
                AltTitle = "Santé " + pg.memberHealth + " · Armure " + pg.memberArmor + " · Précision " + pg.memberAccuracyLevel
            });
            mainMenu.Add(new NativeItem("Bilan", "Quartiers défendus / perdus.")
            {
                AltTitle = Data.zonesDefended + " défendus · " + (Data.zonesLostInFight + Data.zonesLostToAbandon) + " perdus"
            });

            // territories
            zonesMenu.Clear();
            if (myZones.Count == 0)
            {
                zonesMenu.Add(new NativeItem("Aucun territoire", "Prends un quartier avec Shift + " + ModOptions.instance.openZoneMenuKey + " dans une zone neutre ou ennemie."));
            }
            foreach (TurfZone z in myZones)
            {
                TurfZone zone = z;
                bool contested = zone.IsBeingContested();
                var item = new NativeItem((contested ? "~r~" : "") + zone.zoneName, "Entrée : GPS vers ce quartier.")
                {
                    AltTitle = contested ? "ATTAQUÉ" : "niveau " + zone.value
                };
                item.Activated += (s, e) => SetGps(zone);
                zonesMenu.Add(item);
            }
            mainMenu.AddSubMenu(zonesMenu).Title = "Mes territoires";

            // rivals
            rivalsMenu.Clear();
            foreach (Gang g in GangManager.instance.GetAllAiGangs())
            {
                List<TurfZone> theirZones = ZoneManager.instance.GetZonesControlledByGang(g.name);
                var names = new List<string>();
                foreach (TurfZone z in theirZones) names.Add(z.zoneName);
                Gang gang = g;
                int knownHideouts = HideoutManager.instance.GetKnownHideoutsOf(g).Count;
                var item = new NativeItem(g.name,
                    "Quartiers : " + (names.Count > 0 ? string.Join(", ", names) : "aucun") +
                    "~n~Planques repérées : " + (knownHideouts > 0 ? knownHideouts.ToString() : "aucune") +
                    "~n~Effectif : " + EmpireArmy.Describe(g) + " · Caisse : $" + g.moneyAvailable + " · Santé " + g.memberHealth + " · Armure " + g.memberArmor +
                    "~n~Entrée : GPS vers leur quartier le plus proche.")
                {
                    AltTitle = theirZones.Count + (theirZones.Count > 1 ? " quartiers" : " quartier")
                };
                item.Activated += (s, e) => GpsToClosestZoneOf(gang);
                rivalsMenu.Add(item);
            }
            mainMenu.AddSubMenu(rivalsMenu).Title = "Gangs de Los Santos";

            // known hideouts only: ours + discovered. Undiscovered enemy hideouts never appear here.
            hideoutsMenu.Clear();
            bool anyHideout = false;
            foreach (HideoutDef h in HideoutManager.instance.Map.hideouts)
            {
                if (!HideoutManager.instance.IsKnown(h)) continue;
                anyHideout = true;
                HideoutDef hideout = h;
                Gang owner = HideoutManager.instance.GetOwner(h);
                string ownerText = owner == null ? "abandonnée" : (owner.isPlayerOwned ? "~g~à nous" : "~r~" + owner.name);
                var item = new NativeItem(h.label, h.zoneName + (h.isMain ? " · quartier général" : "") + "~n~Entrée : GPS vers la planque.") { AltTitle = ownerText };
                item.Activated += (s, e) =>
                {
                    World.WaypointPosition = HideoutManager.instance.GpsTarget(hideout);
                    GTA.UI.Screen.ShowSubtitle("GPS : ~y~" + hideout.label);
                };
                hideoutsMenu.Add(item);

                if (Game.Player.Character.Position.DistanceTo2D(h.position) < 150f)
                {
                    var place = new NativeItem("   ↳ Mettre l'entrée ici", "Place-toi dehors juste devant la porte du bâtiment, puis valide. L'entrée de « " + h.building + " » sera déplacée là.");
                    place.Activated += (s, e) =>
                    {
                        string msg;
                        HideoutManager.instance.PlaceEntranceHere(hideout, out msg);
                        GTA.UI.Screen.ShowSubtitle(msg, 4000);
                        hideoutsMenu.Visible = false;
                    };
                    hideoutsMenu.Add(place);
                }
            }
            if (!anyHideout) hideoutsMenu.Add(new NativeItem("Aucune planque connue", "Approche-toi des quartiers ennemis pour repérer leurs planques."));
            mainMenu.AddSubMenu(hideoutsMenu).Title = "Planques connues";

            RefreshBagMenu();
            mainMenu.AddSubMenu(bagMenu).Title = "Mon sac";

            // journal
            journalMenu.Clear();
            if (Data.journal.Count == 0) journalMenu.Add(new NativeItem("Rien pour l'instant"));
            for (int i = Data.journal.Count - 1; i >= 0; i--)
            {
                journalMenu.Add(new NativeItem(Data.journal[i], Data.journal[i]));
            }
            mainMenu.AddSubMenu(journalMenu).Title = "Journal";

            var appItem = new NativeItem("Ouvrir l'appli Empire", "La même appli que le contact « Empire » du téléphone.");
            appItem.Activated += (s, e) => { mainMenu.Visible = false; OpenApp(); };
            mainMenu.Add(appItem);

            var manageItem = new NativeItem("Gérer le gang", "Améliorations, armes, voitures, attaques : le menu complet du mod.");
            manageItem.Activated += (s, e) =>
            {
                mainMenu.Visible = false;
                MenuScript.instance.OpenGangMenu();
            };
            mainMenu.Add(manageItem);

            var zoneItem = new NativeItem("Quartier actuel", "Infos sur le quartier où tu te trouves, et prise de contrôle.");
            zoneItem.Activated += (s, e) =>
            {
                mainMenu.Visible = false;
                MenuScript.instance.OpenZoneMenu();
            };
            mainMenu.Add(zoneItem);

            bool mapShown = ZoneManager.instance.curBlipDisplay == ZoneManager.ZoneBlipDisplay.allZones;
            var mapToggle = new NativeCheckboxItem("Carte des territoires", "Affiche sur la carte et la mini-carte les carrés de chaque gang, dans sa couleur.", mapShown);
            mapToggle.CheckboxChanged += (s, e) =>
            {
                ZoneManager.instance.ChangeBlipDisplay(mapToggle.Checked ? ZoneManager.ZoneBlipDisplay.allZones : ZoneManager.ZoneBlipDisplay.none);
            };
            mainMenu.Add(mapToggle);

            var timerChoices = new[] { "2 min", "3 min", "5 min" };
            int[] timerValues = { 120, 180, 300 };
            var timerItem = new NativeListItem<string>("Délai pour défendre", "Temps pour rejoindre un quartier attaqué avant de le perdre.", timerChoices);
            timerItem.SelectedIndex = System.Math.Max(0, Array.IndexOf(timerValues, Data.defenseTimerSeconds));
            timerItem.ItemChanged += (s, e) =>
            {
                Data.defenseTimerSeconds = timerValues[timerItem.SelectedIndex];
                MarkDirty();
            };
            mainMenu.Add(timerItem);

            var refoundItem = new NativeItem("~r~Refonder le gang",
                "Recommence la campagne : nouveau nom, nouveau style, nouveau quartier. Tous les territoires sont redistribués.");
            refoundItem.Activated += (s, e) =>
            {
                mainMenu.Visible = false;
                wizName = pg.name;
                BuildWizard();
                wizardMenu.Visible = true;
            };
            mainMenu.Add(refoundItem);
        }

        private void SetGps(TurfZone zone)
        {
            World.WaypointPosition = zone.zoneBlipPosition;
            GTA.UI.Screen.ShowSubtitle("GPS : ~y~" + zone.zoneName);
        }

        private void GpsToClosestZoneOf(Gang gang)
        {
            List<TurfZone> zones = ZoneManager.instance.GetZonesControlledByGang(gang.name);
            if (zones.Count == 0)
            {
                GTA.UI.Screen.ShowSubtitle("Les " + gang.name + " n'ont aucun quartier.");
                return;
            }

            Vector3 pos = Game.Player.Character.Position;
            TurfZone best = zones[0];
            foreach (TurfZone z in zones)
            {
                if (z.zoneBlipPosition.DistanceTo2D(pos) < best.zoneBlipPosition.DistanceTo2D(pos)) best = z;
            }
            SetGps(best);
        }

        #endregion

        #region founding

        private void BackupGangFiles(string prefix = "backup_avant_empire_")
        {
            try
            {
                string dir = System.Windows.Forms.Application.StartupPath + "/gangModData/";
                string bkp = dir + prefix + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "/";
                Directory.CreateDirectory(bkp);
                foreach (string f in new[] { "GangData.xml", "TurfZoneData.xml", EmpireData.FILE_NAME + ".xml", EmpireMapConfig.FILE_NAME + ".xml" })
                {
                    if (File.Exists(dir + f)) File.Copy(dir + f, bkp + f, true);
                }
            }
            catch (Exception ex)
            {
                Logger.Log("FranklinEmpire: backup failed: " + ex, 1);
            }
        }

        private void FoundEmpire()
        {
            BackupGangFiles();

            // if Franklin takes the name of a story gang, his gang becomes that gang: it replaces the AI one and keeps its turf
            string gangName = wizName;
            LoreGangs.LoreGangDef takenOver = null;
            foreach (var def in LoreGangs.Gangs)
            {
                if (string.Equals(def.name, gangName, StringComparison.OrdinalIgnoreCase))
                {
                    takenOver = def;
                    gangName = def.name;
                }
            }

            var crew = LoreGangs.Crews[wizCrew];
            var color = (PotentialGangMember.MemberColor)wizColor;
            string startZoneName = LoreGangs.StartZones[wizZone].zoneName;

            Gang playerGang = GangManager.instance.PlayerGang;
            LoreGangs.ApplyCrewToPlayerGang(playerGang, gangName, crew, color);

            var aiGangs = new List<Gang>();
            foreach (var def in LoreGangs.Gangs)
            {
                if (def != takenOver) aiGangs.Add(LoreGangs.BuildGang(def));
            }
            GangManager.instance.ResetWorldForEmpire(aiGangs);

            // redistribute the turf
            List<TurfZone> zones = ZoneManager.instance.zoneData.zoneList;
            foreach (TurfZone z in zones)
            {
                z.ownerGangName = "none";
                z.ChangeValue(0);
            }

            // territories come from the central map (EmpireMap.xml)
            foreach (GangTerritory territory in HideoutManager.instance.Map.gangs)
            {
                bool isPlayers = takenOver != null && territory.name == takenOver.name;
                if (!isPlayers && GangManager.instance.GetGangByName(territory.name) == null) continue;

                foreach (ZoneClaim claim in territory.zones)
                {
                    if (claim.zoneName == startZoneName) continue;
                    foreach (TurfZone zone in EmpireGrid.CellsOfGameZone(claim.zoneName))
                    {
                        zone.ownerGangName = isPlayers ? playerGang.name : territory.name;
                        zone.ChangeValue(claim.startLevel);
                    }
                }
            }

            TurfZone startZone = null;
            foreach (TurfZone zone in EmpireGrid.CellsOfGameZone(startZoneName))
            {
                zone.ownerGangName = playerGang.name;
                zone.ChangeValue(2);
                if (startZone == null) startZone = zone;
            }

            ZoneManager.instance.ChangeBlipDisplay(ZoneManager.ZoneBlipDisplay.allZones);
            ZoneManager.instance.RefreshZoneBlips();
            ZoneManager.instance.SaveZoneData(false);
            GangManager.instance.SaveGangData(false);

            Data.setupDone = true;
            Data.gangName = playerGang.name;
            Data.startZone = startZoneName;
            Data.crewStyle = wizCrew;
            Data.crewColor = wizColor;
            Data.foundedOn = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            Data.AddJournal("Fondation des " + playerGang.name + " à " + startZoneName + ".");
            Data.mapVersion = EmpireMapConfig.TERRITORY_VERSION;
            Data.warVersion = EmpireWar.DATA_VERSION; // gangs were just built with their kits
            Data.discoveredHideouts.Clear(); // new campaign: enemy hideouts must be found again
            Data.Save();
            HideoutManager.instance.RefreshBlips();
            EmpireWar.ApplyWarOptions();

            if (startZone != null) World.WaypointPosition = startZone.zoneBlipPosition;

            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PROPERTY_PURCHASE", "HUD_AWARDS", false);
            GTA.UI.Screen.ShowSubtitle("Les ~g~" + playerGang.name + "~s~ sont nés. ~y~" + startZoneName + "~s~ est à toi.", 8000);
            Notification.Show(NotificationIcon.Lamar, "Lamar", "C'est parti",
                "Bienvenue chez les " + playerGang.name + ", boss. Les autres gangs vont pas aimer. " +
                "Appuie sur ~b~" + ModOptions.instance.openGangMenuKey + "~s~ pour gérer ton empire.");
        }

        /// <summary>
        /// moves an existing campaign to the current territory map without touching Franklin's zones, money or upgrades.
        /// AI gangs are re-deployed, missing story gangs are added, files are backed up first.
        /// </summary>
        private void MigrateMapIfNeeded()
        {
            if (!EmpireActive || Data.mapVersion >= EmpireMapConfig.TERRITORY_VERSION) return;

            BackupGangFiles("backup_avant_carte_v" + EmpireMapConfig.TERRITORY_VERSION + "_");

            EmpireMapConfig map = HideoutManager.instance.Map;
            Gang player = GangManager.instance.PlayerGang;
            var added = new List<string>();

            // 1. story gangs missing from this save
            foreach (GangTerritory territory in map.gangs)
            {
                if (string.Equals(territory.name, player.name, StringComparison.OrdinalIgnoreCase)) continue;
                if (GangManager.instance.GetGangByName(territory.name) != null) continue;
                var def = Array.Find(LoreGangs.Gangs, d => d.name == territory.name);
                if (def == null) continue;
                GangManager.instance.AddAIGang(LoreGangs.BuildGang(def));
                added.Add(territory.name);
            }

            // 2. re-deploy AI gangs; Franklin's zones are never touched
            foreach (TurfZone zone in ZoneManager.instance.zoneData.zoneList)
            {
                if (zone.ownerGangName == player.name) continue;

                string quartier = EmpireGrid.GameZoneOf(zone);
                GangTerritory planned = map.gangs.Find(t => t.zones.Exists(cl => cl.zoneName == quartier));
                bool plannedForAI = planned != null &&
                    !string.Equals(planned.name, player.name, StringComparison.OrdinalIgnoreCase) &&
                    GangManager.instance.GetGangByName(planned.name) != null;

                if (plannedForAI)
                {
                    if (zone.ownerGangName != planned.name)
                    {
                        zone.ownerGangName = planned.name;
                        zone.ChangeValue(planned.zones.Find(cl => cl.zoneName == quartier).startLevel);
                    }
                }
                else if (planned == null && zone.ownerGangName != "none")
                {
                    // AI gang outside its region: the zone becomes neutral (transition area)
                    zone.ownerGangName = "none";
                    zone.ChangeValue(0);
                }
            }

            ZoneManager.instance.RefreshZoneBlips();
            ZoneManager.instance.SaveZoneData(false);
            GangManager.instance.SaveGangData(false);

            Data.mapVersion = EmpireMapConfig.TERRITORY_VERSION;
            Data.AddJournal("Les gangs se sont redéployés du nord au sud de la carte." + (added.Count > 0 ? " Nouveaux venus : " + string.Join(", ", added) + "." : ""));
            Data.Save();

            QueueNotice(() => Notification.Show(NotificationIcon.Lamar, "Lamar", "La carte a changé",
                "Les gangs se sont redéployés sur tout l'État. Leurs planques sont cachées : il va falloir les repérer sur le terrain."));
        }

        #endregion
    }
}
