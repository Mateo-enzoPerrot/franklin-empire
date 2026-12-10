using GTA;
using iFruitAddon2;
using System;
using System.IO;
using System.Windows.Forms;

namespace FranklinEmpirePhone
{
    /// <summary>
    /// Adds the "Empire" contact to Franklin's phone. Calling it closes the phone and asks the main mod
    /// (FranklinEmpire.dll, SHVDN v3) to open its app. The two mods use different SHVDN versions, so they talk through
    /// two simple channels: a value stored in the shared AppDomain, and a small flag file in gangModData as a fallback.
    /// </summary>
    public class EmpirePhone : Script
    {
        public const string REQUEST_KEY = "FranklinEmpire.OpenApp";
        private static string FlagFile { get { return Path.Combine(Application.StartupPath, "gangModData", "phone_open_app.flag"); } }

        private readonly CustomiFruit ifruit;
        private readonly iFruitContact contact;

        public EmpirePhone()
        {
            ifruit = new CustomiFruit();
            contact = new iFruitContact("Empire");
            contact.Answered += OnAnswered;
            contact.DialTimeout = 1200;
            contact.Active = true;
            contact.Icon = ContactIcon.Lamar;
            ifruit.Contacts.Add(contact);

            Tick += (s, e) => ifruit.Update();
        }

        private void OnAnswered(iFruitContact c)
        {
            ifruit.Close(1200);
            long now = DateTime.UtcNow.Ticks;
            AppDomain.CurrentDomain.SetData(REQUEST_KEY, now);
            try
            {
                File.WriteAllText(FlagFile, now.ToString());
            }
            catch
            {
                // the AppDomain channel is enough if the file can't be written
            }
        }
    }
}
