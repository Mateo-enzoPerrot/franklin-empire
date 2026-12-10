using GTA.UI;
using System;
using System.Threading;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — one part of the mod run every frame by EmpireCore. If it fails, the error goes to
    /// GangAndTurfMod.log, the module rests for a moment, and the rest of the Empire keeps running.
    /// </summary>
    public class EmpireModule
    {
        private const int PAUSE_MS = 2000;
        /// <summary>the same error is not written again before this delay</summary>
        private const int REPEAT_LOG_MS = 60000;

        private readonly string name;
        private readonly Action<int> tick;
        private int pausedUntil;
        private string lastError;
        private int lastLogTime;
        private bool notified;

        public EmpireModule(string name, Action<int> tick)
        {
            this.name = name;
            this.tick = tick;
        }

        public void Tick(int now)
        {
            if (now < pausedUntil) return;
            try
            {
                tick(now);
            }
            catch (Exception ex) when (!(ex is ThreadAbortException)) // thrown when the script itself is being stopped
            {
                pausedUntil = now + PAUSE_MS;
                Report(ex, now);
            }
        }

        private void Report(Exception ex, int now)
        {
            string error = ex.ToString();
            if (error == lastError && now - lastLogTime < REPEAT_LOG_MS) return;
            lastError = error;
            lastLogTime = now;
            try
            {
                Logger.Log("FranklinEmpire: module \"" + name + "\" failed: " + error, 1);
                if (notified) return;
                notified = true;
                Notification.Show("~r~Erreur du mod~s~ (" + name + "). Le reste continue. Détails dans GangAndTurfMod.log.");
            }
            catch (Exception e) when (!(e is ThreadAbortException))
            {
                // reporting must never stop the mod
            }
        }
    }
}
