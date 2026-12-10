using System;
using System.Collections.Generic;
using System.Drawing;
using GTA;
using GTA.Native;
using GTA.UI;
using LemonUI.Menus;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — the Empire menus shown on a device instead of the flat menu at the top of the screen:
    /// a phone in Franklin's hand (anywhere), or the screen of the desk in his hideouts.
    /// The LemonUI menus keep doing all the work (items, navigation, actions); they are only drawn off-screen,
    /// and this class draws what they hold on the device.
    /// </summary>
    public static class EmpireScreen
    {
        public enum Device { phone, desk }

        /// <summary>the device the next menu opens on (the hideout desk sets it; it goes back to the phone when everything closes)</summary>
        public static Device Mode = Device.phone;

        private static readonly List<NativeMenu> menus = new List<NativeMenu>();
        private static bool wasOpen;
        private static Device openedOn;

        // colours
        private static readonly Color Bezel = Color.FromArgb(245, 12, 12, 14);
        private static readonly Color ScreenBg = Color.FromArgb(240, 18, 20, 24);
        private static readonly Color Accent = Color.FromArgb(255, 46, 160, 67);      // Families green
        private static readonly Color AccentDim = Color.FromArgb(255, 30, 92, 44);
        private static readonly Color Row = Color.FromArgb(255, 28, 31, 37);
        private static readonly Color Text = Color.FromArgb(255, 235, 238, 242);
        private static readonly Color Muted = Color.FromArgb(255, 140, 148, 160);

        /// <summary>every Empire menu goes through here: it keeps working but is drawn out of sight</summary>
        public static void Register(NativeMenu menu)
        {
            menu.Offset = new PointF(-5000f, -5000f);
            menus.Add(menu);
        }

        /// <summary>called every frame after the menu pool was processed</summary>
        public static void Draw()
        {
            NativeMenu open = menus.Find(m => m.Visible);
            Ped p = Game.Player.Character;

            if (open == null)
            {
                if (wasOpen) StopDeviceAnim(p);
                wasOpen = false;
                Mode = Device.phone;
                return;
            }
            if (!wasOpen)
            {
                openedOn = Mode;
                StartDeviceAnim(p, openedOn);
                wasOpen = true;
            }

            if (openedOn == Device.desk) DrawDevice(open, new RectangleF(250f, 105f, 780f, 500f), 30f, "Ordinateur de la planque", true);
            else DrawDevice(open, new RectangleF(935f, 175f, 285f, 500f), 32f, "iFruit", false);
        }

        private static void DrawDevice(NativeMenu menu, RectangleF r, float rowH, string deviceName, bool wide)
        {
            // body, then the screen inside it
            Box(r.X, r.Y, r.Width, r.Height, Bezel);
            float inset = wide ? 14f : 10f;
            RectangleF s = new RectangleF(r.X + inset, r.Y + inset + (wide ? 0f : 8f), r.Width - inset * 2, r.Height - inset * 2 - (wide ? 0f : 16f));
            Box(s.X, s.Y, s.Width, s.Height, ScreenBg);
            if (!wide) Box(r.X + r.Width / 2 - 25f, r.Y + 6f, 50f, 5f, Color.FromArgb(255, 40, 40, 44)); // speaker slot

            // status bar: time of day and device
            TimeSpan t = World.CurrentTimeOfDay;
            Label(s.X + 8f, s.Y + 2f, 0.28f, string.Format("{0:00}:{1:00}", t.Hours, t.Minutes), Muted, Alignment.Left);
            Label(s.X + s.Width - 8f, s.Y + 2f, 0.28f, deviceName, Muted, Alignment.Right);

            // app header: the Empire, then the page
            float y = s.Y + 22f;
            Box(s.X, y, s.Width, 46f, Accent);
            Label(s.X + 10f, y + 2f, 0.32f, "L'EMPIRE", Color.FromArgb(220, 255, 255, 255), Alignment.Left);
            Label(s.X + 10f, y + 18f, wide ? 0.5f : 0.42f, menu.Name ?? "", Color.White, Alignment.Left);
            y += 52f;

            // description area at the bottom, hint line under it
            float footerH = 18f, descH = wide ? 62f : 74f;
            float listBottom = s.Y + s.Height - footerH - descH - 4f;

            var items = menu.Items;
            int count = items.Count;
            int sel = menu.SelectedIndex;
            int fit = System.Math.Max(1, (int)((listBottom - y) / (rowH + 2f)));
            int first = 0;
            if (count > fit) first = System.Math.Min(System.Math.Max(0, sel - fit / 2), count - fit);

            if (count == 0) Label(s.X + 10f, y + 6f, 0.36f, "Rien ici pour l'instant.", Muted, Alignment.Left);
            for (int i = first; i < count && i < first + fit; i++)
            {
                NativeItem it = items[i];
                bool selected = i == sel;
                Box(s.X + 6f, y, s.Width - 12f, rowH, selected ? AccentDim : Row);
                if (selected) Box(s.X + 6f, y, 4f, rowH, Accent);
                Color c = it.Enabled ? Text : Muted;
                float ty = y + rowH / 2f - (wide ? 11f : 10f);
                Label(s.X + 16f, ty, wide ? 0.38f : 0.34f, Short(Clean(it.Title), wide ? 60 : 26), c, Alignment.Left);
                string right = RightText(it);
                if (right.Length > 0) Label(s.X + s.Width - 14f, ty, wide ? 0.36f : 0.32f, Short(Clean(right), wide ? 30 : 12), selected ? Text : Muted, Alignment.Right);
                y += rowH + 2f;
            }
            if (count > fit) Label(s.X + s.Width - 10f, listBottom - 2f, 0.26f, (sel + 1) + " / " + count, Muted, Alignment.Right);

            // description of the selected line
            if (sel >= 0 && sel < count)
            {
                string d = Clean(items[sel].Description);
                if (d.Length > 0)
                {
                    float dy = s.Y + s.Height - footerH - descH;
                    Box(s.X + 6f, dy, s.Width - 12f, descH - 2f, Color.FromArgb(255, 24, 26, 31));
                    Label(s.X + 12f, dy + 4f, 0.3f, d, Muted, Alignment.Left, s.Width - 24f);
                }
            }
            Label(s.X + s.Width / 2f, s.Y + s.Height - footerH + 1f, 0.26f, "Haut/Bas choisir  ·  Entrée valider  ·  Retour", Muted, Alignment.Center);
        }

        /// <summary>what LemonUI shows on the right of a line: its value, a checkbox, a list choice or a sub-page arrow</summary>
        private static string RightText(NativeItem it)
        {
            if (it is NativeCheckboxItem) return ((NativeCheckboxItem)it).Checked ? "Oui" : "Non";
            if (it is NativeSubmenuItem) return ">";
            var prop = it.GetType().GetProperty("SelectedItem");
            if (prop != null)
            {
                object v = prop.GetValue(it, null);
                return v != null ? "< " + v + " >" : "";
            }
            return it.AltTitle ?? "";
        }

        /// <summary>LemonUI texts may carry GTA colour codes (~g~, ~s~...): the device draws plain text</summary>
        private static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '~')
                {
                    int j = s.IndexOf('~', i + 1);
                    if (j > i && j - i <= 12) { i = j; continue; }
                }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        private static string Short(string s, int max)
        {
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }

        private static void Box(float x, float y, float w, float h, Color c)
        {
            new ContainerElement(new PointF(x, y), new SizeF(w, h), c).Draw();
        }

        private static void Label(float x, float y, float scale, string text, Color c, Alignment a, float wrap = 0f)
        {
            var e = new TextElement(text, new PointF(x, y), scale, c, GTA.UI.Font.ChaletLondon, a, false, false);
            if (wrap > 0f) e.WrapWidth = wrap;
            e.Draw();
        }

        #region Franklin using the device

        private static void StartDeviceAnim(Ped p, Device d)
        {
            if (p == null || !p.Exists() || p.IsInVehicle() || p.IsDead) return;
            if (d == Device.phone)
            {
                Function.Call(Hash.TASK_USE_MOBILE_PHONE, p.Handle, true, 0);
            }
            else
            {
                // at the desk: typing on the machine of the hideout (no object added)
                p.Task.ClearAll();
                Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p.Handle, "PROP_HUMAN_ATM", 0, true);
            }
        }

        private static void StopDeviceAnim(Ped p)
        {
            if (p == null || !p.Exists() || p.IsDead) return;
            if (openedOn == Device.phone) Function.Call(Hash.TASK_USE_MOBILE_PHONE, p.Handle, false, 0);
            else p.Task.ClearAll();
        }

        #endregion
    }
}
