using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MafiaLife
{
    // ===================== ХОД СЮЖЕТА И МИНИ-ИГРЫ =====================
    public sealed class Engine
    {
        private readonly MainForm ui;
        private readonly List<Step> queue = new List<Step>();
        private readonly Random rng = new Random();
        private IMini? mini;
        private bool paused;

        public GameState S = new GameState();

        public Engine(MainForm ui) { this.ui = ui; }

        private bool Easy => ui.Opt.Easy;

        public bool InMini => mini != null;
        public bool InSafe => mini is SafeMini;
        public bool InSneak => mini is SneakMini;
        public bool InDrive => mini is DriveMini;

        public bool Paused
        {
            get => paused;
            set
            {
                paused = value;
                if (value)
                {
                    if (mini is SneakMini sm) sm.Hold = false;
                    if (mini is DriveMini dm) dm.Key = 0;
                }
            }
        }

        private static string Name(string who) => who switch
        {
            "a" => "Алекс",
            "v" => "Виктор Риччи",
            "m" => "Марко Беллини",
            "s" => "Детектив София Кларк",
            "t" => "Бармен Тони",
            "r" => "Мама",
            _ => ""
        };

        private void SetMini(IMini? m)
        {
            mini = m;
            Scenery.Mini = m;
        }

        public void Abort()
        {
            Paused = false;
            SetMini(null);
            queue.Clear();
        }

        public void NewGame()
        {
            S = new GameState();
            SetMini(null);
            StartChapter(0);
        }

        public void Continue(GameState state)
        {
            S = state;
            SetMini(null);
            StartChapter(S.Chapter);
        }

        public void Update(float dt)
        {
            if (paused || mini == null) return;
            mini.Update(dt);
        }

        // ---------- ввод для мини-игр ----------
        public void SetHold(bool value)
        {
            if (mini is SneakMini m && !paused) m.Hold = value;
        }

        public void SetDriveKey(int key)
        {
            if (mini is DriveMini m && !paused) m.Key = key;
        }

        public void SetDriveX(float x)
        {
            if (mini is DriveMini m && !paused) m.X = Math.Max(190f, Math.Min(770f, x));
        }

        public void Turn()
        {
            if (!(mini is SafeMini m) || paused) return;
            if (m.Pos >= 0.41f && m.Pos <= 0.59f)
            {
                m.Hits++;
                Sfx.Beep(880, 150);
                ui.SetHint($"Щелчок! {m.Hits} из 3");
            }
            else
            {
                Sfx.Beep(110, 200);
                m.Hits = Math.Max(0, m.Hits - 1);
                ui.SetHint("Мимо. Замок сбросил один щелчок.");
            }
            if (m.Hits >= 3)
            {
                SetMini(null);
                Scenery.SafeOpen = true;
                Scenery.Flash = 1f;
                Advance();
            }
        }

        // ---------- главы ----------
        public void StartChapter(int n)
        {
            S.Chapter = n;
            queue.Clear();
            queue.AddRange(Story.Chapters[n].Steps);
            Scenery.Reset("street");
            Scenery.Speak(null);
            ui.SetToast("");
            Db.SaveGame(S);
            ui.Say($"Глава {n + 1} из {Story.Chapters.Length}", Story.Chapters[n].Title, Next(Advance));
        }

        private static ChoiceItem[] Next(Action action) => new[] { new ChoiceItem("Дальше", action, false, true) };

        private void Advance()
        {
            if (queue.Count == 0)
            {
                if (S.Chapter + 1 < Story.Chapters.Length) StartChapter(S.Chapter + 1);
                else Ending("Один против всех");
                return;
            }

            Step step = queue[0];
            queue.RemoveAt(0);

            switch (step)
            {
                case SayStep say:
                    Scenery.Speak(say.Who == "n" ? null : say.Who);
                    ui.Say(Name(say.Who), say.Text, Next(() => { ui.SetToast(""); Advance(); }));
                    break;

                case GoStep go:
                    Scenery.SetScene(go.Place);
                    Scenery.SetNpc(go.Npc);
                    Advance();
                    break;

                case ApplyStep ap:
                    Apply(ap.Fx);
                    Advance();
                    break;

                case IfStep f:
                    queue.InsertRange(0, f.Test(S) ? f.Then : f.Other);
                    Advance();
                    break;

                case PickStep p:
                    ShowChoice(p.Options);
                    break;

                case SafeStep sf:
                    Scenery.Speak(null);
                    ui.Say(sf.Title, "Не спеши. Слушай замок.",
                        new[] { new ChoiceItem("Взяться за замок", () => StartSafe(sf)) });
                    break;

                case DriveStep dr:
                    Scenery.Speak(null);
                    ui.Say(dr.Title, "Объезжай машины и продержись, пока шкала наверху не заполнится.",
                        new[] { new ChoiceItem("Жать на газ", () => StartDrive(dr)) });
                    break;

                case SneakStep sn:
                    Scenery.Speak(null);
                    ui.Say(sn.Title, "Иди, пока лампочка над охранником зелёная. Жёлтая значит: сейчас обернётся. На красной замри.",
                        new[] { new ChoiceItem("Двинуться вперёд", () => StartSneak(sn)) });
                    break;
            }
        }

        private void Apply(Fx f)
        {
            S.Money += f.Money;
            S.V += f.V;
            S.M += f.M;
            S.S += f.S;
            S.Rep += f.Rep;
            S.Heat += f.Heat;
            if (f.Clue != null && !S.Clues.Contains(f.Clue))
            {
                S.Clues.Add(f.Clue);
                ui.SetToast("Новая улика: " + f.Clue);
                Sfx.Beep(660, 200, "sine");
            }
            if (f.Flag != null && !S.Flags.Contains(f.Flag)) S.Flags.Add(f.Flag);
        }

        private void ShowChoice(Option[] options)
        {
            Scenery.Speak(null);
            var items = options.Select(o =>
            {
                bool open = o.Cond == null || o.Cond(S);
                string label = open ? o.Text : $"{o.Text} (закрыто: {o.Need})";
                return new ChoiceItem(label, () => Choose(o), !open);
            }).ToList();
            ui.Say("Ваш выбор", "Что сделает Алекс?", items);
        }

        private void Choose(Option o)
        {
            ui.SetToast("");
            Apply(o.Fx);
            if (o.Fx.End != null)
            {
                Ending(o.Fx.End);
                return;
            }
            queue.InsertRange(0, o.Then);
            Advance();
        }

        private void Finish(Step[] win, Step[] lose, bool won)
        {
            SetMini(null);
            queue.InsertRange(0, won ? win : lose);
            Advance();
        }

        // ---------- концовки ----------
        private int CalcScore()
        {
            int score = S.Rep * 30 + S.Money / 10 + S.Clues.Count * 50 + Math.Max(0, S.V) * 5 +
                        Math.Max(0, S.S) * 5 + Math.Max(0, S.M) * 2 - S.Heat * 20 + 300;
            if (!Easy) score += 100;
            return Math.Max(0, score);
        }

        private void Ending(string choice)
        {
            string title = choice;
            if (choice == "court")
            {
                int proof = S.Clues.Count - (S.Has("lostPages") ? 1 : 0);
                title = S.Has("truth") && S.Has("ally") && proof >= 5 ? "Последний приговор" : "Опоздавшая правда";
            }

            int score = CalcScore();
            Db.AddRecord(score, title);
            Db.DeleteSave();

            SetMini(null);
            Scenery.Reset("dawn");
            Scenery.Speak(null);
            ui.SetToast("");
            ui.EndSession();

            string text = $"{Story.EndingText[title]}\n\nОчки: {score}.  Улик собрано: {S.Clues.Count}.  Результат записан в таблицу рекордов.";
            ui.Say("Концовка: " + title, text, new[]
            {
                new ChoiceItem("Сыграть ещё раз", ui.StartNewGame),
                new ChoiceItem("Главное меню", ui.MainMenu)
            });
        }

        // ---------- мини-игра «Сейф» ----------
        private void StartSafe(SafeStep step)
        {
            bool easy = step.Easy(S);
            SetMini(new SafeMini(easy ? 1.8f : 3f) { });
            ((SafeMini)mini!).Speed *= Easy ? 0.7f : 1f;
            ui.Say(step.Title, easy ? "Ты помнишь письмо и крутишь диск не спеша." : "Руки дрожат, диск крутится слишком быстро.",
                new[] { new ChoiceItem("Повернуть диск", Turn) }, "Нажмите кнопку или пробел, когда белая стрелка в зелёной зоне.");
        }

        private sealed class SafeMini : IMini
        {
            public float Pos, Time, Speed;
            public int Hits;

            public SafeMini(float speed) { Speed = speed; }

            public void Update(float dt)
            {
                Time += dt * Speed;
                Pos = (float)((Math.Sin(Time) + 1) / 2);
            }

            public void Draw(Graphics g, int w, int h, float t)
            {
                Scenery.SafeDial = Pos * 9f;
                Scenery.Person(g, w * Scenery.HeroX, Scenery.GroundY(h), h / 340f, "alex", true, false, t);
                var st = g.Save();
                g.ScaleTransform(w / 960f, h / 540f);
                using (var back = new SolidBrush(Color.FromArgb(58, 45, 51))) g.FillRectangle(back, 230, 60, 500, 26);
                using (var zone = new SolidBrush(Color.FromArgb(79, 157, 105))) g.FillRectangle(zone, 230 + 500 * 0.41f, 60, 500 * 0.18f, 26);
                g.FillRectangle(Brushes.White, 228 + 500 * Pos, 52, 5, 42);
                for (int i = 0; i < 3; i++)
                    using (var dot = new SolidBrush(i < Hits ? Color.FromArgb(232, 180, 76) : Color.FromArgb(90, 66, 76)))
                        g.FillEllipse(dot, 435 + i * 35, 108, 20, 20);
                g.Restore(st);
            }
        }

        // ---------- мини-игра «Погоня» ----------
        private void StartDrive(DriveStep step)
        {
            int lives = Easy ? 5 : 3;
            SetMini(new DriveMini(this, step, lives, Easy ? 260f : 330f));
            ui.Say(step.Title, "Держись!", Array.Empty<ChoiceItem>(), "Ведите машину мышью по сцене или стрелками ← →.");
        }

        private sealed class Car { public float X, Y; public bool Hit; }

        private sealed class DriveMini : IMini
        {
            private readonly Engine e;
            private readonly DriveStep step;
            private readonly float speed;
            private readonly List<Car> cars = new List<Car>();
            private float spawn, hurt;
            private int lane = -1;
            private readonly int max;

            public float X = 480f, Progress;
            public int Lives, Key;

            public DriveMini(Engine e, DriveStep step, int lives, float speed)
            {
                this.e = e; this.step = step; this.speed = speed;
                Lives = lives; max = lives;
            }

            public void Update(float dt)
            {
                X = Math.Max(190f, Math.Min(770f, X + Key * 420f * dt));
                Progress += dt / 22f;
                spawn -= dt;
                hurt -= dt;
                if (spawn <= 0)
                {
                    spawn = 0.95f;
                    lane = (lane + 1 + e.rng.Next(2)) % 3;
                    cars.Add(new Car { X = 260 + lane * 220, Y = -80 });
                }
                foreach (Car c in cars)
                {
                    c.Y += speed * dt;
                    if (!c.Hit && hurt <= 0 && Math.Abs(c.X - X) < 66 && Math.Abs(c.Y - 450) < 115)
                    {
                        c.Hit = true;
                        Lives--;
                        hurt = 1f;
                        Scenery.Flash = 0.8f;
                        Sfx.Beep(80, 400, "saw");
                    }
                }
                cars.RemoveAll(c => c.Y >= 620);
                if (Lives <= 0 || Progress >= 1f) e.Finish(step.Win, step.Lose, Lives > 0);
            }

            public void Draw(Graphics g, int w, int h, float t)
            {
                var st = g.Save();
                g.ScaleTransform(w / 960f, h / 540f);
                foreach (Car c in cars) DrawCar(g, c.X, c.Y, Color.FromArgb(123, 135, 150));
                if (hurt <= 0 || Math.Sin(t * 30) > 0) DrawCar(g, X, 450, Color.FromArgb(168, 50, 62));
                bool red = Math.Sin(t * 14) > 0;
                Scenery.Glow(g, 480, 590, 240, red ? Color.FromArgb(90, 255, 60, 60) : Color.FromArgb(90, 70, 110, 255));
                Hud(g, Progress, Lives, max);
                g.Restore(st);
            }

            private static void DrawCar(Graphics g, float x, float y, Color color)
            {
                using (var body = new SolidBrush(color)) g.FillRectangle(body, x - 34, y - 60, 68, 120);
                using (var glass = new SolidBrush(Color.FromArgb(27, 36, 48)))
                {
                    g.FillRectangle(glass, x - 26, y - 30, 52, 28);
                    g.FillRectangle(glass, x - 26, y + 24, 52, 18);
                }
                using (var shine = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillRectangle(shine, x - 34, y - 60, 12, 120);
                using (var wheel = new SolidBrush(Color.FromArgb(8, 8, 10)))
                    foreach (float dx in new[] { -40f, 32f })
                        foreach (float dy in new[] { -46f, 22f })
                            g.FillRectangle(wheel, x + dx, y + dy, 8, 26);
            }
        }

        // Шкала прогресса и «жизни» в логических координатах 960x540
        private static void Hud(Graphics g, float progress, int lives, int max)
        {
            using (var back = new SolidBrush(Color.FromArgb(68, 68, 68))) g.FillRectangle(back, 280, 20, 400, 14);
            using (var fill = new SolidBrush(Color.FromArgb(232, 180, 76))) g.FillRectangle(fill, 280, 20, 400 * Math.Max(0f, Math.Min(1f, progress)), 14);
            for (int i = 0; i < max; i++)
                using (var dot = new SolidBrush(i < lives ? Color.FromArgb(224, 80, 92) : Color.FromArgb(68, 68, 68)))
                    g.FillEllipse(dot, 40 + i * 30, 20, 20, 20);
        }

        // ---------- мини-игра «Скрытность» ----------
        private void StartSneak(SneakStep step)
        {
            int lives = Easy ? 5 : 3;
            SetMini(new SneakMini(this, step, lives, Easy ? 1f : 0.6f));
            ui.Say(step.Title, "Тише...", Array.Empty<ChoiceItem>(),
                "Удерживайте кнопку мыши на сцене или пробел, чтобы идти. Отпустите, чтобы замереть.");
        }

        private sealed class SneakMini : IMini
        {
            private readonly Engine e;
            private readonly SneakStep step;
            private readonly float warning;
            private readonly int max;
            private int phase;          // 0 смотрит в сторону, 1 предупреждение, 2 смотрит на героя
            private float timer = 2f;
            private bool caught;

            public bool Hold;
            public float Progress;
            public int Lives;

            public SneakMini(Engine e, SneakStep step, int lives, float warning)
            {
                this.e = e; this.step = step; this.warning = warning;
                Lives = lives; max = lives;
            }

            public void Update(float dt)
            {
                timer -= dt;
                if (timer <= 0)
                {
                    phase = (phase + 1) % 3;
                    timer = phase == 0 ? 1.4f + (float)e.rng.NextDouble() * 1.6f : phase == 1 ? warning : 1.3f;
                    caught = false;
                    if (phase == 2) Sfx.Beep(200, 150);
                }
                if (Hold) Progress += dt / 9f;
                if (phase == 2 && Hold && !caught)
                {
                    caught = true;
                    Lives--;
                    Progress = Math.Max(0f, Progress - 0.2f);
                    Scenery.Flash = 0.8f;
                    Sfx.Beep(80, 400, "saw");
                }
                if (Lives <= 0 || Progress >= 1f) e.Finish(step.Win, step.Lose, Lives > 0);
            }

            public void Draw(Graphics g, int w, int h, float t)
            {
                float s = h / 340f, gy = Scenery.GroundY(h);
                float heroX = w * (80f + Progress * 560f) / 960f, guardX = w * 810f / 960f;
                Scenery.Person(g, heroX, gy, s, "alex", true, false, t, Hold);
                Scenery.Person(g, guardX, gy, s, "guard", phase != 2, false, t);

                var st = g.Save();
                g.ScaleTransform(w / 960f, h / 540f);
                if (phase == 2)
                    using (var cone = new SolidBrush(Color.FromArgb(56, 255, 230, 150)))
                        g.FillPolygon(cone, new[] { new PointF(790, 350), new PointF(0, 300), new PointF(0, 500) });
                Color lamp = phase == 0 ? Color.FromArgb(79, 157, 105) : phase == 1 ? Color.FromArgb(232, 180, 76) : Color.FromArgb(224, 80, 92);
                Scenery.Glow(g, 810, 270, 50, Color.FromArgb(110, lamp));
                using (var b = new SolidBrush(lamp)) g.FillEllipse(b, 788, 248, 44, 44);
                Hud(g, Progress, Lives, max);
                g.Restore(st);
            }
        }
    }
}
