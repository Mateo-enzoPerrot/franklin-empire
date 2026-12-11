using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — persistent campaign state, saved in gangModData/EmpireData.xml.
    /// Kept separate from the original Gang and Turf files so those stay compatible.
    /// </summary>
    public class EmpireData
    {
        public const string FILE_NAME = "EmpireData";

        /// <summary>version of this file format, for later migrations</summary>
        public int dataVersion = 1;

        /// <summary>true once Franklin has founded his gang with the start wizard</summary>
        public bool setupDone = false;

        public string gangName = "";
        public string startZone = "";
        public int crewStyle = 0;
        public int crewColor = 0;
        public string foundedOn = "";

        /// <summary>turf income earned while playing Michael or Trevor, paid to Franklin later</summary>
        public int pendingIncome = 0;

        /// <summary>how long (seconds) Franklin has to reach an attacked zone before it is lost</summary>
        public int defenseTimerSeconds = 180;

        // simple stats, shown in the menu and used by later phases (story / reputation)
        public int zonesDefended = 0;
        public int zonesLostToAbandon = 0;
        public int zonesLostInFight = 0;
        public int zonesConquered = 0;

        public List<string> journal = new List<string>();

        /// <summary>version of the territory map this save was migrated to (0 = phase 1 layout)</summary>
        public int mapVersion = 0;

        /// <summary>version of the war rules applied to this save (weapons kits, vehicles)</summary>
        public int warVersion = 0;

        /// <summary>1 once the quartiers were converted into square territories</summary>
        public int gridVersion = 0;

        /// <summary>real headcount of every gang (men killed in battle are gone until recruited again)</summary>
        public List<GangManpower> manpower = new List<GangManpower>();

        /// <summary>latest news from the street (gang events), shown in the app</summary>
        public List<string> rumours = new List<string>();

        /// <summary>drug-selling operations in progress (Franklin's dealers and rivals' dealers on his turf)</summary>
        public List<DealerOp> dealerOps = new List<DealerOp>();

        /// <summary>current owner of each countryside lab (when it changed from the starting owner)</summary>
        public List<LabOwner> labOwners = new List<LabOwner>();

        /// <summary>raids done through Lamar's missions</summary>
        public int missionsDone = 0;

        /// <summary>dirty money (loot, drugs, missions): must be laundered before it can be spent</summary>
        public int dirtyMoney = 0;
        public int launderQueue = 0;
        public double launderProgress = 0;
        public long launderLastTicks = 0;

        /// <summary>ids (see EmpireMap.xml) of the enemy hideouts Franklin has discovered. Never cleared except when refounding the gang.</summary>
        public List<string> discoveredHideouts = new List<string>();

        /// <summary>the Empire bag: drugs, goods, valuables, keys, spare vests and med kits</summary>
        public List<ItemStack> inventory = new List<ItemStack>();

        /// <summary>contents of every hideout that has been visited at least once</summary>
        public List<HideoutState> hideoutStates = new List<HideoutState>();

        /// <summary>storage and upgrades of Franklin's own hideouts</summary>
        public List<PlayerHideoutState> playerHideouts = new List<PlayerHideoutState>();

        public HideoutState GetHideoutState(string id)
        {
            return hideoutStates.Find(s => s.id == id);
        }

        public PlayerHideoutState GetPlayerHideout(string id)
        {
            PlayerHideoutState s = playerHideouts.Find(p => p.id == id);
            if (s == null)
            {
                s = new PlayerHideoutState { id = id };
                playerHideouts.Add(s);
            }
            return s;
        }

        #region bag

        public int CountInBag(string itemId)
        {
            int n = 0;
            foreach (ItemStack s in inventory) if (s.itemId == itemId) n += s.qty;
            return n;
        }

        public void AddToBag(ItemStack stack)
        {
            ItemStack existing = inventory.Find(s => s.itemId == stack.itemId && s.keyFor == stack.keyFor && s.weaponHash == stack.weaponHash);
            if (existing != null) existing.qty += stack.qty;
            else inventory.Add(stack.Clone());
        }

        /// <summary>removes up to qty; returns how many were actually removed</summary>
        public int TakeFromBag(string itemId, int qty, string keyFor = "")
        {
            int removed = 0;
            for (int i = inventory.Count - 1; i >= 0 && removed < qty; i--)
            {
                ItemStack s = inventory[i];
                if (s.itemId != itemId || (keyFor != "" && s.keyFor != keyFor)) continue;
                int take = System.Math.Min(s.qty, qty - removed);
                s.qty -= take;
                removed += take;
                if (s.qty <= 0) inventory.RemoveAt(i);
            }
            return removed;
        }

        #endregion

        public void AddJournal(string entry)
        {
            journal.Add(entry);
            if (journal.Count > 30) journal.RemoveAt(0);
        }

        public static EmpireData Load()
        {
            return PersistenceHandler.LoadFromFile<EmpireData>(FILE_NAME) ?? new EmpireData();
        }

        /// <summary>
        /// atomic save: written to a temp file first, then swapped in, so a crash mid-save can never leave a half-written
        /// file (which could lose items or let a looted hideout refill)
        /// </summary>
        public void Save()
        {
            try
            {
                string dir = System.Windows.Forms.Application.StartupPath + "/gangModData/";
                string path = dir + FILE_NAME + ".xml";
                string tmp = path + ".tmp";
                var serializer = new XmlSerializer(typeof(EmpireData));
                using (var writer = new StreamWriter(tmp))
                {
                    serializer.Serialize(writer, this);
                }
                if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
                else File.Move(tmp, path);
            }
            catch (Exception e)
            {
                Logger.Log("FranklinEmpire: EmpireData save failed, falling back: " + e, 1);
                PersistenceHandler.SaveToFile(this, FILE_NAME, false);
            }
        }
    }
}

namespace GTA.GangAndTurfMod
{
    public enum ContainerType
    {
        armoire,
        coffre,
        table,
        cartons,
        sacs,
        casier,
        bureau,
        reserve,
        coffreFort,
        cache,
    }

    public class ContainerState
    {
        public int index;
        public ContainerType type;
        /// <summary>hidden caches only show up once every visible container has been searched</summary>
        public bool hidden;
        /// <summary>safes need the key found in the same hideout, or to be forced (noisy)</summary>
        public bool locked;
        public bool rare;
        /// <summary>true once Franklin searched it: its items are laid out and can be picked up one by one</summary>
        public bool searched;
        public List<ItemStack> items = new List<ItemStack>();
        /// <summary>UTC ticks after which an empty container may be refilled (only when the player enters)</summary>
        public long restockAtTicks;
    }

    public class HideoutState
    {
        public string id;
        public List<ContainerState> containers = new List<ContainerState>();
        /// <summary>UTC ticks until which the hideout stays empty of guards (after the player cleared it)</summary>
        public long guardsBackAtTicks;
        public int timesLooted;
    }

    public class PlayerHideoutState
    {
        public string id;
        public int storageLevel = 1;
        public int securityLevel = 1;
        public int equipmentLevel = 1;
        public List<ItemStack> items = new List<ItemStack>();
        public List<StoredWeapon> weapons = new List<StoredWeapon>();
        public long nextFreeVestTicks;
        public long nextFreeAmmoTicks;

        // drug lab (empty labDrug = no lab)
        public string labDrug = "";
        public int labLevel = 0;
        public int labStock = 0;
        public double labProgress = 0;
        public long labLastTicks = 0;
        /// <summary>UTC ticks of the lab's last delivery to a hideout</summary>
        public long labDeliveryTicks = 0;
    }
}