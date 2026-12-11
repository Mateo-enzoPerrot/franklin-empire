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
    /// Franklin : L'Empire — the Empire menus shown on a device, as close as possible to Apple's (like the FiveM phones
    /// LB Phone / CrewPhone): an iPhone in Franklin's hand, the iPad of a hideout or a lab, the computer on the headquarters' desk.
    /// Home screens: wallpaper, Empire widget, app icons (squircles), dock. Pages: iOS Settings style (large title, grouped rows
    /// with a small coloured icon, values in grey, chevrons). The LemonUI menus keep doing all the work (items, navigation,
    /// actions); they are drawn out of sight and this class draws what they hold.
    /// </summary>
    public static class EmpireScreen
    {
        public enum Device { phone, desk, computer }
        public enum Theme { phone, hideout, lab }

        private class Home { public string title, subtitle, info; public Theme theme; }

        /// <summary>a device: where its picture goes, where its screen is inside it, and the sizes of what is drawn on it</summary>
        private class Layout
        {
            public RectangleF image, screen;
            public string frame;
            public int cols;
            public float icon, text;   // icon size, text scale factor
        }

        private static readonly Layout PhoneL = new Layout
        {
            // iPhone 15 frame from Z-Phone (FiveM, free licence): 647x1328 px, screen inset 29 px
            image = new RectangleF(1036f, 258f, 219.3f, 450f), screen = new RectangleF(1045.8f, 267.8f, 199.6f, 430.4f),
            frame = "frame_iphone", cols = 4, icon = 36f, text = 0.85f,
        };
        private static readonly Layout TabletL = new Layout
        {
            image = new RectangleF(300f, 117f, 680f, 486f), screen = new RectangleF(319.4f, 136.4f, 641.1f, 446.9f),
            frame = "tablet_frame", cols = 6, icon = 52f, text = 1.05f,
        };
        private static readonly Layout ComputerL = new Layout
        {
            image = new RectangleF(290f, 80f, 700f, 540f), screen = new RectangleF(305f, 95f, 670f, 390f),
            frame = "computer_frame", cols = 7, icon = 46f, text = 1f,
        };

        /// <summary>the device the next menu opens on (the place's desk sets it; it goes back to the phone when everything closes)</summary>
        public static Device Mode = Device.phone;

        private static readonly List<NativeMenu> menus = new List<NativeMenu>();
        private static readonly Dictionary<NativeMenu, Home> homes = new Dictionary<NativeMenu, Home>();
        private static bool wasOpen;
        private static Device openedOn;
        private static Theme theme = Theme.phone;
        private static Prop tablet;
        private static Home lastHome;

        // where Franklin sits at the computer (set by the hideout visit just before the menu opens)
        private static bool hasSeat;
        private static Vector3 seatPos, standPos;
        private static float seatHeading;

        // iOS palette
        private static readonly Color Bg = Color.FromArgb(255, 242, 242, 247);
        private static readonly Color Card = Color.FromArgb(255, 255, 255, 255);
        private static readonly Color Ink = Color.FromArgb(255, 0, 0, 0);
        private static readonly Color Grey = Color.FromArgb(255, 138, 138, 142);
        private static readonly Color Sep = Color.FromArgb(255, 216, 216, 220);
        private static readonly Color RowPressed = Color.FromArgb(255, 209, 209, 214);
        private static readonly Color Blue = Color.FromArgb(255, 0, 122, 255);

        public static void Register(NativeMenu menu)
        {
            menu.Offset = new PointF(-5000f, -5000f);
            menus.Add(menu);
        }

        public static void SetHome(NativeMenu menu, string title, string subtitle, string info, Theme t)
        {
            homes[menu] = new Home { title = title, subtitle = subtitle, info = info, theme = t };
        }

        /// <summary>the chair of the desk Franklin works at (computer of the headquarters); none = he stands</summary>
        public static void SetSeat(bool chair, Vector3 seat, float heading, Vector3 stand)
        {
            hasSeat = chair; seatPos = seat; seatHeading = heading; standPos = stand;
        }

        private static Layout L(Device d) { return d == Device.computer ? ComputerL : d == Device.desk ? TabletL : PhoneL; }

        #region navigation

        private static int pendingJump, jumpFrom;
        private static NativeMenu jumpMenu;

        /// <summary>home screens are a grid: up/down jump a row, left/right step one icon (called before the menu pool)</summary>
        public static void BeforeMenus()
        {
            pendingJump = 0;
            jumpMenu = menus.Find(m => m.Visible && homes.ContainsKey(m));
            if (jumpMenu == null) return;
            jumpFrom = jumpMenu.SelectedIndex;
            int cols = L(wasOpen ? openedOn : Mode).cols;
            if (Pressed(Control.FrontendUp)) pendingJump = -cols;
            else if (Pressed(Control.FrontendDown)) pendingJump = cols;
            else if (Pressed(Control.FrontendLeft)) pendingJump = -1;
            else if (Pressed(Control.FrontendRight)) pendingJump = 1;
        }

        private static bool Pressed(Control c)
        {
            return Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 2, (int)c) || Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 2, (int)c);
        }

        #endregion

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
            Layout lay = L(openedOn);

            if (open == null)
            {
                EmpireMapApp.Draw(lay.screen, openedOn != Device.phone);
                DrawFrame(lay);
                KeepAnim(p);
                return;
            }

            if (pendingJump != 0 && jumpMenu == open && open.Items.Count > 0)
            {
                int next = jumpFrom + pendingJump;
                if (next < 0) next = 0;
                if (next > open.Items.Count - 1) next = open.Items.Count - 1;
                if (next != open.SelectedIndex) open.SelectedIndex = next;
            }

            Home home;
            homes.TryGetValue(open, out home);
            if (home != null) { theme = home.theme; lastHome = home; }

            RectangleF s = lay.screen;
            Wallpaper(s, lastHome != null ? lastHome.theme : theme, openedOn);
            if (openedOn == Device.computer) DrawDesktop(open, home, lay);
            else if (home != null) DrawHome(open, home, lay);
            else DrawPage(open, lay, s, true);
            DrawFrame(lay);
            KeepAnim(p);
        }

        #region home screen (iPhone / iPad)

        private static void DrawHome(NativeMenu menu, Home home, Layout lay)
        {
            RectangleF s = lay.screen;
            bool phone = openedOn == Device.phone;
            StatusBar(s, Color.White, phone);
            float pad = phone ? 12f : 22f;
            float y = s.Y + (phone ? 40f : 30f);

            // Empire widget (frosted card)
            float wh = phone ? 70f : 74f;
            float ww = phone ? s.Width - pad * 2 : s.Width * 0.42f;
            Round(s.X + pad, y, ww, wh, 16f, Color.FromArgb(70, 255, 255, 255));
            Label(s.X + pad + 12f, y + 7f, 0.42f * lay.text, Short(Clean(home.title), phone ? 22 : 30), Color.White, Alignment.Left);
            Label(s.X + pad + 12f, y + 27f, 0.27f * lay.text, Short(Clean(home.subtitle), phone ? 34 : 46), Color.FromArgb(230, 255, 255, 255), Alignment.Left);
            Label(s.X + pad + 12f, y + 43f, 0.24f * lay.text, Clean(home.info), Color.FromArgb(200, 255, 255, 255), Alignment.Left, ww - 24f);
            if (!phone) DrawDescription(menu, new RectangleF(s.X + pad + ww + 14f, y, s.Width - pad * 2 - ww - 14f, wh), true, lay.text);
            y += wh + (phone ? 14f : 18f);

            // apps: the grid, the last ones in the dock
            var items = menu.Items;
            int n = items.Count;
            int dockCount = System.Math.Min(4, n);
            int gridCount = n - dockCount;
            int cols = lay.cols;
            float cell = (s.Width - pad * 2) / cols;
            float rowH = lay.icon + (phone ? 24f : 30f);
            float dockH = lay.icon + (phone ? 20f : 24f);
            float dockY = s.Y + s.Height - dockH - (phone ? 14f : 16f);
            float gridBottom = phone ? dockY - 84f : dockY - 18f;   // the phone keeps room for the notification above the dock
            int rowsFit = System.Math.Max(1, (int)((gridBottom - y) / rowH));
            int sel = menu.SelectedIndex;
            int firstRow = sel < gridCount ? System.Math.Max(0, sel / cols - rowsFit + 1) : 0;
            for (int i = firstRow * cols; i < gridCount && i < (firstRow + rowsFit) * cols; i++)
            {
                float cx = s.X + pad + cell * (i % cols) + cell / 2f;
                AppIcon(items[i], cx, y + (i / cols - firstRow) * rowH, lay, i == sel, true);
            }

            // page dots
            int perPage = cols * rowsFit;
            int pages = System.Math.Max(1, (gridCount + perPage - 1) / perPage);
            int page = sel < gridCount ? sel / perPage : 0;
            for (int k = 0; k < pages; k++)
                Round(s.X + s.Width / 2f - pages * 5f + k * 10f, dockY - 12f, 6f, 6f, 3f, k == page ? Color.White : Color.FromArgb(110, 255, 255, 255));

            // dock
            float dockW = phone ? s.Width - pad * 2 : dockCount * (lay.icon + 28f) + 20f;
            float dockX = s.X + (s.Width - dockW) / 2f;
            Round(dockX, dockY, dockW, dockH, phone ? 22f : 20f, Color.FromArgb(80, 255, 255, 255));
            float dcell = (dockW - 12f) / System.Math.Max(1, dockCount);
            for (int k = 0; k < dockCount; k++)
                AppIcon(items[gridCount + k], dockX + 6f + dcell * k + dcell / 2f, dockY + (dockH - lay.icon) / 2f, lay, gridCount + k == sel, false);

            if (phone) DrawDescriptionToast(menu, s, dockY);
            HomeIndicator(s, Color.White);
        }

        /// <summary>one app: rounded gradient icon with its white glyph, label under it (not in the dock)</summary>
        private static void AppIcon(NativeItem it, float cx, float y, Layout lay, bool selected, bool label)
        {
            float size = selected ? lay.icon * 1.16f : lay.icon;   // the selected app pops out
            float x = cx - size / 2f;
            float iy = y - (size - lay.icon) / 2f;
            if (selected)
            {
                Round(x - 4f, iy - 4f, size + 8f, size + 8f, size * 0.32f, Color.White);                       // white ring
                Round(x - 2f, iy - 2f, size + 4f, size + 4f, size * 0.3f, Color.FromArgb(255, 30, 30, 34));
            }
            DrawAppTile(it, x, iy, size, lay.text);
            string badge = RightText(it);
            if (badge.Length > 0 && badge.Length <= 3 && badge != "›" && badge != "0" && char.IsDigit(badge[0]))
            {
                Round(x + size - 6f, iy - 11f, 15f, 15f, 7.5f, Color.FromArgb(255, 255, 59, 48));
                Label(x + size + 1.5f, iy - 11f, 0.22f, badge, Color.White, Alignment.Center);
            }
            if (label)
            {
                Color lc = selected ? Color.FromArgb(255, 255, 214, 10) : Color.White;
                Label(cx, y + lay.icon + 3f, (selected ? 0.25f : 0.22f) * lay.text, Short(Clean(it.Title), openedOn == Device.phone ? 11 : 16), lc, Alignment.Center);
            }
        }

        /// <summary>the icon of an app: one ready-made picture (Z-Phone icon, or squircle + symbol) from scripts\FranklinEmpire\ui</summary>
        private static void DrawAppTile(NativeItem it, float x, float y, float size, float text)
        {
            string key = AppKey(it.Title);
            if (!it.Enabled) { Round(x, y, size, size, size * 0.23f, Color.FromArgb(255, 150, 150, 156)); key = key ?? "defaut"; }
            if (key != null && UiSprite("appicon_" + key, x, y, size, size)) return;
            Round(x, y, size, size, size * 0.23f, TileRgb(TileKey(it.Title)));
            Label(x + size / 2f, y + size / 2f - 12f * text, 0.42f * text, Glyph(it.Title), Color.White, Alignment.Center);
        }

        private static readonly Dictionary<string, string> AppByTitle = new Dictionary<string, string>
        {
            { "garage", "garage" }, { "planques", "planques" }, { "réglages", "reglages" }, { "blanchir", "blanchir" }, { "écouler", "ecouler" },
            { "la rue", "rue" }, { "journal", "journal" }, { "renforts", "renforts" }, { "mon gang", "gang" }, { "équipe", "equipe" },
            { "missions", "missions" }, { "stock", "stock" }, { "stockage", "stock" }, { "déposer le sac", "deposer" }, { "sac", "sac" },
            { "armurerie", "armurerie" }, { "munitions", "armurerie" }, { "équipement", "equipement" }, { "gilet pare-balles", "equipement" },
            { "améliorations", "ameliorations" }, { "capacité", "capacite" }, { "ancien labo", "ancien" }, { "vendre", "vendre" },
            { "vendre depuis mes planques", "vendre" }, { "dealers", "dealers" }, { "envoyer des dealers ici", "dealers" },
            { "récolter", "recolter" }, { "production", "production" }, { "labos", "labos" }, { "livraisons", "livraisons" },
            { "territoires", "territoires" }, { "carte des territoires", "territoires" }, { "rivaux", "rivaux" }, { "attaquer", "attaquer" },
            { "gardes", "gardes" }, { "gardes du labo", "gardes" },
        };

        private static string AppKey(string title)
        {
            string k = Clean(title).ToLowerInvariant();
            string key;
            if (AppByTitle.TryGetValue(k, out key)) return key;
            foreach (var kv in AppByTitle) if (k.StartsWith(kv.Key)) return kv.Value;
            return null;
        }

        #endregion

        #region pages (iOS Settings style)

        /// <summary>a page: large title, grouped rows with a small icon, value and chevron; the footer explains the selected row</summary>
        private static void DrawPage(NativeMenu menu, Layout lay, RectangleF s, bool statusBar)
        {
            bool phone = openedOn == Device.phone;
            Box(s.X, s.Y, s.Width, s.Height, Bg);
            if (statusBar) StatusBar(s, Ink, phone);
            float pad = phone ? 10f : 20f;
            float y = s.Y + (statusBar ? (phone ? 38f : 28f) : 10f);
            Label(s.X + pad, y, 0.3f * lay.text, "‹ Retour", Blue, Alignment.Left);
            y += 18f * lay.text;
            Label(s.X + pad, y, 0.6f * lay.text, Short(Clean(menu.Name), phone ? 16 : 34), Ink, Alignment.Left);
            y += 32f * lay.text;

            float rowH = phone ? 30f : 32f;
            float footer = phone ? 56f : 44f;
            float bottom = s.Y + s.Height - footer - 12f;
            var items = menu.Items;
            int count = items.Count, sel = menu.SelectedIndex;
            int fit = System.Math.Max(1, (int)((bottom - y) / rowH));
            int first = count > fit ? System.Math.Min(System.Math.Max(0, sel - fit / 2), count - fit) : 0;
            int shown = System.Math.Min(fit, count - first);

            if (shown > 0) Round(s.X + pad, y, s.Width - pad * 2, rowH * shown, 10f, Card);
            else Label(s.X + pad, y + 4f, 0.3f * lay.text, "Rien ici pour l'instant.", Grey, Alignment.Left);
            float iconS = rowH - 10f;
            for (int k = 0; k < shown; k++)
            {
                int i = first + k;
                NativeItem it = items[i];
                float ry = y + k * rowH;
                if (i == sel)
                {
                    Round(s.X + pad, ry, s.Width - pad * 2, rowH, k == 0 || k == shown - 1 ? 10f : 0f, Color.FromArgb(255, 214, 230, 255));
                    Box(s.X + pad, ry + 4f, 3f, rowH - 8f, Blue);
                }
                float ix = s.X + pad + 8f;
                DrawAppTile(it, ix, ry + 5f, iconS, lay.text);
                float tx = ix + iconS + 9f;
                if (k > 0) Box(tx, ry, s.X + s.Width - pad - tx, 1f, Sep);
                float ty = ry + rowH / 2f - 10f * lay.text;
                Label(tx, ty, 0.31f * lay.text, Short(Clean(it.Title), phone ? 17 : 40), it.Enabled ? Ink : Grey, Alignment.Left);
                string right = RightText(it);
                float rx = s.X + s.Width - pad - 10f;
                if (it is NativeSubmenuItem || right == "›")
                {
                    Label(rx, ty - 1f, 0.34f * lay.text, "›", Color.FromArgb(255, 196, 196, 199), Alignment.Right);
                    rx -= 12f;
                    if (right == "›") right = "";
                }
                if (right.Length > 0) Label(rx, ty, 0.29f * lay.text, Short(Clean(right), phone ? 10 : 24), Grey, Alignment.Right);
            }
            if (count > fit) Label(s.X + s.Width - pad, bottom + 1f, 0.22f, (sel + 1) + " / " + count, Grey, Alignment.Right);

            // section footer: what the selected row does
            if (sel >= 0 && sel < count)
            {
                string d = Clean(items[sel].Description);
                if (d.Length > 0) Label(s.X + pad + 6f, s.Y + s.Height - footer - 6f, 0.25f * lay.text, d, Grey, Alignment.Left, s.Width - pad * 2 - 12f);
            }
            if (statusBar) HomeIndicator(s, Ink);
        }

        #endregion

        #region computer (macOS-like desktop)

        private static void DrawDesktop(NativeMenu menu, Home home, Layout lay)
        {
            RectangleF s = lay.screen;
            // menu bar
            Box(s.X, s.Y, s.Width, 16f, Color.FromArgb(150, 20, 20, 24));
            Label(s.X + 10f, s.Y + 1f, 0.24f, "  L'Empire     Fichier     Édition     Fenêtre", Color.White, Alignment.Left);
            TimeSpan t = World.CurrentTimeOfDay;
            Label(s.X + s.Width - 10f, s.Y + 1f, 0.24f, string.Format("{0:00}:{1:00}", t.Hours, t.Minutes), Color.White, Alignment.Right);

            if (home != null)
            {
                // desktop: widget, the selected app's info, and the apps in the dock
                Round(s.X + 18f, s.Y + 30f, 250f, 78f, 14f, Color.FromArgb(80, 255, 255, 255));
                Label(s.X + 30f, s.Y + 37f, 0.42f, Short(Clean(home.title), 28), Color.White, Alignment.Left);
                Label(s.X + 30f, s.Y + 58f, 0.26f, Short(Clean(home.subtitle), 42), Color.FromArgb(230, 255, 255, 255), Alignment.Left);
                Label(s.X + 30f, s.Y + 76f, 0.24f, Clean(home.info), Color.FromArgb(200, 255, 255, 255), Alignment.Left, 226f);
                DrawDescription(menu, new RectangleF(s.X + 290f, s.Y + 30f, s.Width - 310f, 78f), true, 1f);

                var items = menu.Items;
                int n = items.Count;
                float size = lay.icon;
                float dockW = System.Math.Min(s.Width - 30f, n * (size + 10f) + 16f);
                float dockX = s.X + (s.Width - dockW) / 2f, dockY = s.Y + s.Height - size - 22f;
                Round(dockX, dockY, dockW, size + 16f, 16f, Color.FromArgb(90, 255, 255, 255));
                float step = (dockW - 16f) / System.Math.Max(1, n);
                int sel = menu.SelectedIndex;
                for (int i = 0; i < n; i++)
                {
                    float cx = dockX + 8f + step * i + step / 2f;
                    float lift = i == sel ? 10f : 0f;
                    AppIcon(items[i], cx, dockY + 8f - lift, lay, false, false);
                    if (i == sel)
                    {
                        Round(cx - 2f, dockY + size + 11f, 4f, 4f, 2f, Color.White);
                        Round(cx - 60f, dockY - 34f, 120f, 18f, 9f, Color.FromArgb(220, 40, 40, 46));
                        Label(cx, dockY - 33f, 0.26f, Short(Clean(items[i].Title), 18), Color.White, Alignment.Center);
                    }
                }
                return;
            }

            // a page: a window with its title bar and traffic lights
            RectangleF win = new RectangleF(s.X + 40f, s.Y + 26f, s.Width - 80f, s.Height - 40f);
            Round(win.X - 1f, win.Y - 1f, win.Width + 2f, win.Height + 2f, 10f, Color.FromArgb(120, 0, 0, 0));
            Round(win.X, win.Y, win.Width, 22f, 10f, Color.FromArgb(255, 232, 232, 236));
            Box(win.X, win.Y + 12f, win.Width, 10f, Color.FromArgb(255, 232, 232, 236));
            Round(win.X + 10f, win.Y + 6f, 10f, 10f, 5f, Color.FromArgb(255, 255, 95, 87));
            Round(win.X + 25f, win.Y + 6f, 10f, 10f, 5f, Color.FromArgb(255, 254, 188, 46));
            Round(win.X + 40f, win.Y + 6f, 10f, 10f, 5f, Color.FromArgb(255, 40, 200, 64));
            Label(win.X + win.Width / 2f, win.Y + 3f, 0.25f, Short(Clean(menu.Name), 40), Color.FromArgb(255, 60, 60, 64), Alignment.Center);
            DrawPage(menu, lay, new RectangleF(win.X, win.Y + 22f, win.Width, win.Height - 22f), false);
        }

        #endregion

        #region device parts

        /// <summary>
        /// the wallpaper: a soft vertical gradient with two glows, drawn with the game's rectangles
        /// (pictures loaded from files are always drawn above the game's text and boxes, so they can't sit behind them)
        /// </summary>
        private static void Wallpaper(RectangleF s, Theme t, Device d)
        {
            Color a, b, c, glow;
            if (d == Device.phone || t == Theme.phone) { a = Color.FromArgb(255, 22, 14, 58); b = Color.FromArgb(255, 74, 26, 120); c = Color.FromArgb(255, 18, 64, 140); glow = Color.FromArgb(60, 255, 90, 160); }
            else if (t == Theme.lab) { a = Color.FromArgb(255, 40, 14, 6); b = Color.FromArgb(255, 112, 40, 12); c = Color.FromArgb(255, 54, 18, 40); glow = Color.FromArgb(60, 255, 170, 40); }
            else { a = Color.FromArgb(255, 6, 28, 22); b = Color.FromArgb(255, 14, 74, 48); c = Color.FromArgb(255, 10, 38, 62); glow = Color.FromArgb(55, 80, 230, 150); }
            const int strips = 40;
            float h = s.Height / strips;
            for (int i = 0; i < strips; i++)
            {
                float f = i / (float)(strips - 1);
                Color x = f < 0.5f ? Mix(a, b, f * 2f) : Mix(b, c, (f - 0.5f) * 2f);
                Box(s.X, s.Y + i * h, s.Width, h + 0.6f, x);
            }
            Round(s.X + s.Width * 0.45f, s.Y + s.Height * 0.18f, s.Width * 0.7f, s.Height * 0.3f, s.Width * 0.3f, glow);
            Round(s.X - s.Width * 0.2f, s.Y + s.Height * 0.62f, s.Width * 0.7f, s.Height * 0.25f, s.Width * 0.3f, Color.FromArgb(glow.A, glow.B, glow.G, glow.R));
        }

        private static Color Mix(Color a, Color b, float f)
        {
            return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f));
        }

        private static void DrawFrame(Layout lay)
        {
            if (!UiSprite(lay.frame, lay.image.X, lay.image.Y, lay.image.Width, lay.image.Height))
            {
                Color f = Color.FromArgb(255, 20, 20, 22);
                Box(lay.image.X, lay.image.Y, lay.image.Width, lay.screen.Y - lay.image.Y, f);
                Box(lay.image.X, lay.screen.Bottom, lay.image.Width, lay.image.Bottom - lay.screen.Bottom, f);
            }
        }

        /// <summary>iOS status bar: time on the left, signal, wifi and battery on the right</summary>
        private static void StatusBar(RectangleF s, Color c, bool phone)
        {
            TimeSpan t = World.CurrentTimeOfDay;
            float y = s.Y + (phone ? 9f : 6f);
            Label(s.X + (phone ? 22f : 18f), y - 2f, 0.3f, string.Format("{0}:{1:00}", t.Hours, t.Minutes), c, Alignment.Left);
            float x = s.X + s.Width - (phone ? 20f : 18f);
            // battery: outline, then the charge
            Box(x - 20f, y + 2f, 18f, 9f, Color.FromArgb(150, c.R, c.G, c.B));
            Box(x - 18.5f, y + 3.5f, 13f, 6f, c);
            Box(x - 1.5f, y + 4.5f, 1.5f, 4f, Color.FromArgb(150, c.R, c.G, c.B));
            // wifi (three steps)
            float wx = x - 33f;
            Box(wx, y + 8f, 3f, 3f, c); Box(wx - 2.5f, y + 5f, 8f, 1.5f, c); Box(wx - 5f, y + 2f, 13f, 1.5f, c);
            // signal bars
            float sx = x - 58f;
            for (int k = 0; k < 4; k++) Box(sx + k * 4f, y + 9f - k * 2.3f, 2.6f, 2f + k * 2.3f, c);
        }

        private static void HomeIndicator(RectangleF s, Color c)
        {
            Round(s.X + s.Width / 2f - s.Width * 0.18f, s.Y + s.Height - 8f, s.Width * 0.36f, 4f, 2f, c);
        }

        /// <summary>on the phone home screen the description of the selected app shows as a small notification above the dock</summary>
        private static void DrawDescriptionToast(NativeMenu menu, RectangleF s, float dockY)
        {
            int sel = menu.SelectedIndex;
            if (sel < 0 || sel >= menu.Items.Count) return;
            string d = Clean(menu.Items[sel].Description);
            if (d.Length == 0) return;
            float x = s.X + 8f, w = s.Width - 16f, y = dockY - 72f;
            Round(x, y, w, 52f, 14f, Color.FromArgb(225, 250, 250, 252));
            Label(x + 10f, y + 5f, 0.25f, Short(Clean(menu.Items[sel].Title), 24), Ink, Alignment.Left);
            Label(x + 10f, y + 20f, 0.22f, Short(d, 96), Color.FromArgb(255, 70, 70, 76), Alignment.Left, w - 20f);
        }

        private static void DrawDescription(NativeMenu menu, RectangleF r, bool onWallpaper, float scale)
        {
            int sel = menu.SelectedIndex;
            if (sel < 0 || sel >= menu.Items.Count) return;
            string d = Clean(menu.Items[sel].Description);
            if (d.Length == 0) return;
            Round(r.X, r.Y, r.Width, r.Height, 14f, Color.FromArgb(onWallpaper ? 70 : 255, 255, 255, 255));
            Label(r.X + 12f, r.Y + 7f, 0.3f * scale, Short(Clean(menu.Items[sel].Title), 30), onWallpaper ? Color.White : Ink, Alignment.Left);
            Label(r.X + 12f, r.Y + 26f, 0.25f * scale, d, onWallpaper ? Color.FromArgb(230, 255, 255, 255) : Grey, Alignment.Left, r.Width - 24f);
        }

        #endregion

        #region icons

        private static readonly string IconDir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "scripts", "FranklinEmpire", "icons");
        private static readonly string UiDir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "scripts", "FranklinEmpire", "ui");
        private static readonly Dictionary<string, CustomSprite> sprites = new Dictionary<string, CustomSprite>();

        private static readonly Dictionary<string, string> IconByTitle = new Dictionary<string, string>
        {
            { "stock", "stock" }, { "déposer le sac", "deposer" }, { "armurerie", "armurerie" }, { "équipement", "equipement" },
            { "améliorations", "ameliorations" }, { "vendre", "vendre" }, { "blanchir", "blanchir" }, { "écouler", "ecouler" },
            { "équipe", "equipe" }, { "récolter", "recolter" }, { "production", "production" }, { "livraisons", "livraisons" },
            { "ancien labo", "ancien" }, { "mon gang", "gang" }, { "territoires", "territoires" }, { "rivaux", "rivaux" },
            { "planques", "planques" }, { "labos", "labos" }, { "missions", "missions" }, { "dealers", "dealers" },
            { "renforts", "renforts" }, { "garage", "garage" }, { "sac", "sac" }, { "la rue", "rue" }, { "journal", "journal" },
            { "réglages", "reglages" }, { "attaquer", "attaquer" }, { "stockage", "stock" }, { "gardes", "gardes" },
            { "gardes du labo", "gardes" }, { "capacité", "capacite" }, { "munitions", "armurerie" }, { "gilet pare-balles", "equipement" },
            { "vendre depuis mes planques", "vendre" }, { "envoyer des dealers ici", "dealers" }, { "carte des territoires", "territoires" },
        };

        /// <summary>the colour of an app, like on a home screen</summary>
        private static string TileKey(string title)
        {
            string k = Clean(title).ToLowerInvariant();
            if (k.Contains("attaqu") || k.Contains("mission") || k.Contains("rivau")) return "red";
            if (k.Contains("stock") || k.Contains("sac") || k.Contains("déposer")) return "brown";
            if (k.Contains("armur") || k.Contains("munition")) return "dark";
            if (k.Contains("gilet") || k.Contains("équipement") || k.Contains("renfort")) return "indigo";
            if (k.Contains("amélior") || k.Contains("réglage") || k.Contains("capacit")) return "grey";
            if (k.Contains("blanch") || k.Contains("écouler") || k.Contains("vend") || k.Contains("dealer")) return "green";
            if (k.Contains("récolt") || k.Contains("labo") || k.Contains("production")) return "orange";
            if (k.Contains("livraison")) return "teal";
            if (k.Contains("territ") || k.Contains("planque") || k.Contains("carte")) return "mint";
            if (k.Contains("journal") || k.Contains("rue")) return "yellow";
            if (k.Contains("garage")) return "blue";
            if (k.Contains("garde")) return "purple";
            if (k.Contains("équipe") || k.Contains("gang")) return "pink";
            return "blue";
        }

        private static Color TileRgb(string key)
        {
            switch (key)
            {
                case "red": return Color.FromArgb(255, 255, 59, 48);
                case "brown": return Color.FromArgb(255, 162, 132, 94);
                case "dark": return Color.FromArgb(255, 58, 58, 64);
                case "indigo": return Color.FromArgb(255, 88, 86, 214);
                case "grey": return Color.FromArgb(255, 142, 142, 147);
                case "green": return Color.FromArgb(255, 52, 199, 89);
                case "orange": return Color.FromArgb(255, 255, 149, 0);
                case "teal": return Color.FromArgb(255, 48, 176, 199);
                case "mint": return Color.FromArgb(255, 0, 199, 190);
                case "yellow": return Color.FromArgb(255, 255, 204, 0);
                case "purple": return Color.FromArgb(255, 175, 82, 222);
                case "pink": return Color.FromArgb(255, 255, 45, 85);
                default: return Blue;
            }
        }

        private static bool DrawIcon(string title, float cx, float cy, float size)
        {
            string key = null;
            string k = Clean(title).Trim().ToLowerInvariant();
            if (!IconByTitle.TryGetValue(k, out key))
            {
                key = null;
                foreach (var kv in IconByTitle) if (k.StartsWith(kv.Key)) { key = kv.Value; break; }
                if (key == null) return false;
            }
            return Sprite(IconDir, key, cx - size / 2f, cy - size / 2f, size, size);
        }

        private static bool UiSprite(string name, float x, float y, float w, float h) { return Sprite(UiDir, name, x, y, w, h); }

        private static bool Sprite(string dir, string name, float x, float y, float w, float h)
        {
            string id = dir + "|" + name;
            CustomSprite sp;
            if (!sprites.TryGetValue(id, out sp))
            {
                string file = System.IO.Path.Combine(dir, name + ".png");
                sp = System.IO.File.Exists(file) ? new CustomSprite(file, new SizeF(w, h), new PointF(x, y)) : null;
                sprites[id] = sp;
            }
            if (sp == null) return false;
            sp.Size = new SizeF(w, h);
            sp.Position = new PointF(x, y);
            sp.Draw();
            return true;
        }

        private static string Glyph(string title)
        {
            string t = Clean(title).Trim();
            return t.Length == 0 ? "•" : t.Substring(0, 1).ToUpperInvariant();
        }

        #endregion

        #region drawing helpers

        private static string RightText(NativeItem it)
        {
            if (it is NativeCheckboxItem) return ((NativeCheckboxItem)it).Checked ? "Oui" : "Non";
            if (it is NativeSubmenuItem) return string.IsNullOrEmpty(it.AltTitle) ? "›" : it.AltTitle;
            var prop = it.GetType().GetProperty("SelectedItem");
            if (prop != null)
            {
                object v = prop.GetValue(it, null);
                return v != null ? "‹ " + v + " ›" : "";
            }
            return it.AltTitle ?? "";
        }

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
            return sb.ToString().Trim();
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
            float[] inset = { 0.71f, 0.29f, 0.08f };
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
            if (d == Device.computer)
            {
                // sits at the desk's chair and works on the computer
                if (hasSeat) Function.Call(Hash.TASK_START_SCENARIO_AT_POSITION, p.Handle, "PROP_HUMAN_SEAT_COMPUTER", seatPos.X, seatPos.Y, seatPos.Z, seatHeading, 0, true, true);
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

        private static void KeepAnim(Ped p)
        {
            if (openedOn == Device.desk && p.Exists() && !Function.Call<bool>(Hash.IS_ENTITY_PLAYING_ANIM, p.Handle, TabletDict, TabletAnim, 3)) PlayTabletAnim(p);
        }

        private static void PlayTabletAnim(Ped p)
        {
            Function.Call(Hash.REQUEST_ANIM_DICT, TabletDict);
            if (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, TabletDict)) return;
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
            lastHome = null;
            if (p == null || !p.Exists() || p.IsDead) return;
            if (openedOn == Device.phone)
            {
                Function.Call(Hash.TASK_USE_MOBILE_PHONE, p.Handle, false, 0);
                return;
            }
            if (openedOn == Device.computer)
            {
                if (hasSeat)
                {
                    Function.Call(Hash.CLEAR_PED_TASKS_IMMEDIATELY, p.Handle);
                    p.PositionNoOffset = standPos;   // up from the chair, in front of the desk
                }
                hasSeat = false;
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
