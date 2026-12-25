using Loop.MAUI.Ui;
using Microsoft.Maui.Controls.Shapes;

namespace Loop.MAUI.Screens;

/// <summary>Four dots and a number pad. Raises Entered once four digits are in. Never logs the digits.</summary>
public class PinPad : VerticalStackLayout
{
    private readonly List<Border> _dots = [];
    private string _digits = "";

    public event Action<string>? Entered;

    public PinPad()
    {
        Spacing = 18;
        HorizontalOptions = LayoutOptions.Center;
        HorizontalStackLayout dots = new() { Spacing = 18, HorizontalOptions = LayoutOptions.Center, Padding = new Thickness(0, 12) };
        for (int i = 0; i < 4; i++)
        {
            Border d = new() { WidthRequest = 22, HeightRequest = 22, StrokeShape = new RoundRectangle { CornerRadius = 11 }, StrokeThickness = 2, Stroke = new SolidColorBrush(Theme.ParentButton), BackgroundColor = Colors.Transparent };
            _dots.Add(d); dots.Children.Add(d);
        }
        Children.Add(dots);

        Grid pad = new() { ColumnSpacing = 12, RowSpacing = 12, WidthRequest = 300, HorizontalOptions = LayoutOptions.Center };
        for (int c = 0; c < 3; c++) pad.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (int r = 0; r < 4; r++) pad.RowDefinitions.Add(new RowDefinition(new GridLength(64)));
        string[] keys = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "", "0", "Delete"];
        for (int i = 0; i < keys.Length; i++)
        {
            string k = keys[i];
            if (k == "") continue;
            Button b = new()
            {
                Text = k, FontSize = k == "Delete" ? 16 : 26, FontFamily = Theme.Regular, TextColor = Theme.ParentText, CornerRadius = 14,
                BackgroundColor = k == "Delete" ? Colors.Transparent : Colors.White, HeightRequest = 64,
            };
            b.Clicked += (_, _) => Press(k);
            pad.Add(b, i % 3, i / 3);
        }
        Children.Add(pad);
    }

    private void Press(string key)
    {
        if (key == "Delete") { if (_digits.Length > 0) _digits = _digits[..^1]; Paint(); return; }
        if (_digits.Length >= 4) return;
        _digits += key;
        Paint();
        if (_digits.Length == 4)
        {
            string pin = _digits;
            Entered?.Invoke(pin);
        }
    }

    public void Clear() { _digits = ""; Paint(); }

    private void Paint()
    {
        for (int i = 0; i < 4; i++) _dots[i].BackgroundColor = i < _digits.Length ? Theme.ParentButton : Colors.Transparent;
    }
}
