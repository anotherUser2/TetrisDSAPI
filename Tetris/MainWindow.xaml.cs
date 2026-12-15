using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Tetris;

public partial class MainWindow : Window
{
    // ---------- Значения по умолчанию ----------
    private const int DefaultCols = 10;
    private const int DefaultRows = 20;
    private const int DefaultCell = 30;

    private const double PreviewCell = 22;

    // ---------- Тайминги ----------
    private const double TickMs = 16;            // ~60 кадров/с
    private const double LockDelayMs = 1000;     // сколько фигура «ждёт» на полу
    private const int MaxLockResets = 25;        // сколько раз можно отложить фиксацию

    // ---------- Настраиваемые размеры поля ----------
    private int _cols = DefaultCols;
    private int _rows = DefaultRows;
    private int _cellSize = DefaultCell;

    // ---------- Цвета ----------
    private static readonly Color[] PieceColors =
    {
        Colors.Transparent,
        Color.FromRgb(0x00, 0xF0, 0xF0), // I
        Color.FromRgb(0x20, 0x40, 0xF0), // J
        Color.FromRgb(0xF0, 0xA0, 0x10), // L
        Color.FromRgb(0xF0, 0xF0, 0x10), // O
        Color.FromRgb(0x20, 0xE0, 0x40), // S
        Color.FromRgb(0xB0, 0x30, 0xF0), // T
        Color.FromRgb(0xF0, 0x30, 0x30), // Z
    };

    private static readonly Brush EmptyBrush;
    private static readonly Brush GridBrush;
    private static readonly Brush FlashBrush;
    private static readonly Brush[] BlockBrushes = new Brush[8];
    private static readonly Brush[] GhostBrushes = new Brush[8];

    static MainWindow()
    {
        EmptyBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x1E)));
        GridBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x36)));
        FlashBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));

        for (int i = 1; i <= 7; i++)
        {
            var c = PieceColors[i];
            BlockBrushes[i] = Freeze(new SolidColorBrush(c));
            GhostBrushes[i] = Freeze(new SolidColorBrush(Color.FromArgb(0x3C, c.R, c.G, c.B)));
        }
    }

    private static Brush Freeze(SolidColorBrush b)
    {
        b.Freeze();
        return b;
    }

    // ---------- Состояние игры ----------
    private int[,] _board = new int[DefaultRows, DefaultCols];
    private Rectangle[,] _cells = new Rectangle[DefaultRows, DefaultCols];
    private readonly DispatcherTimer _timer = new();
    private readonly Random _rng = new();
    private readonly Queue<int> _bag = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _lastTick;

    private int _curType, _curRot, _curX, _curY;
    private int _nextType = -1;
    private int _holdType = -1;
    private bool _holdUsed;

    private int _score, _lines, _level = 1, _highScore;
    private int _bombs = 1;
    private bool _soundOn = true;

    private bool _paused, _gameOver, _animating;
    private bool _softDrop;
    private double _fallAcc, _lockAcc;
    private int _lockResets;
    private int _animToken;

    // ---------- Звук ----------
    private readonly Dictionary<string, SoundPlayer> _sounds = new();

    // ---------- Сохранение ----------
    private sealed class SaveData
    {
        public int HighScore { get; set; }
        public bool SoundOn { get; set; } = true;
        public int Columns { get; set; } = DefaultCols;
        public int Rows { get; set; } = DefaultRows;
        public int CellSize { get; set; } = DefaultCell;
    }

    private static string SavePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Tetris", "save.json");

    // ================= КОНСТРУКТОР =================

    public MainWindow()
    {
        InitializeComponent();

        LoadData();       // рекорд, звук, размеры поля
        BuildBoard();     // поле нужного размера
        InitSounds();

        _timer.Interval = TimeSpan.FromMilliseconds(TickMs);
        _timer.Tick += Timer_Tick;

        UpdateSoundLabel();
        NewGame();
        _timer.Start();
    }

    private void BuildBoard()
    {
        BoardCanvas.Children.Clear();

        _board = new int[_rows, _cols];
        _cells = new Rectangle[_rows, _cols];

        double w = _cols * _cellSize;
        double h = _rows * _cellSize;

        BoardCanvas.Width = w;
        BoardCanvas.Height = h;

        for (int y = 0; y < _rows; y++)
        {
            for (int x = 0; x < _cols; x++)
            {
                var rect = new Rectangle
                {
                    Width = _cellSize,
                    Height = _cellSize,
                    Fill = EmptyBrush,
                    Stroke = GridBrush,
                    StrokeThickness = 1
                };

                Canvas.SetLeft(rect, x * _cellSize);
                Canvas.SetTop(rect, y * _cellSize);

                BoardCanvas.Children.Add(rect);
                _cells[y, x] = rect;
            }
        }

        // Подгоняем окно под размер поля
        this.Width = Math.Max(520, w + 250);
        this.Height = Math.Max(700, h + 95);
    }

    // ================= НАСТРОЙКИ ПОЛЯ =================

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        bool wasPaused = _paused;
        _paused = true;
        UpdateOverlay();

        var dlg = new SettingsWindow(_cols, _rows, _cellSize) { Owner = this };
        bool? ok = dlg.ShowDialog();

        if (ok == true)
        {
            ApplySettings(dlg.Columns, dlg.Rows, dlg.CellSize);
        }
        else
        {
            _paused = wasPaused;
            UpdateOverlay();
        }
    }

    private void ApplySettings(int cols, int rows, int cellSize)
    {
        if (cols == _cols && rows == _rows && cellSize == _cellSize)
        {
            _paused = false;
            UpdateOverlay();
            return;
        }

        _cols = cols;
        _rows = rows;
        _cellSize = cellSize;

        SaveDataApply();
        BuildBoard();
        NewGame();     // новая игра на новом поле
    }

    // ================= СОХРАНЕНИЕ =================

    private void LoadData()
    {
        try
        {
            if (!File.Exists(SavePath)) return;

            var d = JsonSerializer.Deserialize<SaveData>(File.ReadAllText(SavePath));
            if (d == null) return;

            _highScore = Math.Max(0, d.HighScore);
            _soundOn = d.SoundOn;

            _cols = d.Columns is >= 8 and <= 16 ? d.Columns : DefaultCols;
            _rows = d.Rows is >= 16 and <= 24 ? d.Rows : DefaultRows;
            _cellSize = d.CellSize is >= 16 and <= 40 ? d.CellSize : DefaultCell;
        }
        catch
        {
            // повреждённый файл — игнорируем
        }
    }

    private void SaveDataApply()
    {
        try
        {
            string? dir = Path.GetDirectoryName(SavePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var d = new SaveData
            {
                HighScore = _highScore,
                SoundOn = _soundOn,
                Columns = _cols,
                Rows = _rows,
                CellSize = _cellSize
            };

            File.WriteAllText(SavePath, JsonSerializer.Serialize(d));
        }
        catch
        {
        }
    }

    // ================= ЗВУК =================

    private void InitSounds()
    {
        _sounds["move"] = MakePlayer(MakeWav((220, 25, 0.22)));
        _sounds["rotate"] = MakePlayer(MakeWav((330, 35, 0.22)));
        _sounds["drop"] = MakePlayer(MakeWav((170, 55, 0.30), (95, 70, 0.28)));
        _sounds["lock"] = MakePlayer(MakeWav((120, 45, 0.25)));
        _sounds["hold"] = MakePlayer(MakeWav((400, 40, 0.22), (540, 55, 0.22)));
        _sounds["clear"] = MakePlayer(MakeWav((523, 55, 0.28), (659, 55, 0.28), (784, 90, 0.28)));
        _sounds["tetris"] = MakePlayer(MakeWav((523, 55, 0.30), (659, 55, 0.30), (784, 55, 0.30),
                                               (1046, 60, 0.30), (1318, 130, 0.30)));
        _sounds["level"] = MakePlayer(MakeWav((659, 60, 0.26), (784, 60, 0.26),
                                               (988, 60, 0.26), (1318, 140, 0.26)));
        _sounds["bomb"] = MakePlayer(MakeWav((300, 50, 0.32), (200, 60, 0.32),
                                               (120, 100, 0.36)));
        _sounds["over"] = MakePlayer(MakeWav((400, 130, 0.30), (300, 130, 0.30),
                                               (220, 160, 0.30), (150, 280, 0.30)));
    }

    private static SoundPlayer MakePlayer(byte[] wav)
    {
        var sp = new SoundPlayer(new MemoryStream(wav));
        sp.Load();
        return sp;
    }

    private void Play(string name)
    {
        if (!_soundOn) return;

        if (_sounds.TryGetValue(name, out var p))
        {
            try { p.Play(); }
            catch { }
        }
    }

    private static byte[] MakeWav(params (double freq, double ms, double volume)[] segments)
    {
        const int rate = 44100;

        int totalSamples = 0;
        foreach (var s in segments)
            totalSamples += (int)(rate * s.ms / 1000.0);

        int dataBytes = totalSamples * 2;

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(rate);
        bw.Write(rate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);

        foreach (var seg in segments)
        {
            int n = (int)(rate * seg.ms / 1000.0);

            for (int i = 0; i < n; i++)
            {
                double t = i / (double)rate;
                double wave = Math.Tanh(3.0 * Math.Sin(2 * Math.PI * seg.freq * t));
                double attack = Math.Min(1.0, i / (rate * 0.004));
                double release = Math.Min(1.0, (n - i) / (rate * 0.030));
                double env = attack * release;

                short sample = (short)(wave * env * seg.volume * short.MaxValue * 0.6);
                bw.Write(sample);
            }
        }

        bw.Flush();
        return ms.ToArray();
    }

    private void UpdateSoundLabel()
    {
        SoundText.Text = _soundOn ? "Звук: вкл (M)" : "Звук: выкл (M)";
    }

    // ================= НОВАЯ ИГРА =================

    private void NewGame()
    {
        _animToken++;
        _animating = false;
        _softDrop = false;

        Array.Clear(_board, 0, _board.Length);
        _bag.Clear();

        _holdType = -1;
        _holdUsed = false;

        _score = 0;
        _lines = 0;
        _level = 1;
        _bombs = 1;

        _paused = false;
        _gameOver = false;

        _nextType = NextFromBag();
        SpawnPiece();

        _lastTick = _clock.ElapsedMilliseconds;

        UpdateStats();
        UpdateOverlay();
        Render();
    }

    // ================= ГЕНЕРАЦИЯ ФИГУР (7-bag) =================

    private int NextFromBag()
    {
        if (_bag.Count == 0)
        {
            var pieces = new List<int> { 0, 1, 2, 3, 4, 5, 6 };

            for (int i = pieces.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (pieces[i], pieces[j]) = (pieces[j], pieces[i]);
            }

            foreach (int p in pieces)
                _bag.Enqueue(p);
        }

        return _bag.Dequeue();
    }

    // ================= ЛОГИКА =================

    private bool CanPlay => !_paused && !_gameOver && !_animating;

    /// <summary>Интервал падения в миллисекундах. Плавная кривая, минимум 160 мс.</summary>
    private double FallIntervalMs()
    {
        double ms = 800.0 * Math.Pow(0.93, _level - 1);
        return Math.Max(160.0, ms);
    }

    private void PlacePiece(int type)
    {
        _curType = type;
        _curRot = 0;
        _curX = (_cols - 4) / 2;   // по центру поля
        _curY = 0;

        _fallAcc = 0;
        _lockAcc = 0;
        _lockResets = 0;

        if (Collides(_curType, _curRot, _curX, _curY))
        {
            _gameOver = true;
            Play("over");

            if (_score > _highScore)
            {
                _highScore = _score;
                SaveDataApply();
            }

            UpdateStats();
            UpdateOverlay();
        }
    }

    private void SpawnPiece()
    {
        int type = _nextType;
        _nextType = NextFromBag();

        PlacePiece(type);
        _holdUsed = false;
        DrawPreviews();
    }

    private bool Collides(int type, int rot, int px, int py)
    {
        int[,] m = Tetromino.Get(type, rot);

        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                if (m[y, x] == 0) continue;

                int bx = px + x;
                int by = py + y;

                if (bx < 0 || bx >= _cols) return true;
                if (by >= _rows) return true;
                if (by < 0) continue;
                if (_board[by, bx] != 0) return true;
            }
        }

        return false;
    }

    private bool TryMove(int dx, int dy)
    {
        if (Collides(_curType, _curRot, _curX + dx, _curY + dy))
            return false;

        _curX += dx;
        _curY += dy;
        return true;
    }

    private void Rotate(int direction)
    {
        int newRot = (_curRot + direction + 4) % 4;
        int[] kicks = { 0, -1, 1, -2, 2 };

        foreach (int k in kicks)
        {
            if (!Collides(_curType, newRot, _curX + k, _curY))
            {
                _curRot = newRot;
                _curX += k;
                return;
            }
        }

        foreach (int k in kicks)
        {
            if (!Collides(_curType, newRot, _curX + k, _curY - 1))
            {
                _curRot = newRot;
                _curX += k;
                _curY -= 1;
                return;
            }
        }
    }

    /// <summary>Откладывает фиксацию, если фигура стоит на «полу».</summary>
    private void ResetLockDelay()
    {
        if (Collides(_curType, _curRot, _curX, _curY + 1) && _lockResets < MaxLockResets)
        {
            _lockAcc = 0;
            _lockResets++;
        }
    }

    private void HardDrop()
    {
        int dropped = 0;
        while (TryMove(0, 1))
            dropped++;

        _score += dropped * 2;
        Play("drop");
        LockPiece();
    }

    private void HoldPiece()
    {
        if (_holdUsed || _gameOver || _animating) return;

        int previous = _holdType;
        _holdType = _curType;

        if (previous < 0)
            SpawnPiece();
        else
            PlacePiece(previous);

        _holdUsed = true;
        Play("hold");
        DrawPreviews();
        UpdateStats();
        Render();
    }

    // ---------- Фиксация + анимация ----------

    private async void LockPiece()
    {
        int[,] m = Tetromino.Get(_curType, _curRot);

        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                if (m[y, x] == 0) continue;

                int bx = _curX + x;
                int by = _curY + y;

                if (bx >= 0 && bx < _cols && by >= 0 && by < _rows)
                    _board[by, bx] = _curType + 1;
            }
        }

        Play("lock");

        var full = FindFullRows();

        if (full.Count > 0)
        {
            _animating = true;
            int token = _animToken;

            Play(full.Count >= 4 ? "tetris" : "clear");

            await FlashRowsAsync(full, token);
            if (token != _animToken) return;

            RemoveRows(full);
            ApplyLineScore(full.Count);

            _animating = false;
        }

        SpawnPiece();
        UpdateStats();
        UpdateOverlay();
        Render();
    }

    private List<int> FindFullRows()
    {
        var rows = new List<int>();

        for (int y = 0; y < _rows; y++)
        {
            bool full = true;

            for (int x = 0; x < _cols; x++)
            {
                if (_board[y, x] == 0)
                {
                    full = false;
                    break;
                }
            }

            if (full) rows.Add(y);
        }

        return rows;
    }

    private async Task FlashRowsAsync(List<int> rows, int token)
    {
        for (int i = 0; i < 3; i++)
        {
            foreach (int y in rows)
                for (int x = 0; x < _cols; x++)
                    _cells[y, x].Fill = FlashBrush;

            await Task.Delay(60);
            if (token != _animToken) return;

            foreach (int y in rows)
                for (int x = 0; x < _cols; x++)
                    _cells[y, x].Fill = EmptyBrush;

            await Task.Delay(60);
            if (token != _animToken) return;
        }
    }

    /// <summary>Удаляет заполненные строки; всё, что выше, опускается вниз.</summary>
    private void RemoveRows(List<int> rows)
    {
        var full = new HashSet<int>(rows);
        int write = _rows - 1;

        for (int y = _rows - 1; y >= 0; y--)
        {
            if (full.Contains(y)) continue;

            if (write != y)
            {
                for (int x = 0; x < _cols; x++)
                    _board[write, x] = _board[y, x];
            }

            write--;
        }

        for (int y = write; y >= 0; y--)
            for (int x = 0; x < _cols; x++)
                _board[y, x] = 0;
    }

    private void ApplyLineScore(int count)
    {
        int[] points = { 0, 100, 300, 500, 800 };
        _score += points[count] * _level;
        _lines += count;

        if (count >= 4)
            AddBomb();

        int newLevel = _lines / 10 + 1;
        if (newLevel != _level)
        {
            _level = newLevel;
            Play("level");
        }
    }

    private void AddBomb()
    {
        if (_bombs < 5) _bombs++;
    }

    // ---------- Бомба ----------

    private async void UseBomb()
    {
        if (!CanPlay || _bombs <= 0) return;

        var rows = new List<int>();

        for (int y = _rows - 1; y >= 0 && rows.Count < 2; y--)
        {
            bool any = false;
            for (int x = 0; x < _cols; x++)
                if (_board[y, x] != 0) { any = true; break; }

            if (any) rows.Add(y);
        }

        if (rows.Count == 0) return;

        _bombs--;
        _animating = true;
        int token = _animToken;

        Play("bomb");

        await FlashRowsAsync(rows, token);
        if (token != _animToken) return;

        foreach (int y in rows)
            for (int x = 0; x < _cols; x++)
                _board[y, x] = 0;

        _animating = false;
        UpdateStats();
        Render();
    }

    // ================= ИГРОВОЙ ЦИКЛ =================

    private void Timer_Tick(object? sender, EventArgs e)
    {
        long now = _clock.ElapsedMilliseconds;
        double dt = now - _lastTick;
        _lastTick = now;

        if (dt < 0) dt = 0;
        if (dt > 100) dt = 100;

        if (_paused || _gameOver || _animating) return;

        double fallInterval = FallIntervalMs();
        if (_softDrop) fallInterval = Math.Min(fallInterval, 40);

        bool moved = false;

        if (!Collides(_curType, _curRot, _curX, _curY + 1))
        {
            _lockAcc = 0;
            _lockResets = 0;

            _fallAcc += dt;

            while (_fallAcc >= fallInterval)
            {
                _fallAcc -= fallInterval;

                if (!TryMove(0, 1)) break;

                moved = true;

                if (_softDrop)
                {
                    _score += 1;
                    UpdateStats();
                }
            }
        }
        else
        {
            // фигура на «полу» — ждём LockDelayMs перед фиксацией
            _fallAcc = 0;
            _lockAcc += dt;

            if (_lockAcc >= LockDelayMs)
                LockPiece();
        }

        if (moved)
            Render();
    }

    // ================= ВВОД =================

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Left:
            case Key.A:
                if (CanPlay && TryMove(-1, 0))
                {
                    Play("move");
                    ResetLockDelay();
                    Render();
                }
                e.Handled = true;
                break;

            case Key.Right:
            case Key.D:
                if (CanPlay && TryMove(1, 0))
                {
                    Play("move");
                    ResetLockDelay();
                    Render();
                }
                e.Handled = true;
                break;

            case Key.Down:
            case Key.S:
                if (CanPlay) _softDrop = true;
                e.Handled = true;
                break;

            case Key.Up:
            case Key.W:
            case Key.X:
                if (CanPlay)
                {
                    Rotate(1);
                    Play("rotate");
                    ResetLockDelay();
                    Render();
                }
                e.Handled = true;
                break;

            case Key.Z:
            case Key.LeftCtrl:
                if (CanPlay)
                {
                    Rotate(-1);
                    Play("rotate");
                    ResetLockDelay();
                    Render();
                }
                e.Handled = true;
                break;

            case Key.Space:
                if (CanPlay) HardDrop();
                e.Handled = true;
                break;

            case Key.C:
            case Key.LeftShift:
                if (CanPlay) HoldPiece();
                e.Handled = true;
                break;

            case Key.B:
                if (CanPlay) UseBomb();
                e.Handled = true;
                break;

            case Key.M:
                _soundOn = !_soundOn;
                SaveDataApply();
                UpdateSoundLabel();
                e.Handled = true;
                break;

            case Key.P:
            case Key.Escape:
                TogglePause();
                e.Handled = true;
                break;

            case Key.R:
                NewGame();
                e.Handled = true;
                break;
        }
    }

    private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down || e.Key == Key.S)
            _softDrop = false;
    }

    private void TogglePause()
    {
        if (_gameOver || _animating) return;

        _paused = !_paused;
        UpdateOverlay();
    }

    // ================= ОТРИСОВКА =================

    private void SetCell(int y, int x, Brush b)
    {
        var r = _cells[y, x];
        if (!ReferenceEquals(r.Fill, b))
            r.Fill = b;
    }

    private void Render()
    {
        for (int y = 0; y < _rows; y++)
        {
            for (int x = 0; x < _cols; x++)
            {
                int v = _board[y, x];
                SetCell(y, x, v == 0 ? EmptyBrush : BlockBrushes[v]);
            }
        }

        if (!_gameOver)
        {
            int[,] m = Tetromino.Get(_curType, _curRot);

            int ghostY = _curY;
            while (!Collides(_curType, _curRot, _curX, ghostY + 1))
                ghostY++;

            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 4; x++)
                {
                    if (m[y, x] == 0) continue;

                    int bx = _curX + x;
                    int by = ghostY + y;

                    if (bx < 0 || bx >= _cols || by < 0 || by >= _rows) continue;
                    if (_board[by, bx] == 0)
                        SetCell(by, bx, GhostBrushes[_curType + 1]);
                }
            }

            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 4; x++)
                {
                    if (m[y, x] == 0) continue;

                    int bx = _curX + x;
                    int by = _curY + y;

                    if (bx < 0 || bx >= _cols || by < 0 || by >= _rows) continue;
                    SetCell(by, bx, BlockBrushes[_curType + 1]);
                }
            }
        }
    }

    private void DrawPreviews()
    {
        DrawPiece(NextCanvas, _nextType);
        DrawPiece(HoldCanvas, _holdType);
    }

    private void DrawPiece(Canvas canvas, int type)
    {
        canvas.Children.Clear();

        if (type < 0) return;

        int[,] m = Tetromino.Get(type, 0);

        int minX = 4, maxX = -1, minY = 4, maxY = -1;

        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                if (m[y, x] == 0) continue;

                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }

        double w = (maxX - minX + 1) * PreviewCell;
        double h = (maxY - minY + 1) * PreviewCell;

        double ox = (canvas.Width - w) / 2;
        double oy = (canvas.Height - h) / 2;

        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                if (m[y, x] == 0) continue;

                var rect = new Rectangle
                {
                    Width = PreviewCell,
                    Height = PreviewCell,
                    Fill = BlockBrushes[type + 1],
                    RadiusX = 3,
                    RadiusY = 3
                };

                Canvas.SetLeft(rect, ox + (x - minX) * PreviewCell);
                Canvas.SetTop(rect, oy + (y - minY) * PreviewCell);

                canvas.Children.Add(rect);
            }
        }
    }

    // ================= UI =================

    private void UpdateStats()
    {
        ScoreText.Text = _score.ToString();
        LinesText.Text = _lines.ToString();
        LevelText.Text = _level.ToString();
        HighScoreText.Text = Math.Max(_highScore, _score).ToString();
        BombsText.Text = $"БОМБА (B): {_bombs}";
    }

    private void UpdateOverlay()
    {
        if (_gameOver)
        {
            OverlayText.Text = "ИГРА ОКОНЧЕНА\nR — заново";
            OverlayText.Visibility = Visibility.Visible;
        }
        else if (_paused)
        {
            OverlayText.Text = "ПАУЗА\nP — продолжить";
            OverlayText.Visibility = Visibility.Visible;
        }
        else
        {
            OverlayText.Visibility = Visibility.Collapsed;
        }
    }
}