using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace MafiaLife
{
    // Мини-игра рисует себя сама поверх сцены
    public interface IMini
    {
        void Update(float dt);
        void Draw(Graphics g, int w, int h, float t);
    }

    // ===================== 2D-СЦЕНЫ С АНИМАЦИЕЙ =====================
    public static class Scenery
    {
        private static readonly Stopwatch clock = Stopwatch.StartNew();
        private static string? speaker;
        private static string? npc;
        private static float lastT;
        private static float fade = 1f;

        public static string Scene = "title";
        public static bool Talking;
        public static float Flash;
        public static bool SafeOpen;
        public static float SafeDial;
        public static float HeroX = 0.42f;
        public static IMini? Mini;

        private static readonly float[] rainX = Seeds(240, 1), rainY = Seeds(240, 2), rainS = Seeds(240, 3);

        private static float[] Seeds(int n, int seed)
        {
            var r = new Random(seed);
            return Enumerable.Range(0, n).Select(_ => (float)r.NextDouble()).ToArray();
        }

        // Новое место: затемнение, герой заходит в кадр, собеседник уходит
        public static void Reset(string name)
        {
            Scene = name;
            npc = null;
            speaker = null;
            fade = 1f;
            HeroX = -0.10f;
            SafeOpen = false;
        }

        public static void SetScene(string name)
        {
            if (Scene != name) Reset(name);
        }

        public static void SetNpc(string? key) => npc = Key(key);

        // Кто сейчас говорит. null: рассказчик
        public static void Speak(string? who)
        {
            speaker = Key(who);
            if (speaker != null && speaker != "alex") npc = speaker;
        }

        private static string? Key(string? who) => who switch
        {
            "a" => "alex", "v" => "viktor", "m" => "marco", "s" => "sofia", "t" => "tony", "r" => "mom",
            _ => null
        };

        private static bool IsIndoor(string s) => s == "bar" || s == "home" || s == "police" || s == "office";

        public static float GroundY(int h) => h * 0.92f;

        public static void Draw(Graphics g, int w, int h)
        {
            float t = (float)clock.Elapsed.TotalSeconds;
            float dt = Math.Min(0.1f, Math.Max(0f, t - lastT));
            lastT = t;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

            bool indoor = IsIndoor(Scene);
            if (Scene == "road") Road(g, w, h, t);
            else if (indoor) Indoor(g, w, h, t);
            else Outdoor(g, w, h, t, Scene == "port", Scene == "dawn");

            float s = h / 340f, gy = GroundY(h);
            if (Mini != null)
            {
                Mini.Draw(g, w, h, t);
            }
            else if (Scene != "road")
            {
                float target = npc != null ? 0.30f : 0.42f;
                float d = target - HeroX;
                bool walking = Math.Abs(d) > 0.004f;
                if (walking) HeroX += Math.Sign(d) * Math.Min(Math.Abs(d), 0.22f * dt);
                if (npc != null) Person(g, w * 0.70f, gy, s, npc, false, Talking && speaker == npc, t);
                Person(g, w * HeroX, gy, s, "alex", true, Talking && speaker == "alex", t, walking);
            }

            if (!indoor && Scene != "dawn" && Scene != "road") Rain(g, w, h, t);
            Vignette(g, w, h);

            if (Scene == "title")
            {
                using var f = new Font("Georgia", h * 0.17f, FontStyle.Bold);
                using var f2 = new Font("Georgia", h * 0.055f, FontStyle.Italic);
                var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                using var shadow = new SolidBrush(Color.FromArgb(170, 0, 0, 0));
                using var red = new SolidBrush(Color.FromArgb(215, 168, 36, 40));
                using var gold = new SolidBrush(Color.FromArgb(240, 232, 190, 90));
                g.DrawString("MAFIA", f, shadow, w / 2f + 4, h * 0.30f + 4, fmt);
                g.DrawString("MAFIA", f, red, w / 2f, h * 0.30f, fmt);
                g.DrawString("Последний долг", f2, gold, w / 2f, h * 0.51f, fmt);
            }

            if (Flash > 0)
            {
                using var b = new SolidBrush(Color.FromArgb((int)(Math.Min(1f, Flash) * 120), 255, 235, 220));
                g.FillRectangle(b, 0, 0, w, h);
                Flash = Math.Max(0, Flash - 0.04f);
            }
            if (fade > 0)
            {
                using var b = new SolidBrush(Color.FromArgb((int)(fade * 255), 0, 0, 0));
                g.FillRectangle(b, 0, 0, w, h);
                fade = Math.Max(0, fade - 0.05f);
            }
        }

        // ---------- вспомогательное ----------
        public static void Glow(Graphics g, float x, float y, float r, Color c)
        {
            using var path = new GraphicsPath();
            path.AddEllipse(x - r, y - r, r * 2, r * 2);
            using var brush = new PathGradientBrush(path) { CenterColor = c, SurroundColors = new[] { Color.FromArgb(0, c) } };
            g.FillPath(brush, path);
        }

        private static void Gradient(Graphics g, RectangleF r, Color top, Color bottom)
        {
            if (r.Width < 1 || r.Height < 1) return;
            using var b = new LinearGradientBrush(r, top, bottom, 90f);
            g.FillRectangle(b, r);
        }

        private static void Vignette(Graphics g, int w, int h)
        {
            using var path = new GraphicsPath();
            path.AddRectangle(new Rectangle(0, 0, w, h));
            using var b = new PathGradientBrush(path)
            {
                CenterColor = Color.FromArgb(0, 0, 0, 0),
                SurroundColors = new[] { Color.FromArgb(150, 0, 0, 0) },
                FocusScales = new PointF(0.7f, 0.6f)
            };
            g.FillRectangle(b, 0, 0, w, h);
        }

        private static void Skyline(Graphics g, int w, float baseY, float minH, float maxH, int seed, Color body, bool windows, float t, float shift)
        {
            var r = new Random(seed);
            float x = -((shift % 400) + 400) % 400 - 100;
            using var wall = new SolidBrush(body);
            using var lit = new SolidBrush(Color.FromArgb(235, 225, 170, 80));
            using var dim = new SolidBrush(Color.FromArgb(150, 160, 120, 60));
            while (x < w + 100)
            {
                float bw = 50 + (float)r.NextDouble() * 70, bh = minH + (float)r.NextDouble() * (maxH - minH);
                g.FillRectangle(wall, x, baseY - bh, bw, bh + 4);
                if (windows)
                {
                    int cols = (int)(bw / 18), rows = (int)(bh / 24);
                    for (int cy = 0; cy < rows; cy++)
                        for (int cx = 0; cx < cols; cx++)
                        {
                            double on = r.NextDouble();
                            if (on > 0.42) continue;
                            bool flick = on < 0.02 && Math.Sin(t * 5 + cx * 3 + cy) > 0.6;
                            g.FillRectangle(flick ? dim : lit, x + 7 + cx * 18, baseY - bh + 10 + cy * 24, 9, 13);
                        }
                }
                x += bw + 4 + (float)r.NextDouble() * 10;
            }
        }

        private static void Rain(Graphics g, int w, int h, float t)
        {
            using var pen = new Pen(Color.FromArgb(95, 185, 205, 235), 1f);
            for (int i = 0; i < rainX.Length; i++)
            {
                float x = (((rainX[i] * w - t * 60 * (0.6f + rainS[i])) % w) + w) % w;
                float y = (rainY[i] * h + t * (650 + 350 * rainS[i])) % h;
                g.DrawLine(pen, x, y, x - 3, y + 8 + 10 * rainS[i]);
            }
        }

        // ---------- улица, порт и рассвет ----------
        private static void Outdoor(Graphics g, int w, int h, float t, bool port, bool dawn)
        {
            Gradient(g, new RectangleF(0, 0, w, h),
                dawn ? Color.FromArgb(59, 59, 107) : Color.FromArgb(7, 8, 20),
                dawn ? Color.FromArgb(240, 160, 99) : Color.FromArgb(84, 42, 64));
            float mx = w * 0.82f, my = h * 0.17f;
            if (dawn)
            {
                Glow(g, w * 0.5f, h * 0.62f, h * 0.75f, Color.FromArgb(150, 255, 200, 120));
                using var sun = new SolidBrush(Color.FromArgb(255, 226, 154));
                g.FillEllipse(sun, w * 0.5f - h * 0.08f, h * 0.60f - h * 0.08f, h * 0.16f, h * 0.16f);
            }
            else
            {
                Glow(g, mx, my, h * 0.28f, Color.FromArgb(80, 230, 225, 200));
                using (var m = new SolidBrush(Color.FromArgb(238, 236, 222))) g.FillEllipse(m, mx - 19, my - 19, 38, 38);
                for (int i = 0; i < 4; i++)
                {
                    float cx = ((i * 330 + t * 7) % (w + 500)) - 250;
                    using var c = new SolidBrush(Color.FromArgb(70, 18, 16, 30));
                    g.FillEllipse(c, cx, h * 0.05f + i * 20, 380, 56);
                }
            }

            float ground = h * 0.70f;
            Skyline(g, w, ground, h * 0.18f, h * 0.45f, 11, dawn ? Color.FromArgb(52, 40, 66) : Color.FromArgb(24, 20, 36), false, t, t * 2);
            Skyline(g, w, ground, h * 0.14f, h * 0.40f, 5, dawn ? Color.FromArgb(34, 24, 46) : Color.FromArgb(14, 11, 22), !dawn, t, t * 4);

            if (port)
            {
                float sea = h * 0.60f;
                Gradient(g, new RectangleF(0, sea, w, h - sea), Color.FromArgb(18, 34, 58), Color.FromArgb(6, 12, 22));
                using (var refl = new SolidBrush(Color.FromArgb(40, 235, 230, 200)))
                    for (int i = 0; i < 9; i++)
                    {
                        float ww = 70 - i * 6 + (float)Math.Sin(t * 2 + i) * 8;
                        g.FillRectangle(refl, mx - ww / 2, sea + 6 + i * 11, ww, 3);
                    }
                using (var wave = new Pen(Color.FromArgb(60, 140, 180, 220), 1.5f))
                    for (int row = 0; row < 6; row++)
                    {
                        var pts = Enumerable.Range(0, w / 16 + 2)
                            .Select(k => new PointF(k * 16, sea + 14 + row * 14 + (float)Math.Sin(k * 0.6 + t * 1.8 + row) * 2.5f)).ToArray();
                        g.DrawLines(wave, pts);
                    }
                using (var ship = new SolidBrush(Color.FromArgb(10, 10, 16)))
                {
                    g.FillRectangle(ship, w * 0.50f, sea - 34, 190, 36);
                    g.FillRectangle(ship, w * 0.56f, sea - 62, 50, 30);
                    g.FillRectangle(ship, w * 0.585f, sea - 82, 8, 22);
                }
                using (var crane = new Pen(Color.FromArgb(10, 10, 16), 6))
                {
                    float sway = (float)Math.Sin(t) * 3;
                    g.DrawLine(crane, w * 0.12f, sea + 6, w * 0.12f, h * 0.18f);
                    g.DrawLine(crane, w * 0.12f, h * 0.18f, w * 0.34f, h * 0.18f);
                    g.DrawLine(crane, w * 0.12f, h * 0.18f, w * 0.20f, h * 0.30f);
                    g.DrawLine(crane, w * 0.30f + sway, h * 0.18f, w * 0.30f + sway, h * 0.40f);
                }
                float dock = h * 0.76f;
                Gradient(g, new RectangleF(0, dock, w, h - dock), Color.FromArgb(52, 36, 26), Color.FromArgb(20, 13, 9));
                using (var plank = new Pen(Color.FromArgb(70, 0, 0, 0), 2))
                    for (float px = 0; px < w; px += 46) g.DrawLine(plank, px, dock, px - 30, h);
                using var crate = new SolidBrush(Color.FromArgb(84, 58, 36));
                using var crateEdge = new Pen(Color.FromArgb(40, 26, 16), 3);
                foreach (var rc in new[] { new RectangleF(w * 0.82f, dock - 46, 70, 54), new RectangleF(w * 0.90f, dock - 30, 56, 40) })
                {
                    g.FillRectangle(crate, rc);
                    g.DrawRectangle(crateEdge, rc.X, rc.Y, rc.Width, rc.Height);
                }
            }
            else
            {
                Gradient(g, new RectangleF(0, ground, w, h - ground),
                    dawn ? Color.FromArgb(70, 60, 74) : Color.FromArgb(46, 44, 54),
                    dawn ? Color.FromArgb(30, 26, 38) : Color.FromArgb(16, 15, 22));
                using (var curb = new SolidBrush(Color.FromArgb(78, 74, 86))) g.FillRectangle(curb, 0, ground, w, 7);
                using (var line = new SolidBrush(Color.FromArgb(120, 210, 200, 150)))
                    for (float lx = ((-t * 40) % 140) - 140; lx < w; lx += 140) g.FillRectangle(line, lx, h * 0.84f, 70, 4);
            }

            // фонарь с мерцанием
            float lampX = w * 0.12f, lampTop = ground - h * 0.50f;
            using (var pole = new SolidBrush(Color.FromArgb(10, 10, 14)))
            {
                g.FillRectangle(pole, lampX - 3, lampTop, 6, ground - lampTop + 8);
                g.FillRectangle(pole, lampX - 3, lampTop, 26, 5);
            }
            if (!dawn)
            {
                float flicker = 1f + 0.08f * (float)Math.Sin(t * 13) + (Math.Sin(t * 2.3) > 0.97 ? -0.4f : 0f);
                Glow(g, lampX + 22, lampTop + 10, h * 0.42f * flicker, Color.FromArgb((int)(95 * Math.Max(0.2f, flicker)), 255, 200, 120));
                using (var bulb = new SolidBrush(Color.FromArgb(255, 245, 210))) g.FillEllipse(bulb, lampX + 16, lampTop + 5, 12, 10);
                using var wet = new LinearGradientBrush(new RectangleF(lampX, ground, 50, h - ground), Color.FromArgb(70, 255, 200, 120), Color.FromArgb(0, 255, 200, 120), 90f);
                g.FillRectangle(wet, lampX + 8, ground + 4, 28, h - ground);
            }

            Gradient(g, new RectangleF(0, ground - h * 0.10f, w, h * 0.16f), Color.FromArgb(0, 120, 110, 140), Color.FromArgb(55, 120, 110, 140));
        }

        // ---------- ночная дорога для погони ----------
        private static void Road(Graphics g, int w, int h, float t)
        {
            Gradient(g, new RectangleF(0, 0, w, h), Color.FromArgb(14, 16, 20), Color.FromArgb(10, 11, 14));
            float left = w * 0.156f, width = w * 0.684f;
            Gradient(g, new RectangleF(left, 0, width, h), Color.FromArgb(44, 46, 54), Color.FromArgb(32, 34, 40));
            using (var edge = new SolidBrush(Color.FromArgb(150, 220, 215, 190)))
            {
                g.FillRectangle(edge, left, 0, 5, h);
                g.FillRectangle(edge, left + width - 5, 0, 5, h);
            }
            float period = h * 0.17f, offset = (t * h * 0.78f) % period;
            using (var dash = new SolidBrush(Color.FromArgb(220, 216, 210, 184)))
                for (float y = -period + offset; y < h; y += period)
                {
                    g.FillRectangle(dash, w * 0.385f - 3, y, 6, h * 0.08f);
                    g.FillRectangle(dash, w * 0.615f - 3, y, 6, h * 0.08f);
                }
            float lampPeriod = h * 0.33f, lampOffset = (t * h * 0.78f) % lampPeriod;
            for (float y = -lampPeriod + lampOffset; y < h + lampPeriod; y += lampPeriod)
            {
                Glow(g, w * 0.11f, y, h * 0.11f, Color.FromArgb(130, 255, 200, 120));
                Glow(g, w * 0.89f, y, h * 0.11f, Color.FromArgb(130, 255, 200, 120));
            }
        }

        // ---------- помещения ----------
        private static void Indoor(Graphics g, int w, int h, float t)
        {
            Color top, bottom;
            if (Scene == "bar") { top = Color.FromArgb(66, 26, 32); bottom = Color.FromArgb(30, 13, 17); }
            else if (Scene == "home") { top = Color.FromArgb(62, 46, 32); bottom = Color.FromArgb(30, 22, 16); }
            else if (Scene == "office") { top = Color.FromArgb(40, 52, 46); bottom = Color.FromArgb(20, 26, 24); }
            else { top = Color.FromArgb(46, 58, 66); bottom = Color.FromArgb(22, 28, 34); }
            float floor = h * 0.72f;
            Gradient(g, new RectangleF(0, 0, w, floor), top, bottom);
            using (var stripe = new SolidBrush(Color.FromArgb(22, 0, 0, 0)))
                for (float x = 0; x < w; x += 44) g.FillRectangle(stripe, x, 0, 18, floor);

            Gradient(g, new RectangleF(0, floor, w, h - floor), Color.FromArgb(78, 50, 32), Color.FromArgb(22, 14, 10));
            using (var plank = new Pen(Color.FromArgb(70, 0, 0, 0), 2))
                for (float x = -w; x < w * 2; x += 60) g.DrawLine(plank, w / 2 + (x - w / 2) * 0.55f, floor, x, h);

            if (Scene == "bar") Bar(g, w, h, t, floor);
            else if (Scene == "home") Home(g, w, h, t, floor);
            else if (Scene == "office") Office(g, w, h, floor);
            else Police(g, w, h, floor);

            // качающаяся лампа и конус света
            float lx = w * 0.5f, sway = (float)Math.Sin(t * 1.2) * 0.05f;
            float lamp = h * 0.24f, ex = lx + (float)Math.Sin(sway) * lamp, ey = (float)Math.Cos(sway) * lamp;
            using (var cord = new Pen(Color.Black, 2)) g.DrawLine(cord, lx, 0, ex, ey);
            using (var cone = new LinearGradientBrush(new RectangleF(ex - 200, ey, 400, floor - ey), Color.FromArgb(70, 255, 215, 140), Color.FromArgb(0, 255, 215, 140), 90f))
                g.FillPolygon(cone, new[] { new PointF(ex - 18, ey + 12), new PointF(ex + 18, ey + 12), new PointF(ex + 210, floor + 30), new PointF(ex - 210, floor + 30) });
            using (var shade = new SolidBrush(Color.FromArgb(40, 70, 52)))
                g.FillPolygon(shade, new[] { new PointF(ex - 12, ey - 14), new PointF(ex + 12, ey - 14), new PointF(ex + 26, ey + 12), new PointF(ex - 26, ey + 12) });
            Glow(g, ex, ey + 14, h * 0.3f, Color.FromArgb(90, 255, 205, 120));
        }

        private static void Bar(Graphics g, int w, int h, float t, float floor)
        {
            float shelf = h * 0.30f;
            using (var wood = new SolidBrush(Color.FromArgb(70, 40, 26)))
            {
                g.FillRectangle(wood, w * 0.05f, shelf, w * 0.90f, 7);
                g.FillRectangle(wood, w * 0.05f, shelf + h * 0.14f, w * 0.90f, 7);
            }
            var colors = new[] { Color.FromArgb(150, 40, 60, 20), Color.FromArgb(160, 150, 90, 30), Color.FromArgb(160, 120, 30, 40), Color.FromArgb(150, 30, 70, 90) };
            for (int i = 0; i < 18; i++)
                for (int row = 0; row < 2; row++)
                {
                    float bx = w * 0.07f + i * (w * 0.05f), by = shelf - 40 + row * h * 0.14f;
                    using var b = new SolidBrush(colors[(i + row) % 4]);
                    g.FillRectangle(b, bx, by, 14, 40);
                    g.FillRectangle(b, bx + 4, by - 12, 6, 12);
                }
            float neon = Math.Sin(t * 9) > -0.93 ? 1f : 0.25f;
            using var nf = new Font("Georgia", h * 0.075f, FontStyle.Bold | FontStyle.Italic);
            var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            for (int i = 3; i >= 0; i--)
            {
                using var nb = new SolidBrush(Color.FromArgb((int)((i == 0 ? 255 : 36) * neon), 255, 90, 130));
                g.DrawString("BELLA NOTTE", nf, nb, w / 2f + i - 1, h * 0.12f, fmt);
            }
            Gradient(g, new RectangleF(0, floor - 56, w, 56), Color.FromArgb(92, 56, 36), Color.FromArgb(44, 26, 18));
            using var edge = new SolidBrush(Color.FromArgb(150, 130, 84, 52));
            g.FillRectangle(edge, 0, floor - 60, w, 6);
        }

        private static void Home(Graphics g, int w, int h, float t, float floor)
        {
            float wx = w * 0.06f, wy = h * 0.12f, ww = w * 0.16f, wh = h * 0.38f;
            Gradient(g, new RectangleF(wx, wy, ww, wh), Color.FromArgb(14, 22, 44), Color.FromArgb(48, 36, 60));
            using (var rain = new Pen(Color.FromArgb(110, 170, 200, 240), 1))
                for (int i = 0; i < 14; i++)
                {
                    float rx = wx + 6 + (i * 37) % (ww - 12), ry = wy + ((t * 220 + i * 53) % wh);
                    g.DrawLine(rain, rx, ry, rx - 2, Math.Min(ry + 10, wy + wh));
                }
            using (var frame = new Pen(Color.FromArgb(90, 62, 40), 6))
            {
                g.DrawRectangle(frame, wx, wy, ww, wh);
                g.DrawLine(frame, wx + ww / 2, wy, wx + ww / 2, wy + wh);
            }
            for (int i = 0; i < 3; i++)
            {
                float cx = w * (0.36f + i * 0.15f), cy = h * (0.22f + (i % 2) * 0.08f), r = h * 0.075f;
                using (var rim = new SolidBrush(Color.FromArgb(108, 74, 44))) g.FillEllipse(rim, cx - r - 5, cy - r - 5, r * 2 + 10, r * 2 + 10);
                using (var face = new SolidBrush(Color.FromArgb(236, 226, 200))) g.FillEllipse(face, cx - r, cy - r, r * 2, r * 2);
                using var hand = new Pen(Color.FromArgb(30, 24, 20), 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                double sec = t * (0.4 + i * 0.1) + i;
                g.DrawLine(hand, cx, cy, cx + (float)Math.Cos(sec) * r * 0.85f, cy + (float)Math.Sin(sec) * r * 0.85f);
                g.DrawLine(hand, cx, cy, cx + (float)Math.Cos(sec / 12 + i) * r * 0.55f, cy + (float)Math.Sin(sec / 12 + i) * r * 0.55f);
            }
            Gradient(g, new RectangleF(w * 0.28f, floor - 30, w * 0.44f, 30), Color.FromArgb(104, 70, 44), Color.FromArgb(54, 34, 22));
        }

        private static void Police(Graphics g, int w, int h, float floor)
        {
            float wx = w * 0.62f, wy = h * 0.10f, ww = w * 0.28f, wh = h * 0.36f;
            Gradient(g, new RectangleF(wx, wy, ww, wh), Color.FromArgb(170, 190, 215), Color.FromArgb(70, 80, 110));
            using (var blind = new SolidBrush(Color.FromArgb(150, 30, 36, 44)))
                for (float by = wy + 4; by < wy + wh; by += 14) g.FillRectangle(blind, wx, by, ww, 8);
            using (var beams = new SolidBrush(Color.FromArgb(22, 210, 225, 255)))
                for (int i = 0; i < 4; i++)
                    g.FillPolygon(beams, new[] { new PointF(wx + 10, wy + 14 + i * 40), new PointF(wx + ww - 10, wy + 14 + i * 40), new PointF(wx + ww - 140, floor), new PointF(wx - 120, floor) });
            using (var cab = new SolidBrush(Color.FromArgb(70, 80, 88)))
                for (int i = 0; i < 3; i++)
                {
                    g.FillRectangle(cab, w * 0.05f + i * 74, h * 0.30f, 66, floor - h * 0.30f);
                    for (int d = 0; d < 3; d++) g.FillRectangle(Brushes.Black, w * 0.05f + i * 74 + 10, h * 0.34f + d * 56, 46, 3);
                }
            Gradient(g, new RectangleF(w * 0.40f, floor - 38, w * 0.34f, 38), Color.FromArgb(96, 100, 108), Color.FromArgb(46, 50, 56));
        }

        private static void Office(Graphics g, int w, int h, float floor)
        {
            using (var frame = new Pen(Color.FromArgb(120, 90, 60), 5)) g.DrawRectangle(frame, w * 0.10f, h * 0.14f, w * 0.14f, h * 0.22f);
            using (var pic = new SolidBrush(Color.FromArgb(70, 40, 50, 60))) g.FillRectangle(pic, w * 0.10f, h * 0.14f, w * 0.14f, h * 0.22f);
            Gradient(g, new RectangleF(w * 0.05f, floor - 44, w * 0.26f, 44), Color.FromArgb(92, 60, 40), Color.FromArgb(46, 30, 20));

            float sx = w * 0.60f, sy = floor - h * 0.36f, sw = w * 0.17f, sh = h * 0.36f;
            Gradient(g, new RectangleF(sx, sy, sw, sh), Color.FromArgb(104, 112, 124), Color.FromArgb(56, 62, 72));
            using (var edge = new Pen(Color.FromArgb(30, 34, 40), 4)) g.DrawRectangle(edge, sx, sy, sw, sh);
            if (SafeOpen)
            {
                using (var inner = new SolidBrush(Color.FromArgb(14, 14, 18))) g.FillRectangle(inner, sx + 10, sy + 10, sw - 20, sh - 20);
                using (var book = new SolidBrush(Color.FromArgb(138, 47, 53))) g.FillRectangle(book, sx + sw * 0.22f, sy + sh * 0.45f, sw * 0.56f, sh * 0.34f);
                using (var gold = new SolidBrush(Color.FromArgb(232, 180, 76))) g.FillRectangle(gold, sx + sw * 0.26f, sy + sh * 0.52f, sw * 0.48f, 3);
            }
            else
            {
                float cx = sx + sw / 2, cy = sy + sh / 2, r = Math.Min(sw, sh) * 0.28f;
                using (var dial = new SolidBrush(Color.FromArgb(34, 38, 46))) g.FillEllipse(dial, cx - r, cy - r, r * 2, r * 2);
                using (var ring = new Pen(Color.FromArgb(150, 160, 170), 2)) g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
                using var pointer = new Pen(Color.FromArgb(232, 180, 76), 4) { EndCap = LineCap.Round };
                g.DrawLine(pointer, cx, cy, cx + (float)Math.Sin(SafeDial) * r * 0.9f, cy - (float)Math.Cos(SafeDial) * r * 0.9f);
            }
        }

        // ---------- персонажи ----------
        private static void Leg(Graphics g, float x, float y, float angle)
        {
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(angle);
            using (var b = new SolidBrush(Color.FromArgb(22, 22, 30))) g.FillRectangle(b, -7, 0, 14, 68);
            using (var b = new SolidBrush(Color.FromArgb(10, 10, 12))) g.FillEllipse(b, -9, 63, 26, 11);
            g.Restore(st);
        }

        public static void Person(Graphics g, float x, float gy, float s, string key, bool faceRight, bool talking, float t, bool walking = false)
        {
            Color coat, coat2, hat, hair, skin = Color.FromArgb(226, 176, 142);
            bool fedora = false, cap = false, longHair = false, bald = false;
            Color tie = Color.FromArgb(40, 40, 50);
            switch (key)
            {
                case "viktor": coat = Color.FromArgb(24, 24, 30); coat2 = Color.FromArgb(52, 52, 62); hat = Color.FromArgb(20, 20, 24); hair = Color.FromArgb(150, 150, 156); fedora = true; tie = Color.FromArgb(160, 30, 40); break;
                case "marco": coat = Color.FromArgb(70, 40, 84); coat2 = Color.FromArgb(104, 70, 120); hat = Color.FromArgb(26, 20, 24); hair = Color.FromArgb(24, 18, 16); fedora = true; break;
                case "sofia": coat = Color.FromArgb(40, 92, 108); coat2 = Color.FromArgb(76, 140, 156); hat = coat; hair = Color.FromArgb(40, 24, 18); longHair = true; break;
                case "tony": coat = Color.FromArgb(214, 210, 200); coat2 = Color.FromArgb(246, 242, 232); hat = coat; hair = skin; bald = true; break;
                case "mom": coat = Color.FromArgb(122, 79, 102); coat2 = Color.FromArgb(160, 112, 136); hat = coat; hair = Color.FromArgb(107, 70, 54); longHair = true; break;
                case "guard": coat = Color.FromArgb(32, 48, 72); coat2 = Color.FromArgb(60, 84, 120); hat = Color.FromArgb(20, 28, 44); hair = Color.FromArgb(30, 24, 20); cap = true; break;
                default: coat = Color.FromArgb(96, 76, 58); coat2 = Color.FromArgb(138, 112, 84); hat = Color.FromArgb(46, 38, 32); hair = Color.FromArgb(46, 30, 22); cap = true; break;
            }

            float talk = talking ? (float)Math.Sin(t * 14) : 0f;
            float bob = talking ? Math.Abs((float)Math.Sin(t * 7)) * 2f : 0f;
            float breathe = walking ? 0f : (float)Math.Sin(t * 2 + x * 0.01f) * 1.3f;
            bool blink = (t + x * 0.01f) % 4f < 0.12f;

            var saved = g.Save();
            g.TranslateTransform(x, gy - bob);
            g.ScaleTransform(faceRight ? s : -s, s);

            using (var sh = new SolidBrush(Color.FromArgb(100, 0, 0, 0))) g.FillEllipse(sh, -42, -7 + bob / s, 84, 14);

            float swing = walking ? (float)Math.Sin(t * 10) * 16f : 0f;
            Leg(g, -10, -74, swing);
            Leg(g, 10, -74, -swing);

            DrawArm(g, -24, -124 + breathe, 8, coat, skin);

            var torso = new[] { new PointF(-27, -72), new PointF(27, -72), new PointF(23, -128 + breathe), new PointF(-23, -128 + breathe) };
            using (var tb = new LinearGradientBrush(new RectangleF(-27, -130, 54, 60), coat2, coat, 0f)) g.FillPolygon(tb, torso);
            using (var shirt = new SolidBrush(Color.FromArgb(236, 234, 228))) g.FillPolygon(shirt, new[] { new PointF(-8, -128 + breathe), new PointF(8, -128 + breathe), new PointF(0, -100) });
            using (var tb2 = new SolidBrush(tie)) g.FillPolygon(tb2, new[] { new PointF(-2.5f, -120 + breathe), new PointF(2.5f, -120 + breathe), new PointF(3.5f, -94), new PointF(0, -88), new PointF(-3.5f, -94) });
            using (var lapel = new Pen(Color.FromArgb(70, 0, 0, 0), 2))
            {
                g.DrawLine(lapel, -8, -128 + breathe, -3, -90);
                g.DrawLine(lapel, 8, -128 + breathe, 3, -90);
            }

            using (var neck = new SolidBrush(Color.FromArgb(200, 150, 118))) g.FillRectangle(neck, -5, -135 + breathe, 10, 10);
            if (longHair) using (var back = new SolidBrush(hair)) g.FillEllipse(back, -17, -166 + breathe, 34, 50);
            using (var head = new LinearGradientBrush(new RectangleF(-14, -162 + breathe, 28, 36), Color.FromArgb(240, 196, 160), Color.FromArgb(196, 148, 116), 0f))
                g.FillEllipse(head, -14, -162 + breathe, 28, 36);
            using (var ear = new SolidBrush(Color.FromArgb(206, 156, 124))) g.FillEllipse(ear, -16, -148 + breathe, 5, 9);

            if (!bald && !fedora && !cap)
                using (var hb = new SolidBrush(hair)) g.FillPie(hb, -15, -166 + breathe, 30, 26, 180, 180);
            if (fedora)
            {
                using (var hb = new SolidBrush(hat))
                {
                    g.FillEllipse(hb, -25, -156 + breathe, 50, 10);
                    g.FillRectangle(hb, -14, -178 + breathe, 28, 24);
                    g.FillEllipse(hb, -14, -182 + breathe, 28, 10);
                }
                using (var band = new SolidBrush(Color.FromArgb(120, 150, 30, 36))) g.FillRectangle(band, -14, -160 + breathe, 28, 5);
            }
            if (cap)
            {
                using var hb = new SolidBrush(hat);
                g.FillPie(hb, -15, -168 + breathe, 30, 26, 180, 180);
                g.FillEllipse(hb, 2, -154 + breathe, 20, 5);
            }

            float ey = -146 + breathe;
            using (var eye = new SolidBrush(Color.FromArgb(20, 16, 14)))
            {
                g.FillEllipse(eye, 2, ey, 4, blink ? 1 : 4);
                g.FillEllipse(eye, 9, ey, 4, blink ? 1 : 4);
            }
            using (var brow = new Pen(Color.FromArgb(80, 40, 30, 24), 1.6f))
            {
                g.DrawLine(brow, 1, ey - 3, 7, ey - 4 + talk);
                g.DrawLine(brow, 8, ey - 4 + talk, 14, ey - 3);
            }
            using (var nose = new Pen(Color.FromArgb(120, 150, 100, 80), 1.5f)) g.DrawLine(nose, 8, ey + 3, 10, ey + 9);
            using (var mouth = new SolidBrush(Color.FromArgb(120, 60, 50)))
            using (var mouthLine = new Pen(Color.FromArgb(150, 90, 60, 52), 1.6f))
            {
                if (talking) g.FillEllipse(mouth, 4, ey + 13, 8, 2 + 5 * Math.Abs(talk));
                else g.DrawLine(mouthLine, 4, ey + 14, 12, ey + 14);
            }

            var st2 = g.Save();
            g.TranslateTransform(24, -124 + breathe);
            g.RotateTransform(-6 + talk * 16);
            DrawArm(g, 0, 0, 0, coat, skin);
            g.Restore(st2);

            g.Restore(saved);
        }

        private static void DrawArm(Graphics g, float x, float y, float angle, Color sleeve, Color skin)
        {
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(angle);
            using (var arm = new SolidBrush(sleeve)) g.FillRectangle(arm, -6, 0, 12, 50);
            using (var hand = new SolidBrush(skin)) g.FillEllipse(hand, -5, 47, 10, 11);
            g.Restore(st);
        }
    }
}
