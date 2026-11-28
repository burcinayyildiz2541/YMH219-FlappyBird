using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using System.Windows.Forms;
using static System.Net.Mime.MediaTypeNames;

namespace Program
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    // ---------------------------------------------------------------
    // Oyuncu (Kuş)
    // ---------------------------------------------------------------
    public class Bird
    {
        public const int Size = 30;

        public float X { get; }
        public float Y { get; private set; }
        public float VelocityY { get; private set; }
        public float Gravity { get; set; } = 0.6f;
        public float FlapStrength { get; set; } = -8.5f;

        public Bird(float x, float y)
        {
            X = x;
            Y = y;
        }

        public Rectangle Bounds => new Rectangle((int)X, (int)Y, Size, Size);

        public void Flap()
        {
            VelocityY = FlapStrength;
        }

        public void Update()
        {
            VelocityY += Gravity;
            Y += VelocityY;
        }
    }

    // ---------------------------------------------------------------
    // Engel (Üst + Alt Boru, Arada Boşluk)
    // ---------------------------------------------------------------
    public class Pipe
    {
        public const int Width = 60;

        public float X { get; set; }
        public int GapY { get; private set; }
        public int GapHeight { get; }
        public bool Passed { get; set; }

        public Pipe(float x, int gapHeight)
        {
            X = x;
            GapHeight = gapHeight;
        }

        public void RandomizeGap(Random rnd, int groundY)
        {
            int min = 60;
            int max = groundY - GapHeight - 60;
            if (max <= min) max = min + 50;
            GapY = rnd.Next(min, max);
        }

        public Rectangle TopBounds => new Rectangle((int)X, 0, Width, GapY);

        public Rectangle BottomBounds(int groundY)
        {
            int top = GapY + GapHeight;
            return new Rectangle((int)X, top, Width, Math.Max(10, groundY - top));
        }
    }

    // ---------------------------------------------------------------
    // Oyun Durumu ve Kuralları
    // ---------------------------------------------------------------
    public class Game
    {
        public const int GroundHeight = 60;
        private const int PipeCount = 3;
        private const int PipeSpacing = 210;
        private const int GapHeight = 150;

        private readonly Random _rnd = new Random();

        public int FieldWidth { get; }
        public int FieldHeight { get; }
        public int GroundY => FieldHeight - GroundHeight;

        public Bird Bird { get; private set; }
        public List<Pipe> Pipes { get; } = new List<Pipe>();

        public int Score { get; private set; }
        public int HighScore { get; set; }
        public int Level => Score / 5 + 1;
        public float PipeSpeed { get; private set; }
        public bool IsRunning { get; private set; }
        public bool IsGameOver { get; private set; }

        public Game(int width, int height)
        {
            FieldWidth = width;
            FieldHeight = height;
            Reset();
        }

        public void Reset()
        {
            Bird = new Bird(80, FieldHeight / 2f - Bird.Size / 2f);
            Pipes.Clear();
            for (int i = 0; i < PipeCount; i++)
            {
                var pipe = new Pipe(FieldWidth + 100 + i * PipeSpacing, GapHeight);
                pipe.RandomizeGap(_rnd, GroundY);
                Pipes.Add(pipe);
            }
            Score = 0;
            PipeSpeed = 3f;
            IsRunning = false;
            IsGameOver = false;
        }

        public void Flap()
        {
            if (IsGameOver) return;
            IsRunning = true;
            Bird.Flap();
        }

        public void Update()
        {
            if (!IsRunning || IsGameOver) return;

            Bird.Update();

            foreach (var pipe in Pipes)
            {
                pipe.X -= PipeSpeed;

                // Skor: Engel kuşun arkasında kaldıysa
                if (!pipe.Passed && pipe.X + Pipe.Width < Bird.X)
                {
                    pipe.Passed = true;
                    Score++;
                    if (Score % 5 == 0) PipeSpeed += 0.5f;
                }

                // Çarpışma Kontrolü
                if (Bird.Bounds.IntersectsWith(pipe.TopBounds) ||
                    Bird.Bounds.IntersectsWith(pipe.BottomBounds(GroundY)))
                {
                    EndGame();
                    return;
                }
            }

            // Ekran dışına çıkan engeli en sağa taşı
            foreach (var pipe in Pipes.Where(p => p.X + Pipe.Width < 0).ToList())
            {
                float maxX = Pipes.Any() ? Pipes.Max(p => p.X) : FieldWidth;
                pipe.X = maxX + PipeSpacing;
                pipe.Passed = false;
                pipe.RandomizeGap(_rnd, GroundY);
            }

            // Zemin veya Tavan Çarpışması
            if (Bird.Bounds.Bottom >= GroundY || Bird.Y < 0)
            {
                EndGame();
            }
        }

        private void EndGame()
        {
            IsGameOver = true;
            IsRunning = false;
            if (Score > HighScore) HighScore = Score;
        }
    }

    // ---------------------------------------------------------------
    // En Yüksek Skor Dosyası Yönetimi
    // ---------------------------------------------------------------
    public static class HighScoreStore
    {
        private static readonly string FilePath =
            Path.Combine(AppContext.BaseDirectory, "enyuksekskor.txt");

        public static int Load()
        {
            try
            {
                if (File.Exists(FilePath) && int.TryParse(File.ReadAllText(FilePath), out int value))
                    return value;
            }
            catch { }
            return 0;
        }

        public static void Save(int score)
        {
            try { File.WriteAllText(FilePath, score.ToString()); }
            catch { }
        }
    }

    public class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
    }

    // ---------------------------------------------------------------
    // Ana Form Penceresi
    // ---------------------------------------------------------------
    public class MainForm : Form
    {
        private const int FieldW = 400;
        private const int FieldH = 600;
        private const int TopBarH = 40;

        private readonly Game _game;
        private readonly Timer _timer;
        private readonly DoubleBufferedPanel _canvas;
        private readonly Label _lblInfo;
        private readonly Button _btnNew;
        private bool _gameOverHandled;

        public MainForm()
        {
            Text = "Flappy Bird - YMH219";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(FieldW, FieldH + TopBarH);
            KeyPreview = true;

            _game = new Game(FieldW, FieldH) { HighScore = HighScoreStore.Load() };

            var topBar = new Panel { Dock = DockStyle.Top, Height = TopBarH, BackColor = Color.WhiteSmoke };
            _btnNew = new Button { Text = "Yeni Oyun (R)", Location = new Point(8, 7), Size = new Size(110, 26), TabStop = false };
            _btnNew.Click += (s, e) => RestartGame();
            _lblInfo = new Label { Location = new Point(130, 0), Size = new Size(265, TopBarH), TextAlign = ContentAlignment.MiddleLeft };
            topBar.Controls.Add(_btnNew);
            topBar.Controls.Add(_lblInfo);

            _canvas = new DoubleBufferedPanel { Location = new Point(0, TopBarH), Size = new Size(FieldW, FieldH) };
            _canvas.Paint += Canvas_Paint;
            _canvas.MouseDown += (s, e) => { Flap(); };

            Controls.Add(_canvas);
            Controls.Add(topBar);

            _timer = new Timer { Interval = 16 };
            _timer.Tick += GameLoop;
            _timer.Start();

            UpdateInfo();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            this.ActiveControl = _canvas;
        }

        private void Flap()
        {
            _game.Flap();
            this.ActiveControl = _canvas;
        }

        private void RestartGame()
        {
            _game.Reset();
            _gameOverHandled = false;
            UpdateInfo();
            _canvas.Invalidate();
            this.ActiveControl = _canvas;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Up)
            {
                Flap();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.R)
            {
                RestartGame();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        private void GameLoop(object sender, EventArgs e)
        {
            _game.Update();

            if (_game.IsGameOver && !_gameOverHandled)
            {
                _gameOverHandled = true;
                HighScoreStore.Save(_game.HighScore);
            }

            UpdateInfo();
            _canvas.Invalidate();
        }

        private void UpdateInfo()
        {
            if (_lblInfo != null && !Disposing && !IsDisposed)
            {
                _lblInfo.Text = $"Skor: {_game.Score}   En Yüksek: {_game.HighScore}   Seviye: {_game.Level}";
            }
        }

        private void Canvas_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.SkyBlue);

            // Borular / Engeller
            if (_game?.Pipes != null)
            {
                using (var pipeBrush = new SolidBrush(Color.ForestGreen))
                using (var pipePen = new Pen(Color.DarkGreen, 3))
                {
                    foreach (var pipe in _game.Pipes)
                    {
                        Rectangle top = pipe.TopBounds;
                        Rectangle bottom = pipe.BottomBounds(_game.GroundY);
                        g.FillRectangle(pipeBrush, top);
                        g.DrawRectangle(pipePen, top);
                        g.FillRectangle(pipeBrush, bottom);
                        g.DrawRectangle(pipePen, bottom);
                    }
                }
            }

            // Zemin
            using (var groundBrush = new SolidBrush(Color.SandyBrown))
            {
                g.FillRectangle(groundBrush, 0, _game.GroundY, FieldW, Game.GroundHeight);
                g.DrawLine(Pens.SaddleBrown, 0, _game.GroundY, FieldW, _game.GroundY);
            }

            // Kuş
            if (_game?.Bird != null)
            {
                Rectangle b = _game.Bird.Bounds;
                g.FillEllipse(Brushes.Gold, b);
                g.DrawEllipse(Pens.DarkOrange, b);
                g.FillEllipse(Brushes.White, b.X + 17, b.Y + 6, 9, 9);
                g.FillEllipse(Brushes.Black, b.X + 21, b.Y + 9, 4, 4);
                g.FillPolygon(Brushes.OrangeRed, new[]
                {
                    new Point(b.Right - 2, b.Y + 14),
                    new Point(b.Right + 9, b.Y + 18),
                    new Point(b.Right - 2, b.Y + 22)
                });
            }

            // Skor Göstergesi
            var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var big = new Font("Segoe UI", 32, FontStyle.Bold))
            {
                g.DrawString(_game.Score.ToString(), big, Brushes.White, new RectangleF(0, 20, FieldW, 60), center);
            }

            // Durum Mesajları
            using (var msgFont = new Font("Segoe UI", 16, FontStyle.Bold))
            {
                if (!_game.IsRunning && !_game.IsGameOver)
                {
                    g.DrawString("Başlamak için BOŞLUK / ↑ tuşuna basın", msgFont, Brushes.White,
                        new RectangleF(0, 200, FieldW, 80), center);
                }
                else if (_game.IsGameOver)
                {
                    using (var overlay = new SolidBrush(Color.FromArgb(120, Color.Black)))
                        g.FillRectangle(overlay, 0, 0, FieldW, _game.GroundY);

                    g.DrawString("OYUN BİTTİ", new Font("Segoe UI", 30, FontStyle.Bold), Brushes.OrangeRed,
                        new RectangleF(0, 180, FieldW, 60), center);
                    g.DrawString($"Skor: {_game.Score}\nEn Yüksek: {_game.HighScore}\n\nYeniden başlamak için R", msgFont,
                        Brushes.White, new RectangleF(0, 250, FieldW, 160), center);
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            base.OnFormClosed(e);
        }
    }
}