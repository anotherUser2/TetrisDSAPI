using System.Windows;

namespace Tetris;

public partial class SettingsWindow : Window
{
    public int Columns { get; private set; }
    public int Rows { get; private set; }
    public int CellSize { get; private set; }

    public SettingsWindow(int columns, int rows, int cellSize)
    {
        InitializeComponent();

        WidthCombo.ItemsSource = new[] { 8, 10, 12, 14, 16 };
        HeightCombo.ItemsSource = new[] { 16, 18, 20, 22, 24 };
        CellCombo.ItemsSource = new[] { 20, 24, 28, 30, 32, 36 };

        WidthCombo.SelectedItem = columns;
        HeightCombo.SelectedItem = rows;
        CellCombo.SelectedItem = cellSize;

        Columns = columns;
        Rows = rows;
        CellSize = cellSize;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Columns = (int)WidthCombo.SelectedItem;
        Rows = (int)HeightCombo.SelectedItem;
        CellSize = (int)CellCombo.SelectedItem;

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}