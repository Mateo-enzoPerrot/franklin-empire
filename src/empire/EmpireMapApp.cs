using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;

namespace GTA.GangAndTurfMod
{
    /// <summary>
    /// Franklin : L'Empire — the map app of the tablet and the phone: a blank map with only the territories in their gang's colour.
    ///  - Vendre: put pins on the squares where men will sell, choose the drug, how many men and how many doses per pin.
    ///  - Attaquer: pick a rival square and launch the attack from here (no need to stand in it).
    /// Mouse: click a square, the arrows, the button; wheel to zoom. Keyboard: arrows move the map, Entrée pins the square
    /// under the cross, Tab/Q/E set the values, Espace sends, Retour arrière closes.
    /// </summary>
    public static class EmpireMapApp
    {
        public enum Mode { sell, attack }

        public static bool Active { get; private set; }
        private static Mode mode;
        private static LemonUI.Menus.NativeMenu returnTo;

        // sell setup
        private static List<string> drugs = new List<string>();
        private static Dictionary<string, int> drugQty = new Dictionary<string, int>();
        private static int drugIndex, men = 2, doses = 15, field;
        private static Func<string, PlayerHideoutState> sourceFor;
        private static readonly List<GridTurfZone> picked = new List<GridTurfZone>();

        // view
        private static Vector2 centre;
        private static float metersPerPx = 6f;
        private static readonly HashSet<Keys> held = new HashSet<Keys>();

        public static void OpenSell(Dictionary<string, int> available, Func<string, PlayerHideoutState> source, Vector3 origin, LemonUI.Menus.NativeMenu back)
        {
            mode = Mode.sell;
            drugQty = available;
            drugs = new List<string>(available.Keys);
            drugIndex = 0;
            sourceFor = source;
            Open(origin, back);
        }

        public static void OpenAttack(Vector3 origin, LemonUI.Menus.NativeMenu back)
        {
            mode = Mode.attack;
            Open(origin, back);
        }

        private static void Open(Vector3 origin, LemonUI.Menus.NativeMenu back)
        {
            picked.Clear();
            centre = new Vector2(origin.X, origin.Y);
            metersPerPx = 6f;
            field = 0;
            returnTo = back;
            if (back != null) back.Visible = false;
            Active = true;
            held.Clear();
            foreach (Keys k in new[] { Keys.Return, Keys.Space, Keys.Back, Keys.Escape, Keys.Tab, Keys.Q, Keys.E }) if (Game.IsKeyPressed(k)) held.Add(k); // the key that opened it
        }

        private static void Close(bool reopenMenu)
        {
            Active = false;
            if (reopenMenu && returnTo != null) returnTo.Visible = true;
            returnTo = null;
        }

        private static bool Hit(Keys k)
        {
            bool down = Game.IsKeyPressed(k);
            if (down && !held.Contains(k)) { held.Add(k); return true; }
            if (!down) held.Remove(k);
            return false;
        }

        /// <summary>draws the app inside the device screen rectangle and handles its input (called every frame while Active)</summary>
        public static void Draw(RectangleF s, bool wide)
        {
            Function.Call(Hash.DISABLE_ALL_CONTROL_ACTIONS, 0);
            Function.Call((Hash)0xAAE7CE1D63167423); // SET_MOUSE_CURSOR_THIS_FRAME
            Gang pg = GangManager.instance.PlayerGang;

            // header
            Box(s.X, s.Y, s.Width, s.Height, Color.FromArgb(255, 12, 16, 24));
            float pad = wide ? 18f : 10f;
            Label(s.X + pad, s.Y + (wide ? 8f : 34f), wide ? 0.5f : 0.42f, mode == Mode.sell ? "Vendre" : "Attaquer", Color.White, Alignment.Left);
            Label(s.X + s.Width - pad, s.Y + (wide ? 12f : 38f), 0.26f, mode == Mode.sell ? "clique les carrés où vendre" : "clique le carré à attaquer", Color.FromArgb(255, 150, 160, 175), Alignment.Right);

            float panelH = mode == Mode.sell ? (wide ? 92f : 132f) : (wide ? 70f : 96f);
            RectangleF map = new RectangleF(s.X + pad, s.Y + (wide ? 40f : 64f), s.Width - pad * 2, s.Height - (wide ? 40f : 64f) - panelH - 10f);
            Box(map.X, map.Y, map.Width, map.Height, Color.FromArgb(255, 20, 26, 36));

            // input on the map
            float step = metersPerPx * 6f;
            if (Game.IsKeyPressed(Keys.Left)) centre.X -= step;
            if (Game.IsKeyPressed(Keys.Right)) centre.X += step;
            if (Game.IsKeyPressed(Keys.Up)) centre.Y += step;
            if (Game.IsKeyPressed(Keys.Down)) centre.Y -= step;
            if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 241) || Hit(Keys.PageUp)) metersPerPx = System.Math.Max(1.5f, metersPerPx / 1.3f);
            if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 242) || Hit(Keys.PageDown)) metersPerPx = System.Math.Min(30f, metersPerPx * 1.3f);

            PointF mouse = new PointF(Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, 239) * GTA.UI.Screen.ScaledWidth,
                                      Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, 240) * 720f);
            bool click = Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 237);

            // territories: only the squares, in the colour of their gang
            GridTurfZone hover = null, underCross = null;
            PointF cross = new PointF(map.X + map.Width / 2f, map.Y + map.Height / 2f);
            foreach (TurfZone z in ZoneManager.instance.zoneData.zoneList)
            {
                GridTurfZone c = z as GridTurfZone;
                if (c == null) continue;
                RectangleF r = ToScreen(map, c.minX, c.minY, c.size);
                RectangleF v = RectangleF.Intersect(r, map);
                if (v.Width <= 0f || v.Height <= 0f) continue;
                Gang owner = c.ownerGangName == "none" ? null : GangManager.instance.GetGangByName(c.ownerGangName);
                Color col = owner == null ? Color.FromArgb(70, 120, 128, 140) : WithAlpha(BlipRgb(owner.blipColor), owner.isPlayerOwned ? 190 : 150);
                Box(v.X + 0.5f, v.Y + 0.5f, v.Width - 1f, v.Height - 1f, col);
                if (r.Contains(mouse)) hover = c;
                if (r.Contains(cross)) underCross = c;
                if (picked.Contains(c)) Outline(v, Color.White);
            }
            if (hover != null) Outline(RectangleF.Intersect(ToScreen(map, hover.minX, hover.minY, hover.size), map), Color.FromArgb(255, 255, 214, 10));

            // Franklin and the cross
            Vector3 pp = Game.Player.Character.Position;
            PointF me = ToScreen(map, pp.X, pp.Y);
            if (map.Contains(me)) { Box(me.X - 4f, me.Y - 4f, 8f, 8f, Color.White); Box(me.X - 2f, me.Y - 2f, 4f, 4f, Color.FromArgb(255, 10, 132, 255)); }
            Box(cross.X - 8f, cross.Y - 0.5f, 16f, 1f, Color.FromArgb(200, 255, 255, 255));
            Box(cross.X - 0.5f, cross.Y - 8f, 1f, 16f, Color.FromArgb(200, 255, 255, 255));

            // pins
            for (int i = 0; i < picked.Count; i++)
            {
                GridTurfZone c = picked[i];
                PointF pc = ToScreen(map, c.minX + c.size / 2f, c.minY + c.size / 2f);
                if (!map.Contains(pc)) continue;
                Box(pc.X - 7f, pc.Y - 7f, 14f, 14f, mode == Mode.sell ? Color.FromArgb(255, 52, 199, 89) : Color.FromArgb(255, 255, 59, 48));
                Label(pc.X, pc.Y - 9f, 0.26f, (i + 1).ToString(), Color.White, Alignment.Center);
            }

            // hovered square name
            GridTurfZone info = hover ?? underCross;
            if (info != null)
                Label(map.X + 6f, map.Y + 4f, 0.27f, info.zoneName + " · " + (info.ownerGangName == "none" ? "neutre" : info.ownerGangName == pg.name ? "à toi" : info.ownerGangName),
                    Color.White, Alignment.Left);

            // pick a square
            GridTurfZone target = null;
            if (click && hover != null && map.Contains(mouse)) target = hover;
            else if (Hit(Keys.Return) && underCross != null) target = underCross;
            if (target != null) Toggle(target, pg);

            // bottom panel
            RectangleF panel = new RectangleF(s.X + pad, map.Bottom + 8f, s.Width - pad * 2, panelH);
            if (mode == Mode.sell) DrawSellPanel(panel, mouse, click, wide, pg);
            else DrawAttackPanel(panel, mouse, click, wide, pg);

            if (Hit(Keys.Back) || Hit(Keys.Escape)) Close(true);
        }

        private static void Toggle(GridTurfZone c, Gang pg)
        {
            if (picked.Contains(c)) { picked.Remove(c); return; }
            if (mode == Mode.attack)
            {
                if (c.ownerGangName == pg.name) { GTA.UI.Screen.ShowSubtitle("Ce carré est déjà à toi."); return; }
                picked.Clear();
                picked.Add(c);
                return;
            }
            if (EmpireCore.Data.dealerOps.Exists(o => o.cell == c.zoneName)) { GTA.UI.Screen.ShowSubtitle("Des dealers vendent déjà à " + c.zoneName + "."); return; }
            int busy = EmpireCore.Data.dealerOps.FindAll(o => o.gang == pg.name).Count;
            if (busy + picked.Count >= EmpireDrugs.PLAYER_MAX_OPS) { GTA.UI.Screen.ShowSubtitle("Au plus " + EmpireDrugs.PLAYER_MAX_OPS + " équipes de dealers dehors en même temps."); return; }
            picked.Add(c);
        }

        private static void DrawSellPanel(RectangleF p, PointF mouse, bool click, bool wide, Gang pg)
        {
            Box(p.X, p.Y, p.Width, p.Height, Color.FromArgb(255, 28, 32, 42));
            if (drugs.Count == 0)
            {
                Label(p.X + 10f, p.Y + 8f, 0.3f, "Pas de drogue en stock : tes labos livrent ta planque la plus proche.", Color.White, Alignment.Left, p.Width - 20f);
                return;
            }
            int freeMen = System.Math.Max(0, EmpireArmy.Current(pg) - EmpireArmy.MIN_TO_ATTACK);
            string drug = drugs[drugIndex];
            string[] names = { "Drogue", "Hommes / point", "Doses / point" };
            string[] values = { Items.Get(drug).label + " (x" + drugQty[drug] + ")", men.ToString(), doses.ToString() };
            float rowH = wide ? 20f : 26f;
            for (int i = 0; i < 3; i++)
            {
                float y = p.Y + 6f + i * rowH;
                bool sel = field == i;
                if (sel) Box(p.X + 4f, y - 1f, p.Width - 8f, rowH - 2f, Color.FromArgb(255, 44, 52, 66));
                Label(p.X + 10f, y, 0.28f, names[i], Color.FromArgb(255, 170, 178, 190), Alignment.Left);
                RectangleF minus = new RectangleF(p.Right - (wide ? 170f : 120f), y - 2f, 22f, rowH - 2f);
                RectangleF plus = new RectangleF(p.Right - 30f, y - 2f, 22f, rowH - 2f);
                Label(minus.X + 11f, y - 1f, 0.32f, "‹", Color.White, Alignment.Center);
                Label(plus.X + 11f, y - 1f, 0.32f, "›", Color.White, Alignment.Center);
                Label((minus.Right + plus.X) / 2f, y, 0.28f, values[i], Color.White, Alignment.Center);
                if (click && minus.Contains(mouse)) { field = i; Change(-1, freeMen); }
                if (click && plus.Contains(mouse)) { field = i; Change(1, freeMen); }
            }
            if (Hit(Keys.Tab)) field = (field + 1) % 3;
            if (Hit(Keys.Q)) Change(-1, freeMen);
            if (Hit(Keys.E)) Change(1, freeMen);

            int need = picked.Count * doses;
            string label = picked.Count == 0 ? "Clique un carré sur la carte" : "Envoyer " + picked.Count * men + " hommes sur " + picked.Count + " point(s) · " + need + " doses";
            RectangleF btn = new RectangleF(p.X + 6f, p.Bottom - (wide ? 26f : 30f), p.Width - 12f, wide ? 22f : 26f);
            bool can = picked.Count > 0 && need <= drugQty[drug] && picked.Count * men <= freeMen;
            Box(btn.X, btn.Y, btn.Width, btn.Height, can ? Color.FromArgb(255, 52, 199, 89) : Color.FromArgb(255, 70, 76, 88));
            Label(btn.X + btn.Width / 2f, btn.Y + 2f, 0.28f, can || picked.Count == 0 ? label : (need > drugQty[drug] ? "Pas assez de doses en stock" : "Pas assez d'hommes (" + freeMen + ")"), Color.White, Alignment.Center);
            if (can && ((click && btn.Contains(mouse)) || Hit(Keys.Space))) Send(drug);
        }

        private static void Change(int dir, int freeMen)
        {
            if (field == 0 && drugs.Count > 0) drugIndex = (drugIndex + dir + drugs.Count) % drugs.Count;
            if (field == 1) men = System.Math.Max(1, System.Math.Min(System.Math.Min(4, System.Math.Max(1, freeMen)), men + dir));
            if (field == 2) doses = System.Math.Max(5, System.Math.Min(50, doses + 5 * dir));
        }

        private static void Send(string drug)
        {
            int sent = 0;
            string last = "";
            foreach (GridTurfZone c in new List<GridTurfZone>(picked))
            {
                PlayerHideoutState src = sourceFor(drug);
                if (src == null) { last = "Plus de stock."; break; }
                string msg;
                if (EmpireLogistics.SendDealers(c, drug, src, men, doses, out msg)) sent++;
                last = msg;
            }
            GTA.UI.Screen.ShowSubtitle(sent > 0 ? sent + " équipe(s) de dealers en route." : last, 6000);
            if (sent > 0) { Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Menu_Accept", "Phone_SoundSet_Default", false); Close(false); }
        }

        private static void DrawAttackPanel(RectangleF p, PointF mouse, bool click, bool wide, Gang pg)
        {
            Box(p.X, p.Y, p.Width, p.Height, Color.FromArgb(255, 28, 32, 42));
            if (picked.Count == 0)
            {
                Label(p.X + 10f, p.Y + 8f, 0.3f, "Clique le carré d'un gang rival. L'attaque part d'ici, tes hommes y vont depuis ton territoire le plus proche.", Color.White, Alignment.Left, p.Width - 20f);
                return;
            }
            GridTurfZone c = picked[0];
            Gang owner = c.ownerGangName == "none" ? null : GangManager.instance.GetGangByName(c.ownerGangName);
            GangWarManager.AttackStrength strength = EmpireWar.AutoStrength(pg, c);
            int cost = GangCalculations.CalculateAttackCost(pg, strength);
            int ours = GangCalculations.CalculateAttackerReinforcements(pg, strength);
            int theirs = owner != null ? GangCalculations.CalculateDefenderReinforcements(owner, c) : 0;
            if (owner != null) EmpireWar.Balance(pg, owner, ref ours, ref theirs);
            string[] sizes = { "petite", "moyenne", "grosse", "massive" };
            Label(p.X + 10f, p.Y + 6f, 0.3f, c.zoneName + (owner != null ? " · " + owner.name : " · neutre"), Color.White, Alignment.Left);
            Label(p.X + 10f, p.Y + 24f, 0.27f, "Attaque " + sizes[(int)strength] + " : " + ours + " des nôtres contre " + theirs + " · $" + cost, Color.FromArgb(255, 170, 178, 190), Alignment.Left, p.Width - 20f);
            RectangleF btn = new RectangleF(p.X + 6f, p.Bottom - (wide ? 26f : 30f), p.Width - 12f, wide ? 22f : 26f);
            Box(btn.X, btn.Y, btn.Width, btn.Height, Color.FromArgb(255, 255, 59, 48));
            Label(btn.X + btn.Width / 2f, btn.Y + 2f, 0.28f, "Lancer l'attaque", Color.White, Alignment.Center);
            if ((click && btn.Contains(mouse)) || Hit(Keys.Space))
            {
                if (!MindControl.AddOrSubtractMoneyToProtagonist(-cost, true)) { GTA.UI.Screen.ShowSubtitle("Il te faut $" + cost + "."); return; }
                if (!GangWarManager.instance.TryStartWar(pg, c, strength)) { GTA.UI.Screen.ShowSubtitle("Une guerre est déjà en cours là-bas."); return; }
                MindControl.AddOrSubtractMoneyToProtagonist(-cost);
                World.WaypointPosition = new Vector3(c.minX + c.size / 2f, c.minY + c.size / 2f, 0f);
                GTA.UI.Screen.ShowSubtitle("Attaque lancée sur ~r~" + c.zoneName + "~s~. GPS posé.", 6000);
                Close(false);
            }
        }

        #region map maths and drawing

        private static RectangleF ToScreen(RectangleF map, float minX, float minY, float size)
        {
            PointF a = ToScreen(map, minX, minY + size);
            float px = size / metersPerPx;
            return new RectangleF(a.X, a.Y, px, px);
        }

        private static PointF ToScreen(RectangleF map, float x, float y)
        {
            return new PointF(map.X + map.Width / 2f + (x - centre.X) / metersPerPx, map.Y + map.Height / 2f - (y - centre.Y) / metersPerPx);
        }

        private static Color WithAlpha(Color c, int a) { return Color.FromArgb(a, c.R, c.G, c.B); }

        /// <summary>the usual colours of GTA blip colour indices (the gangs' colours on the map)</summary>
        public static Color BlipRgb(int blip)
        {
            switch (blip)
            {
                case 1: case 49: case 59: case 75: case 76: return Color.FromArgb(224, 50, 50);
                case 2: case 25: case 43: case 52: case 69: return Color.FromArgb(114, 204, 114);
                case 3: case 26: case 38: case 57: case 84: return Color.FromArgb(93, 182, 229);
                case 5: case 33: case 46: case 66: return Color.FromArgb(240, 200, 80);
                case 6: case 35: return Color.FromArgb(194, 80, 80);
                case 7: case 27: case 58: case 83: return Color.FromArgb(156, 110, 175);
                case 8: case 23: case 34: case 48: case 61: return Color.FromArgb(255, 133, 200);
                case 9: case 17: case 44: case 47: case 51: case 81: return Color.FromArgb(240, 160, 80);
                case 10: case 21: case 56: return Color.FromArgb(160, 130, 100);
                case 11: case 24: case 82: return Color.FromArgb(150, 220, 150);
                case 12: case 18: case 29: case 30: return Color.FromArgb(120, 200, 240);
                case 13: case 19: case 50: return Color.FromArgb(180, 160, 230);
                case 15: case 37: case 53: case 54: return Color.FromArgb(80, 220, 220);
                case 40: return Color.FromArgb(80, 80, 80);
                default: return Color.FromArgb(200, 200, 200);
            }
        }

        private static void Box(float x, float y, float w, float h, Color c)
        {
            new ContainerElement(new PointF(x, y), new SizeF(w, h), c).Draw();
        }

        private static void Outline(RectangleF r, Color c)
        {
            if (r.Width <= 0f || r.Height <= 0f) return;
            Box(r.X, r.Y, r.Width, 1.5f, c); Box(r.X, r.Bottom - 1.5f, r.Width, 1.5f, c);
            Box(r.X, r.Y, 1.5f, r.Height, c); Box(r.Right - 1.5f, r.Y, 1.5f, r.Height, c);
        }

        private static void Label(float x, float y, float scale, string text, Color c, Alignment a, float wrap = 0f)
        {
            var e = new TextElement(text, new PointF(x, y), scale, c, GTA.UI.Font.ChaletLondon, a, false, false);
            if (wrap > 0f) e.WrapWidth = wrap;
            e.Draw();
        }

        #endregion
    }
}
