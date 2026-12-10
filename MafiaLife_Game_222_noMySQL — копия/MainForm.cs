using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MafiaLife
{
    public sealed record ChoiceItem(string Label, Action Act, bool Locked = false, bool Next = false);

    // ===================== КНОПКА В СТИЛЕ ИГРЫ =====================
    public sealed class GButton : Button
    {
        private bool hover;
        public bool Locked;
        public bool Primary;
        public Action? OnActivate;

        public GButton()
        {
            SetStyle(ControlStyles.Selectable, false);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 1;
            UseVisualStyleBackColor = false;
            Font = new Font("Georgia", 12f);
            TextAlign = ContentAlignment.MiddleLeft;
            Padding = new Padding(12, 0, 8, 0);
            Height = 42;
            Margin = new Padding(0, 0, 0, 7);
            Cursor = Cursors.Hand;
            MouseEnter += (s, e) => { hover = true; Paint2(); };
            MouseLeave += (s, e) => { hover = false; Paint2(); };
            Paint2();
        }

        public void Paint2()
        {
            BackColor = Locked ? Color.FromArgb(24, 17, 21) : hover ? Color.FromArgb(46, 31, 39) : MainForm.CPanel;
            ForeColor = Locked ? Color.FromArgb(120, 110, 114) : Primary ? MainForm.CLamp : MainForm.CFg;
            FlatAppearance.BorderColor = !Locked && hover ? MainForm.CLamp : MainForm.CLine;
            FlatAppearance.MouseOverBackColor = BackColor;
            FlatAppearance.MouseDownBackColor = Color.FromArgb(60, 40, 50);
        }
    }

    // ===================== ПАНЕЛЬ СО СЦЕНОЙ 16:9 =====================
    public sealed class ScenePanel : Panel
    {
        private float offsetX, viewW, viewH;
        public event Action<float>? PointerMoved;
        public event Action<bool>? PointerHold;

        public ScenePanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.Black;
        }

        private void Measure()
        {
            viewH = Math.Max(1f, Math.Min(Height, Width * 9f / 16f));
            viewW = viewH * 16f / 9f;
            offsetX = (Width - viewW) / 2f;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Measure();
            e.Graphics.TranslateTransform(offsetX, 0);
            e.Graphics.SetClip(new RectangleF(0, 0, viewW, viewH));
            Scenery.Draw(e.Graphics, (int)viewW, (int)viewH);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Measure();
            PointerMoved?.Invoke((e.X - offsetX) / viewW * 960f);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) PointerHold?.Invoke(true);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            PointerHold?.Invoke(false);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            PointerHold?.Invoke(false);
        }
    }

    // ===================== ГЛАВНОЕ ОКНО =====================
    public sealed class MainForm : Form
    {
        // Палитра игры
        public static readonly Color CBg = Color.FromArgb(17, 12, 16);
        public static readonly Color CPanel = Color.FromArgb(34, 22, 29);
        public static readonly Color CLine = Color.FromArgb(82, 50, 63);
        public static readonly Color CFg = Color.FromArgb(241, 233, 228);
        public static readonly Color CDim = Color.FromArgb(176, 156, 162);
        public static readonly Color CLamp = Color.FromArgb(232, 180, 76);
        public static readonly Color CGreen = Color.FromArgb(127, 211, 154);
        public static readonly Color CRed = Color.FromArgb(255, 107, 94);

        public PlayerOptions Opt = new PlayerOptions();

        private readonly Engine engine;
        private readonly ScenePanel scene = new ScenePanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        private readonly Label lblTitle = new Label();
        private readonly GButton btnMenu = new GButton();
        private readonly TableLayoutPanel story = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        private readonly Label lblName = new Label(), lblText = new Label(), lblToast = new Label(), lblHint = new Label();
        private readonly FlowLayoutPanel choices = new FlowLayoutPanel();
        private readonly Panel menuPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = CBg, Visible = false };
        private readonly FlowLayoutPanel menuColumn = new FlowLayoutPanel();

        private readonly List<GButton> storyNav = new List<GButton>();
        private readonly List<GButton> menuNav = new List<GButton>();
        private List<GButton> CurrentNav => menuPanel.Visible ? menuNav : storyNav;
        private readonly HashSet<Keys> down = new HashSet<Keys>();
        private readonly Stopwatch watch = Stopwatch.StartNew();
        private float lastTick;
        private string fullText = "";
        private float reveal;
        private int shown = -1;
        private long builtAt;
        private Action? submit;
        private Action? escAction;
        private bool pauseOpen;
        private bool gameActive;
        private bool errorShown;

        public MainForm()
        {
            Text = "MAFIA: Последний долг";
            BackColor = CBg;
            ForeColor = CFg;
            Font = new Font("Georgia", 11f);
            KeyPreview = true;
            DoubleBuffered = true;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
            ClientSize = new Size(Math.Min(1040, area.Width - 40), Math.Min(940, area.Height - 80));
            MinimumSize = new Size(760, 620);

            engine = new Engine(this);
            BuildLayout();

            scene.PointerMoved += x => engine.SetDriveX(x);
            scene.PointerHold += v => engine.SetHold(v);
            Db.OnError = ShowDbError;

            var timer = new System.Windows.Forms.Timer { Interval = 33 };
            timer.Tick += (s, e) => Tick();
            timer.Start();

            Deactivate += (s, e) =>
            {
                down.Clear();
                engine.SetHold(false);
                engine.SetDriveKey(0);
                if (gameActive && !pauseOpen && engine.InMini) OpenPause();
            };
            KeyUp += OnKeyUpHandler;
            Shown += (s, e) => StartUp();
        }

        // ---------- разметка ----------
        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = CBg, Margin = Padding.Empty };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 48));

            var bar = new Panel { Dock = DockStyle.Fill, BackColor = CBg, Margin = Padding.Empty };
            lblTitle.Text = "MAFIA: Последний долг";
            lblTitle.ForeColor = CLamp;
            lblTitle.Font = new Font("Georgia", 13f, FontStyle.Bold);
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(16, 11);
            btnMenu.Text = "Меню (Esc)";
            btnMenu.Width = 150;
            btnMenu.Height = 32;
            btnMenu.Margin = Padding.Empty;
            btnMenu.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnMenu.Location = new Point(bar.Width - 166, 6);
            btnMenu.Visible = false;
            btnMenu.Click += (s, e) => { if (gameActive) { if (pauseOpen) HandleEscape(); else OpenPause(); } };
            bar.Controls.Add(lblTitle);
            bar.Controls.Add(btnMenu);
            bar.Resize += (s, e) => btnMenu.Left = bar.Width - btnMenu.Width - 16;

            // Нижняя часть: история (текст и кнопки ответов)
            story.ColumnCount = 1;
            story.RowCount = 5;
            story.Padding = new Padding(18, 0, 18, 4);
            story.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            story.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            story.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
            story.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            story.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            story.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));

            lblName.Dock = DockStyle.Fill; lblName.ForeColor = CLamp; lblName.Font = new Font("Georgia", 13f, FontStyle.Bold);
            lblName.TextAlign = ContentAlignment.BottomLeft; lblName.Margin = Padding.Empty;
            lblText.Dock = DockStyle.Fill; lblText.ForeColor = CFg; lblText.Font = new Font("Georgia", 14f);
            lblText.Margin = Padding.Empty; lblText.Cursor = Cursors.Hand;
            lblText.Click += (s, e) => reveal = fullText.Length;
            lblToast.Dock = DockStyle.Fill; lblToast.ForeColor = CGreen; lblToast.Font = new Font("Georgia", 11f);
            lblToast.TextAlign = ContentAlignment.MiddleLeft; lblToast.Margin = Padding.Empty;
            lblHint.Dock = DockStyle.Fill; lblHint.ForeColor = CDim; lblHint.Font = new Font("Georgia", 10f);
            lblHint.TextAlign = ContentAlignment.MiddleLeft; lblHint.Margin = Padding.Empty;
            choices.Dock = DockStyle.Fill; choices.FlowDirection = FlowDirection.TopDown; choices.WrapContents = false;
            choices.AutoScroll = true; choices.Margin = Padding.Empty; choices.Padding = Padding.Empty;
            choices.Resize += (s, e) => ResizeButtons(choices);

            story.Controls.Add(lblName, 0, 0);
            story.Controls.Add(lblText, 0, 1);
            story.Controls.Add(lblToast, 0, 2);
            story.Controls.Add(choices, 0, 3);
            story.Controls.Add(lblHint, 0, 4);

            // Меню: колонка по центру
            menuColumn.FlowDirection = FlowDirection.TopDown;
            menuColumn.WrapContents = false;
            menuColumn.AutoSize = true;
            menuColumn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            menuColumn.Padding = new Padding(0, 6, 0, 16);
            menuPanel.Controls.Add(menuColumn);
            menuPanel.Resize += (s, e) => CenterMenu();

            var lower = new Panel { Dock = DockStyle.Fill, BackColor = CBg, Margin = Padding.Empty };
            lower.Controls.Add(story);
            lower.Controls.Add(menuPanel);

            root.Controls.Add(bar, 0, 0);
            root.Controls.Add(scene, 0, 1);
            root.Controls.Add(lower, 0, 2);
            Controls.Add(root);
        }

        private void CenterMenu() => menuColumn.Left = Math.Max(0, (menuPanel.ClientSize.Width - menuColumn.Width) / 2);

        private void ResizeButtons(FlowLayoutPanel panel)
        {
            int width = Math.Max(200, panel.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 6);
            foreach (Control c in panel.Controls) c.Width = width;
        }

        // ---------- обновление кадра ----------
        private void Tick()
        {
            float now = (float)watch.Elapsed.TotalSeconds;
            float dt = Math.Min(0.05f, now - lastTick);
            lastTick = now;

            engine.Update(dt);

            if (reveal < fullText.Length) reveal += dt * (Opt.Fast ? 9999f : 60f);
            int count = Math.Min(fullText.Length, (int)reveal);
            if (count != shown)
            {
                shown = count;
                lblText.Text = fullText.Substring(0, count);
            }
            Scenery.Talking = count < fullText.Length;
            scene.Invalidate();
        }

        // ---------- вывод истории ----------
        public void SetToast(string text) => lblToast.Text = text;
        public void SetHint(string text) => lblHint.Text = text;

        public void Say(string name, string text, IList<ChoiceItem> items, string hint = "")
        {
            ShowStoryPanel();
            lblName.Text = name;
            fullText = text;
            reveal = Opt.Fast ? text.Length : 0f;
            shown = -1;
            lblHint.Text = hint;

            choices.SuspendLayout();
            choices.Controls.Clear();
            storyNav.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                ChoiceItem item = items[i];
                var b = new GButton
                {
                    Text = item.Next ? "Дальше   [Enter]" : $"{i + 1}. {item.Label}",
                    Locked = item.Locked,
                    Primary = item.Next,
                    OnActivate = item.Act
                };
                b.Paint2();
                b.Click += (s, e) => Activate(b);
                choices.Controls.Add(b);
                storyNav.Add(b);
            }
            ResizeButtons(choices);
            choices.ResumeLayout();
            builtAt = Environment.TickCount64;
        }

        // Нажатие игнорируется, если кнопки только что сменились (защита от двойного клика)
        private void Activate(GButton b)
        {
            if (Environment.TickCount64 - builtAt < 220) return;
            if (b.Locked) { Sfx.Beep(110, 120); return; }
            Sfx.Beep(520, 40, "sine");
            b.OnActivate?.Invoke();
        }

        private void ShowStoryPanel()
        {
            menuPanel.Visible = false;
            story.Visible = true;
            submit = null;
            escAction = null;
        }

        public void SetSession(bool active)
        {
            gameActive = active;
            btnMenu.Visible = active;
        }

        public void EndSession() => SetSession(false);

        // ---------- построитель меню ----------
        private Label AddLabel(string text, float size, bool bold, Color color, ContentAlignment align)
        {
            var l = new Label
            {
                Text = text, AutoSize = false, Width = 440, ForeColor = color, TextAlign = align,
                Font = new Font("Georgia", size, bold ? FontStyle.Bold : FontStyle.Regular), Margin = new Padding(0, 0, 0, 8)
            };
            // Высота по тексту, чтобы длинные строки переносились
            Size need = TextRenderer.MeasureText(text, l.Font, new Size(440, 0), TextFormatFlags.WordBreak);
            l.Height = Math.Max(24, need.Height + 6);
            menuColumn.Controls.Add(l);
            return l;
        }

        private GButton AddMenuButton(string text, Action act, bool primary = false)
        {
            var b = new GButton { Text = text, Width = 440, Primary = primary, OnActivate = act };
            b.Paint2();
            b.Click += (s, e) => Activate(b);
            menuColumn.Controls.Add(b);
            menuNav.Add(b);
            return b;
        }

        private TextBox AddField(bool password)
        {
            var t = new TextBox
            {
                Width = 440, Font = new Font("Georgia", 13f), BackColor = CPanel, ForeColor = CFg,
                BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = password, Margin = new Padding(0, 0, 0, 12)
            };
            menuColumn.Controls.Add(t);
            return t;
        }

        public void ShowMenu(string title, string[] lines, params (string Label, Action Act)[] buttons)
        {
            ActiveControl = null;
            menuColumn.SuspendLayout();
            menuColumn.Controls.Clear();
            menuNav.Clear();
            submit = null;
            escAction = null;
            AddLabel(title, 18, true, CLamp, ContentAlignment.MiddleCenter);
            foreach (string line in lines) AddLabel(line, 12, false, CDim, ContentAlignment.TopLeft);
            for (int i = 0; i < buttons.Length; i++)
            {
                var (label, act) = buttons[i];
                AddMenuButton($"{i + 1}. {label}", act);
                if (label.StartsWith("Назад") || label.StartsWith("Вернуться")) escAction = act;
            }
            menuColumn.ResumeLayout(true);
            story.Visible = false;
            menuPanel.Visible = true;
            menuPanel.AutoScrollPosition = new Point(0, 0);
            CenterMenu();
            builtAt = Environment.TickCount64;
        }

        // ---------- запуск, вход, регистрация ----------
        private void StartUp()
        {
            Scenery.Reset("title");
            if (!Db.Init(out string error))
            {
                ShowMenu("Не удалось открыть данные игры",
                    new[] { error, "Проверьте доступ к папке %AppData%\\MafiaLife." },
                    ("Повторить", StartUp), ("Выход", Close));
                return;
            }
            ShowLogin(false);
        }

        private void ShowLogin(bool register, string? error = null, string loginText = "")
        {
            SetSession(false);
            engine.Abort();
            Scenery.SetScene("title");
            lblTitle.Text = "MAFIA: Последний долг";
            ShowMenu(register ? "Регистрация" : "Вход", Array.Empty<string>());
            AddLabel("Логин", 11, false, CDim, ContentAlignment.MiddleLeft);
            TextBox tbLogin = AddField(false);
            tbLogin.Text = loginText;
            AddLabel("Пароль", 11, false, CDim, ContentAlignment.MiddleLeft);
            TextBox tbPass = AddField(true);
            TextBox? tbPass2 = null;
            if (register)
            {
                AddLabel("Повторите пароль", 11, false, CDim, ContentAlignment.MiddleLeft);
                tbPass2 = AddField(true);
            }
            if (error != null) AddLabel(error, 11, false, CRed, ContentAlignment.TopLeft);

            Action go = () =>
            {
                string login = tbLogin.Text.Trim();
                string pass = tbPass.Text;
                if (register && tbPass2 != null && tbPass2.Text != pass)
                {
                    ShowLogin(true, "Пароли не совпадают.", login);
                    return;
                }
                string? err = register ? Db.Register(login, pass) : Db.SignIn(login, pass);
                if (err != null)
                {
                    ShowLogin(register, err, login);
                    return;
                }
                Opt = Db.LoadOptions();
                Sfx.Enabled = Opt.Sound;
                MainMenu();
            };
            submit = go;
            AddMenuButton(register ? "Создать аккаунт" : "Войти", go, true);
            AddMenuButton(register ? "У меня уже есть аккаунт" : "Регистрация", () => ShowLogin(!register));
            AddMenuButton("Выход", Close);
            ActiveControl = tbLogin;
        }

        // ---------- главное меню ----------
        public void MainMenu()
        {
            engine.Abort();
            pauseOpen = false;
            SetSession(false);
            Scenery.Reset("title");
            lblTitle.Text = "MAFIA: Последний долг   ·   Игрок: " + Db.Login;

            var items = new List<(string Label, Action Act)>();
            if (Db.HasSave()) items.Add(("Продолжить", ContinueGame));
            items.Add(("Новая игра", NewGameClick));
            items.Add(("Настройки", () => ShowSettings(MainMenu)));
            items.Add(("Концовки", ShowGallery));
            items.Add(("Рекорды", ShowRecords));
            items.Add(("Об игре", ShowAbout));
            items.Add(("Сменить игрока", () => { Db.SignOut(); ShowLogin(false); }));
            items.Add(("Выход", Close));
            ShowMenu("ГЛАВНОЕ МЕНЮ", new[] { "Мафия, сейф отца и одна ночь, которая решит всё." }, items.ToArray());
        }

        private void NewGameClick()
        {
            if (!Db.HasSave()) { StartNewGame(); return; }
            ShowMenu("Вы уверены?", new[] { "Начать заново? Сохранение будет заменено." },
                ("Нет", MainMenu), ("Да, начать заново", StartNewGame));
        }

        public void StartNewGame() => StartSession(() => engine.NewGame());

        private void ContinueGame()
        {
            GameState? state = Db.LoadGame();
            if (state == null)
            {
                ShowMenu("Сохранение не найдено", new[] { "Начните новую игру." }, ("Назад", MainMenu));
                return;
            }
            StartSession(() => engine.Continue(state));
        }

        private void StartSession(Action start)
        {
            pauseOpen = false;
            engine.Paused = false;
            SetSession(true);
            start();
        }

        private void ShowSettings(Action back)
        {
            Action<Action> flip = change => { change(); Db.SaveOptions(Opt); Sfx.Enabled = Opt.Sound; ShowSettings(back); };
            ShowMenu("Настройки", new[] { "Сложность меняется со следующей мини-игры." },
                ("Звук: " + (Opt.Sound ? "включён" : "выключен"), () => flip(() => Opt.Sound = !Opt.Sound)),
                ("Сложность: " + (Opt.Easy ? "лёгкая" : "обычная"), () => flip(() => Opt.Easy = !Opt.Easy)),
                ("Текст: " + (Opt.Fast ? "сразу" : "печатается"), () => flip(() => Opt.Fast = !Opt.Fast)),
                ("Назад", back));
        }

        private void ShowGallery()
        {
            List<string> seen = Db.MyEndings();
            int count = Story.Endings.Count(e => seen.Contains(e));
            ShowMenu($"Концовки: {count} из {Story.Endings.Length}",
                Story.Endings.Select(e => seen.Contains(e) ? "★ " + e : "☆ ???").ToArray(),
                ("Назад", MainMenu));
        }

        private void ShowRecords()
        {
            List<RecordRow> rows = Db.TopRecords(10);
            string[] lines = rows.Count == 0
                ? new[] { "Рекордов пока нет." }
                : rows.Select((r, i) => $"{i + 1}. {r.Login}: {r.Score} очков ({r.Ending})").ToArray();
            ShowMenu("Рекорды: топ-10", lines, ("Назад", MainMenu));
        }

        private void ShowAbout()
        {
            ShowMenu("Об игре", new[]
            {
                "MAFIA: Последний долг. Сюжетная игра о долге и выборе. Все персонажи вымышлены.",
                "Автор: Alimkhan Daryn",
                "Управление: мышь или цифры выбирают ответ, Enter или пробел идут дальше. В сейфе пробел крутит замок, при скрытности пробел ведёт героя, в погоне руль мышь или стрелки. Esc открывает паузу.",
                "Прогресс сохраняется в начале каждой главы."
            }, ("Назад", MainMenu));
        }

        // ---------- пауза ----------
        private void OpenPause()
        {
            if (!gameActive || pauseOpen) return;
            pauseOpen = true;
            engine.Paused = true;
            ShowPauseMenu();
        }

        private void ShowPauseMenu()
        {
            ShowMenu("Пауза", Array.Empty<string>(),
                ("Вернуться в игру", ClosePause),
                ("Досье", ShowDossier),
                ("Настройки", () => ShowSettings(ShowPauseMenu)),
                ("Начать главу заново", RestartChapter),
                ("Выйти в главное меню", MainMenu));
        }

        private void ClosePause()
        {
            pauseOpen = false;
            engine.Paused = false;
            ShowStoryPanel();
        }

        private void ShowDossier()
        {
            GameState s = engine.S;
            ShowMenu("Досье", new[]
            {
                $"Глава {s.Chapter + 1} из {Story.Chapters.Length}: {Story.Chapters[s.Chapter].Title}",
                $"Деньги: ${s.Money}.  Репутация: {s.Rep}.  Внимание полиции: {Math.Max(0, s.Heat)}.",
                $"Доверие: Виктор {s.V}, Марко {s.M}, София {s.S}.",
                "Улики: " + (s.Clues.Count == 0 ? "пока нет" : string.Join(", ", s.Clues))
            }, ("Назад", ShowPauseMenu));
        }

        private void RestartChapter()
        {
            pauseOpen = false;
            engine.Paused = false;
            GameState? state = Db.LoadGame();
            if (state == null) engine.NewGame();
            else engine.Continue(state);
        }

        // ---------- ошибки базы ----------
        private void ShowDbError(string message)
        {
            if (errorShown) return;
            errorShown = true;
            MessageBox.Show(message, "Ошибка сохранения", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            errorShown = false;
        }

        // ---------- клавиатура ----------
        private void HandleEscape()
        {
            if (menuPanel.Visible) escAction?.Invoke();
            else if (gameActive) OpenPause();
        }

        private void Nav(int index)
        {
            List<GButton> list = CurrentNav;
            if (index >= 0 && index < list.Count) Activate(list[index]);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            bool typing = ActiveControl is TextBox tb && tb.Visible && tb.Parent != null;

            if (keyData == Keys.Escape)
            {
                if (down.Add(keyData)) HandleEscape();
                return true;
            }
            if (typing)
            {
                if (keyData == Keys.Enter && submit != null)
                {
                    if (down.Add(keyData)) submit();
                    return true;
                }
                return base.ProcessCmdKey(ref msg, keyData);
            }

            if ((keyData >= Keys.D1 && keyData <= Keys.D9) || (keyData >= Keys.NumPad1 && keyData <= Keys.NumPad9))
            {
                if (down.Add(keyData)) Nav(keyData >= Keys.NumPad1 ? keyData - Keys.NumPad1 : keyData - Keys.D1);
                return true;
            }

            switch (keyData)
            {
                case Keys.Enter:
                case Keys.Space:
                    if (keyData == Keys.Space && engine.InSafe)
                    {
                        if (down.Add(keyData)) engine.Turn();
                        return true;
                    }
                    if (keyData == Keys.Space && engine.InSneak)
                    {
                        down.Add(keyData);
                        engine.SetHold(true);
                        return true;
                    }
                    if (down.Add(keyData))
                    {
                        GButton? next = CurrentNav.FirstOrDefault(b => b.Primary);
                        if (next != null) Activate(next);
                    }
                    return true;
                case Keys.Left:
                    if (engine.InDrive) { engine.SetDriveKey(-1); return true; }
                    break;
                case Keys.Right:
                    if (engine.InDrive) { engine.SetDriveKey(1); return true; }
                    break;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnKeyUpHandler(object? sender, KeyEventArgs e)
        {
            down.Remove(e.KeyCode);
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) engine.SetDriveKey(0);
            if (e.KeyCode == Keys.Space) engine.SetHold(false);
        }
    }
}
