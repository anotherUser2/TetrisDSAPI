namespace Tetris;

/// <summary>Все настройки игры: размер поля и визуальные эффекты.</summary>
public sealed class GameSettings
{
    // поле
    public int Columns { get; set; } = 10;
    public int Rows { get; set; } = 20;
    public int CellSize { get; set; } = 30;

    // отрисовка блоков
    public double BlockOpacity { get; set; } = 1.0;   // 0.2 .. 1.0
    public bool Gloss { get; set; } = true;           // блеск
    public bool Glow { get; set; }                    // сияние
    public bool Aura { get; set; }                    // аура

    // эффекты падения
    public bool Sparks { get; set; } = true;          // искры
    public bool Explosion { get; set; } = true;       // взрыв
    public bool Trail { get; set; }                   // шлейф
    public bool Shake { get; set; } = true;           // тряска поля
}