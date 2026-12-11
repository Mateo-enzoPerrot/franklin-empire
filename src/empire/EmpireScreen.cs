using System;
using System.Collections.Generic;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using LemonUI.Menus;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — the Empire menus shown on a device, iPad / iPhone style:
    /// the tablet of the place (hideout or lab) that Franklin holds in his hands, or the Empire app of his phone.
    /// The first page of each device is a home screen of app tiles; the other pages are rounded lists.
    /// The LemonUI menus keep doing all the work (items, navigation, actions); they are drawn out of sight
    /// and this class draws what they hold on the device.
    /// </summary>
    public static class EmpireScreen
    {
        public enum Device { phone, desk }
        public enum Theme { phone, hideout, lab }

        private class Home { public string title, subtitle, info; public Theme theme; }

        /// <summary>the device the next menu opens on (the place's desk sets it; it goes back to the phone when everything closes)</summary>
        public static Device Mode = Device.phone;

        private static readonly List<NativeMenu> menus = new List<NativeMenu>();
        private static readonly Dictionary<NativeMenu, Home> homes = new Dictionary<NativeMenu, Home>();
        private static bool wasOpen;
        private static Device openedOn;
        private static Theme theme = Theme.phone;
        private static Prop tablet;

        // iOS-like palette
        private static readonly Color Frame = Color.FromArgb(255, 28, 28, 30);
        private static readonly Color Bg = Color.FromArgb(255, 242, 242, 247);
        private static readonly Color Card = Color.FromArgb(255, 255, 255, 255);
        private static readonly Color Ink = Color.FromArgb(255, 18, 18, 20);
        private static readonly Color Grey = Color.FromArgb(255, 132, 132, 140);
        private static readonly Color Sep = Color.FromArgb(255, 222, 222, 228);
        private static readonly Color Blue = Color.FromArgb(255, 10, 132, 255);

        private static Color Accent(Theme t)
        {
            switch (t)
            {
                case Theme.hideout: return Color.FromArgb(255, 48, 176, 92);   // gang green
                case Theme.lab: return Color.FromArgb(255, 255, 149, 0);       // lab orange
                default: return Blue;
            }
        }

        /// <summary>every Empire menu goes through here: it keeps working but is drawn out of sight</summary>
        public static void Register(NativeMenu menu)
        {
            menu.Offset = new PointF(-5000f, -5000f);
            menus.Add(menu);
        }

        /// <summary>marks a menu as the home screen of a device (shown as app tiles), with what the header says</summary>
        public static void SetHome(NativeMenu menu, string title, string subtitle, string info, Theme t)
        {
            homes[menu] = new Home { title = title, subtitle = subtitle, info = info, theme = t };
        }

        /// <summary>home screens are a grid: up/down jump a row (LemonUI itself only steps one line), left/right step one tile</summary>
        private static int pendingJump, jumpFrom;
        private static NativeMenu jumpMenu;

        /// <summary>called every frame before the menu pool is processed</summary>
        public static void BeforeMenus()
        {
            pendingJump = 0;
            jumpMenu = menus.Find(m => m.Visible && homes.ContainsKey(m));
            if (jumpMenu == null) return;
            jumpFrom = jumpMenu.SelectedIndex;
            int cols = Columns(openedOn);
            if (Pressed(Control.FrontendUp)) pendingJump = -cols;
            else if (Pressed(Control.FrontendDown)) pendingJump = cols;
            else if (Pressed(Control.FrontendLeft)) pendingJump = -1;
            else if (Pressed(Control.FrontendRight)) pendingJump = 1;
        }

        private static bool Pressed(Control c)
        {
            return Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 2, (int)c) || Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 2, (int)c);
        }

        private static int Columns(Device d) { return d == Device.desk ? 4 : 3; }

        /// <summary>called every frame after the menu pool was processed</summary>
        public static void Draw()
        {
            NativeMenu open = menus.Find(m => m.Visible);
            Ped p = Game.Player.Character;

            if (open == null && !EmpireMapApp.Active)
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

            if (open == null)
            {
                // the map app (sell / attack) runs on the same device
                RectangleF ms = openedOn == Device.desk ? TabletScreen : PhoneScreen;
                EmpireMapApp.Draw(ms, openedOn == Device.desk);
                DrawFrame(openedOn);
                if (openedOn == Device.desk && p.Exists() && !Function.Call<bool>(Hash.IS_ENTITY_PLAYING_ANIM, p.Handle, TabletDict, TabletAnim, 3)) PlayTabletAnim(p);
                return;
            }

            // grid navigation on home screens (applied over LemonUI's own one-line step)
            if (pendingJump != 0 && jumpMenu == open && open.Items.Count > 0)
            {
                int next = jumpFrom + pendingJump;
                if (next < 0) next = 0;
                if (next > open.Items.Count - 1) next = open.Items.Count - 1;
                if (next != open.SelectedIndex) open.SelectedIndex = next;
            }

            Home home;
            if (homes.TryGetValue(open, out home)) theme = home.theme;
            if (openedOn == Device.desk) DrawTablet(open, home);
            else DrawPhone(open, home);

            // keep the device in hand while a page is open (the animation could have been interrupted)
            if (openedOn == Device.desk && p.Exists() && !Function.Call<bool>(Hash.IS_ENTITY_PLAYING_ANIM, p.Handle, TabletDict, TabletAnim, 3)) PlayTabletAnim(p);
        }

        #region devices

        private static readonly RectangleF TabletBody = new RectangleF(300f, 95f, 680f, 520f);
        private static readonly RectangleF TabletScreen = new RectangleF(316f, 111f, 648f, 488f);
        private static readonly RectangleF PhoneBody = new RectangleF(950f, 150f, 270f, 540f);
        private static readonly RectangleF PhoneScreen = new RectangleF(960f, 160f, 250f, 520f);

        private static void DrawTablet(NativeMenu menu, Home home)
        {
            // an iPad held in landscape: the screen first, then the device's frame drawn over it (it rounds the screen's corners)
            DrawScreenBackground(TabletScreen, home, true);
            DrawScreen(menu, home, TabletScreen, true);
            DrawFrame(Device.desk);
        }

        private static void DrawPhone(NativeMenu menu, Home home)
        {
            DrawScreenBackground(PhoneScreen, home, false);
            DrawScreen(menu, home, PhoneScreen, false);
            DrawFrame(Device.phone);
        }

        private static void DrawScreenBackground(RectangleF s, Home home, bool wide)
        {
            if (home != null)
            {
                string wall = !wide ? "wall_phone" : home.theme == Theme.lab ? "wall_lab" : "wall_hideout";
                if (UiSprite(wall, s.X, s.Y, s.Width, s.Height)) return;
                Box(s.X, s.Y, s.Width, s.Height, Color.FromArgb(255, 16, 22, 40));
                return;
            }
            Box(s.X, s.Y, s.Width, s.Height, Bg);
        }

        private static void DrawFrame(Device d)
        {
            if (d == Device.desk)
            {
                if (!UiSprite("tablet_frame", TabletBody.X, TabletBody.Y, TabletBody.Width, TabletBody.Height))
                    Round(TabletBody.X, TabletBody.Y, TabletBody.Width, 16f, 8f, Frame);
            }
            else if (!UiSprite("phone_frame", PhoneBody.X, PhoneBody.Y, PhoneBody.Width, PhoneBody.Height))
                Round(PhoneBody.X, PhoneBody.Y, PhoneBody.Width, 10f, 5f, Frame);
        }

        private static readonly string UiDir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "scripts", "FranklinEmpire", "ui");
        private static readonly Dictionary<string, CustomSprite> uiSprites = new Dictionary<string, CustomSprite>();

        /// <summary>a picture of the device (frame, wallpaper) from scripts\FranklinEmpire\ui; false if the file is missing</summary>
        private static bool UiSprite(string name, float x, float y, float w, float h)
        {
            CustomSprite sp;
            if (!uiSprites.TryGetValue(name, out sp))
            {
                string file = System.IO.Path.Combine(UiDir, name + ".png");
                sp = System.IO.File.Exists(file) ? new CustomSprite(file, new SizeF(w, h), new PointF(x, y)) : null;
                uiSprites[name] = sp;
            }
            if (sp == null) return false;
            sp.Size = new SizeF(w, h);
            sp.Position = new PointF(x, y);
            sp.Draw();
            return true;
        }

        private static void DrawScreen(NativeMenu menu, Home home, RectangleF s, bool wide)
        {
            // status bar
            TimeSpan t = World.CurrentTimeOfDay;
            float top = s.Y + (wide ? 6f : 12f);
            Color bar = home != null ? Color.White : Ink;
            Label(s.X + (wide ? 18f : 26f), top, 0.3f, string.Format("{0:00}:{1:00}", t.Hours, t.Minutes), bar, Alignment.Left);
            Label(s.X + s.Width - (wide ? 18f : 26f), top, 0.3f, "5G  100 %", bar, Alignment.Right);
            float y = s.Y + (wide ? 30f : 40f);

            if (home != null) DrawHome(menu, home, s, y, wide);
            else DrawList(menu, s, y, wide);

            // home indicator
            Round(s.X + s.Width / 2f - 50f, s.Y + s.Height - 10f, 100f, 4f, 2f, home != null ? Color.FromArgb(220, 255, 255, 255) : Color.FromArgb(255, 40, 40, 44));
        }

        private static void DrawHome(NativeMenu menu, Home home, RectangleF s, float y, bool wide)
        {
            float pad = wide ? 26f : 16f;
            Color accent = Accent(home.theme);
            Label(s.X + pad, y, wide ? 0.62f : 0.52f, Clean(home.title), Color.White, Alignment.Left);
            y += wide ? 32f : 28f;
            Label(s.X + pad, y, 0.3f, Clean(home.subtitle), accent, Alignment.Left);
            y += 20f;
            if (!string.IsNullOrEmpty(home.info))
            {
                Label(s.X + pad, y, 0.28f, Clean(home.info), Color.FromArgb(220, 225, 230, 240), Alignment.Left, s.Width - pad * 2);
                y += wide ? 22f : 34f;
            }
            y += 8f;

            int cols = Columns(openedOn);
            float cell = (s.Width - pad * 2) / cols;
            float icon = wide ? 64f : 54f;
            float rowH = icon + (wide ? 44f : 42f);
            var items = menu.Items;
            int sel = menu.SelectedIndex;
            float bottom = s.Y + s.Height - (wide ? 70f : 80f);
            int rowsFit = System.Math.Max(1, (int)((bottom - y) / rowH));
            int selRow = sel / cols;
            int firstRow = System.Math.Max(0, selRow - rowsFit + 1);

            for (int i = firstRow * cols; i < items.Count && i < (firstRow + rowsFit) * cols; i++)
            {
                int r = i / cols - firstRow, c = i % cols;
                float cx = s.X + pad + cell * c + cell / 2f;
                float iy = y + r * rowH;
                NativeItem it = items[i];
                bool selected = i == sel;
                if (selected) Round(cx - icon / 2f - 5f, iy - 5f, icon + 10f, icon + 10f, 18f, Color.FromArgb(110, 255, 255, 255));
                Color tile = it.Enabled ? TileColor(it.Title, accent) : Color.FromArgb(255, 190, 190, 196);
                Round(cx - icon / 2f, iy, icon, icon, 15f, tile);
                if (!DrawIcon(it.Title, cx, iy + icon / 2f, icon * 0.58f))
                    Label(cx, iy + icon / 2f - 14f, wide ? 0.5f : 0.45f, Glyph(it.Title), Color.White, Alignment.Center);
                Label(cx, iy + icon + 4f, wide ? 0.3f : 0.27f, Short(Clean(it.Title), wide ? 18 : 12), Color.White, Alignment.Center);
                string right = RightText(it);
                if (right.Length > 0 && right != ">") Label(cx, iy + icon + 20f, 0.24f, Short(Clean(right), wide ? 20 : 13), Color.FromArgb(200, 225, 230, 240), Alignment.Center);
            }

            DrawDescription(menu, s, wide);
        }

        private static void DrawList(NativeMenu menu, RectangleF s, float y, bool wide)
        {
            float pad = wide ? 22f : 12f;
            Color accent = Accent(theme);
            Label(s.X + pad, y, 0.3f, "‹ Retour", accent, Alignment.Left);
            y += 20f;
            Label(s.X + pad, y, wide ? 0.55f : 0.48f, Short(Clean(menu.Name), wide ? 34 : 18), Ink, Alignment.Left);
            y += wide ? 34f : 30f;

            float rowH = wide ? 34f : 36f;
            float bottom = s.Y + s.Height - (wide ? 70f : 84f);
            var items = menu.Items;
            int count = items.Count, sel = menu.SelectedIndex;
            int fit = System.Math.Max(1, (int)((bottom - y) / rowH));
            int first = count > fit ? System.Math.Min(System.Math.Max(0, sel - fit / 2), count - fit) : 0;
            int shown = System.Math.Min(fit, count - first);

            // one rounded card holding the rows, iOS settings style
            if (shown > 0) Round(s.X + pad, y, s.Width - pad * 2, rowH * shown, 12f, Card);
            else Label(s.X + pad, y + 6f, 0.34f, "Rien ici pour l'instant.", Grey, Alignment.Left);
            for (int k = 0; k < shown; k++)
            {
                int i = first + k;
                NativeItem it = items[i];
                float ry = y + k * rowH;
                bool selected = i == sel;
                if (selected) Round(s.X + pad + 3f, ry + 3f, s.Width - pad * 2 - 6f, rowH - 6f, 9f, Color.FromArgb(40, accent.R, accent.G, accent.B));
                if (k > 0) Box(s.X + pad + 14f, ry, s.Width - pad * 2 - 14f, 1f, Sep);
                Color c = it.Enabled ? Ink : Grey;
                float ty = ry + rowH / 2f - 11f;
                Label(s.X + pad + 14f, ty, wide ? 0.36f : 0.32f, Short(Clean(it.Title), wide ? 44 : 20), c, Alignment.Left);
                string right = RightText(it);
                if (right.Length > 0) Label(s.X + s.Width - pad - 14f, ty, wide ? 0.34f : 0.3f, Short(Clean(right), wide ? 24 : 11), right == ">" ? Grey : (selected ? accent : Grey), Alignment.Right);
            }
            if (count > fit) Label(s.X + s.Width - pad, bottom + 2f, 0.24f, (sel + 1) + " / " + count, Grey, Alignment.Right);

            DrawDescription(menu, s, wide);
        }

        private static void DrawDescription(NativeMenu menu, RectangleF s, bool wide)
        {
            int sel = menu.SelectedIndex;
            if (sel < 0 || sel >= menu.Items.Count) return;
            string d = Clean(menu.Items[sel].Description);
            if (d.Length == 0) return;
            float h = wide ? 50f : 64f;
            float y = s.Y + s.Height - h - 16f;
            float pad = wide ? 22f : 12f;
            Round(s.X + pad, y, s.Width - pad * 2, h, 12f, Card);
            Label(s.X + pad + 12f, y + 6f, 0.27f, d, Grey, Alignment.Left, s.Width - pad * 2 - 24f);
        }

        #endregion

        #region tiles

        /// <summary>a colour per kind of app, like the icons of a home screen</summary>
        private static Color TileColor(string title, Color fallback)
        {
            string k = (Clean(title) ?? "").ToLowerInvariant();
            if (k.Contains("stock") || k.Contains("sac")) return Color.FromArgb(255, 162, 132, 94);
            if (k.Contains("arme") || k.Contains("armur")) return Color.FromArgb(255, 72, 72, 78);
            if (k.Contains("équip") || k.Contains("renfort")) return Color.FromArgb(255, 88, 86, 214);
            if (k.Contains("amélior") || k.Contains("réglage")) return Color.FromArgb(255, 142, 142, 147);
            if (k.Contains("blanch") || k.Contains("écouler") || k.Contains("dealer")) return Color.FromArgb(255, 52, 199, 89);
            if (k.Contains("récolt") || k.Contains("labo") || k.Contains("production")) return Color.FromArgb(255, 255, 149, 0);
            if (k.Contains("territ") || k.Contains("planque")) return Color.FromArgb(255, 48, 176, 92);
            if (k.Contains("rivau") || k.Contains("mission")) return Color.FromArgb(255, 255, 59, 48);
            if (k.Contains("journal") || k.Contains("rue")) return Color.FromArgb(255, 255, 204, 0);
            if (k.Contains("garage")) return Color.FromArgb(255, 0, 122, 255);
            if (k.Contains("équipe") || k.Contains("gang")) return Color.FromArgb(255, 90, 200, 250);
            return fallback;
        }

        /// <summary>
        /// white icons drawn on the tiles: Google Material Icons (Apache 2.0, the set used by open-source FiveM phones),
        /// shipped as PNG files in scripts\FranklinEmpire\icons
        /// </summary>
        private static readonly string IconDir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "scripts", "FranklinEmpire", "icons");
        private static readonly Dictionary<string, CustomSprite> sprites = new Dictionary<string, CustomSprite>();
        private static readonly Dictionary<string, string> IconByTitle = new Dictionary<string, string>
        {
            { "stock", "stock" }, { "déposer le sac", "deposer" }, { "armurerie", "armurerie" }, { "équipement", "equipement" },
            { "améliorations", "ameliorations" }, { "vendre", "vendre" }, { "blanchir", "blanchir" }, { "écouler", "ecouler" },
            { "équipe", "equipe" }, { "récolter", "recolter" }, { "production", "production" }, { "livraisons", "livraisons" },
            { "ancien labo", "ancien" }, { "mon gang", "gang" }, { "territoires", "territoires" }, { "rivaux", "rivaux" },
            { "planques", "planques" }, { "labos", "labos" }, { "missions", "missions" }, { "dealers", "dealers" },
            { "renforts", "renforts" }, { "garage", "garage" }, { "sac", "sac" }, { "la rue", "rue" }, { "journal", "journal" },
            { "réglages", "reglages" }, { "attaquer", "attaquer" },
        };

        private static bool DrawIcon(string title, float cx, float cy, float size)
        {
            string key;
            if (!IconByTitle.TryGetValue(Clean(title).Trim().ToLowerInvariant(), out key)) return false;
            CustomSprite sp;
            if (!sprites.TryGetValue(key, out sp))
            {
                string file = System.IO.Path.Combine(IconDir, key + ".png");
                sp = System.IO.File.Exists(file) ? new CustomSprite(file, new SizeF(size, size), PointF.Empty) : null;
                sprites[key] = sp;
            }
            if (sp == null) return false;
            sp.Size = new SizeF(size, size);
            sp.Position = new PointF(cx - size / 2f, cy - size / 2f);
            sp.Draw();
            return true;
        }

        /// <summary>the letters drawn on a tile when it has no icon file: two letters of the app's name</summary>
        private static string Glyph(string title)
        {
            string t = Clean(title).Trim();
            if (t.Length == 0) return "•";
            string[] w = t.Split(new[] { ' ', '\'', '-' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length >= 2 && w[1].Length > 2) return (w[0].Substring(0, 1) + w[1].Substring(0, 1)).ToUpperInvariant();
            return t.Substring(0, System.Math.Min(2, t.Length)).ToUpperInvariant().Substring(0, 1) + (t.Length > 1 ? t.Substring(1, 1).ToLowerInvariant() : "");
        }

        #endregion

        #region drawing helpers

        /// <summary>what LemonUI shows on the right of a line: its value, a checkbox, a list choice or a sub-page arrow</summary>
        private static string RightText(NativeItem it)
        {
            if (it is NativeCheckboxItem) return ((NativeCheckboxItem)it).Checked ? "Oui" : "Non";
            if (it is NativeSubmenuItem) return string.IsNullOrEmpty(it.AltTitle) ? ">" : it.AltTitle;
            var prop = it.GetType().GetProperty("SelectedItem");
            if (prop != null)
            {
                object v = prop.GetValue(it, null);
                return v != null ? "‹ " + v + " ›" : "";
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
                    if (j > i && j - i <= 12) { if (s.Substring(i, j - i + 1) == "~n~") sb.Append(' '); i = j; continue; }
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

        /// <summary>a rectangle with rounded-looking corners (three stepped insets per corner)</summary>
        private static void Round(float x, float y, float w, float h, float r, Color c)
        {
            r = System.Math.Min(r, System.Math.Min(w, h) / 2f);
            if (r < 2f) { Box(x, y, w, h, c); return; }
            Box(x, y + r, w, h - 2f * r, c);
            float[] inset = { 0.71f, 0.29f, 0.08f };   // x inset of each step, as a share of the radius (quarter circle)
            float step = r / 3f;
            for (int k = 0; k < 3; k++)
            {
                float ins = inset[k] * r;
                Box(x + ins, y + k * step, w - 2f * ins, step + 0.5f, c);
                Box(x + ins, y + h - (k + 1) * step, w - 2f * ins, step + 0.5f, c);
            }
        }

        private static void Label(float x, float y, float scale, string text, Color c, Alignment a, float wrap = 0f)
        {
            var e = new TextElement(text, new PointF(x, y), scale, c, GTA.UI.Font.ChaletLondon, a, false, false);
            if (wrap > 0f) e.WrapWidth = wrap;
            e.Draw();
        }

        #endregion

        #region Franklin using the device

        private const string TabletDict = "amb@code_human_in_bus_passenger_idles@female@tablet@base";
        private const string TabletAnim = "base";

        private static void StartDeviceAnim(Ped p, Device d)
        {
            if (p == null || !p.Exists() || p.IsInVehicle() || p.IsDead) return;
            if (d == Device.phone)
            {
                Function.Call(Hash.TASK_USE_MOBILE_PHONE, p.Handle, true, 0);
                return;
            }

            // the place's tablet, held in both hands
            Model m = new Model("prop_cs_tablet");
            if (m.IsInCdImage && m.Request(1000))
            {
                tablet = World.CreateProp(m, p.Position + new Vector3(0, 0, 0.5f), false, false);
                m.MarkAsNoLongerNeeded();
                if (tablet != null)
                {
                    int bone = Function.Call<int>(Hash.GET_PED_BONE_INDEX, p.Handle, 60309); // left hand
                    Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, tablet.Handle, p.Handle, bone, 0.03f, 0.002f, -0.0f, 10.0f, 160.0f, 0.0f, true, false, false, false, 2, true);
                }
            }
            PlayTabletAnim(p);
        }

        private static void PlayTabletAnim(Ped p)
        {
            Function.Call(Hash.REQUEST_ANIM_DICT, TabletDict);
            if (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, TabletDict)) return;
            // flags 49 = loop + upper body + keep control of the legs
            Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, TabletDict, TabletAnim, 3.0f, -3.0f, -1, 49, 0f, false, false, false);
        }

        /// <summary>everything closed: Franklin puts the device away and gets his hands back (nothing may keep him stuck)</summary>
        private static void StopDeviceAnim(Ped p)
        {
            if (tablet != null)
            {
                if (tablet.Exists()) { tablet.Detach(); tablet.Delete(); }
                tablet = null;
            }
            if (p == null || !p.Exists() || p.IsDead) return;
            if (openedOn == Device.phone)
            {
                Function.Call(Hash.TASK_USE_MOBILE_PHONE, p.Handle, false, 0);
                return;
            }
            Function.Call(Hash.STOP_ANIM_TASK, p.Handle, TabletDict, TabletAnim, 3.0f);
            Function.Call(Hash.CLEAR_PED_SECONDARY_TASK, p.Handle);
            Function.Call(Hash.CLEAR_PED_TASKS, p.Handle);
            Function.Call(Hash.REMOVE_ANIM_DICT, TabletDict);
        }

        #endregion
    }
}
