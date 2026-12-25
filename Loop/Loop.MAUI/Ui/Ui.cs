using Microsoft.Maui.Controls.Shapes;
using Path = Microsoft.Maui.Controls.Shapes.Path;

namespace Loop.MAUI.Ui;

/// <summary>Colours from the guidelines. Child screens are dark; parent screens are light.</summary>
public static class Theme
{
    public static readonly Color ChildBg = Color.FromArgb("#12262B");
    public static readonly Color ChildCard = Color.FromArgb("#1C363C");
    public static readonly Color ChildText = Color.FromArgb("#F3F1E7");
    public static readonly Color ChildQuiet = Color.FromArgb("#B9CACA");
    public static readonly Color LoopAmber = Color.FromArgb("#F6B73C");
    public static readonly Color LearnMint = Color.FromArgb("#8FD6C2");
    public static readonly Color OnAccent = Color.FromArgb("#12262B");

    public static readonly Color ParentBg = Color.FromArgb("#F1F5F4");
    public static readonly Color ParentCard = Colors.White;
    public static readonly Color ParentText = Color.FromArgb("#12262B");
    public static readonly Color ParentQuiet = Color.FromArgb("#48605F");
    public static readonly Color ParentButton = Color.FromArgb("#0E6B66");
    public static readonly Color Destructive = Color.FromArgb("#A32D22");
    public static readonly Color ParentLine = Color.FromArgb("#D5E0DE");
    public static readonly Color ParentMuted = Color.FromArgb("#DDE4E3");

    public static readonly Color[] ChapterColors =
    [
        Color.FromArgb("#F2D49B"), Color.FromArgb("#F2AE96"), Color.FromArgb("#A8D89B"), Color.FromArgb("#B7C6F0"),
        Color.FromArgb("#E8C3E8"), Color.FromArgb("#BFE3E8")
    ];

    public const string Regular = "OpenSansRegular";
    public const string Semibold = "OpenSansSemibold";
}

public static class Icons
{
    public const string Home = "M3 9l9-7 9 7v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M9 22V12h6v10";
    public const string Loop = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M10 8l6 4-6 4z";
    public const string Book = "M2 3h6a4 4 0 0 1 4 4v14a3 3 0 0 0-3-3H2z M22 3h-6a4 4 0 0 0-4 4v14a3 3 0 0 1 3-3h7z";
    public const string Sliders = "M4 21v-7 M4 10V3 M12 21v-9 M12 8V3 M20 21v-5 M20 12V3 M1 14h6 M9 8h6 M17 16h6";
    public const string ChevronLeft = "M15 18l-6-6 6-6";
    public const string ChevronRight = "M9 18l6-6-6-6";
    public const string Close = "M18 6L6 18 M6 6l12 12";
    public const string Replay = "M1 4v6h6 M3.51 15a9 9 0 1 0 2.13-9.36L1 10";
    public const string Clock = "M12 2a10 10 0 1 0 0.01 0z M12 6v6l4 2";
    public const string List = "M8 6h13 M8 12h13 M8 18h13 M3 6h1 M3 12h1 M3 18h1";
    public const string Volume = "M11 5L6 9H2v6h4l5 4V5z M19.07 4.93a10 10 0 0 1 0 14.14 M15.54 8.46a5 5 0 0 1 0 7.07";
    public const string Plus = "M12 5v14 M5 12h14";
    public const string Minus = "M5 12h14";
    public const string Play = "M7 4l13 8-13 8z";
    public const string Paper = "M5 3h9l5 5v13H5z M14 3v5h5";
    public const string Pencil = "M17 3l4 4L8 20l-5 1 1-5z M14 6l4 4";
    public const string Sprout = "M12 22V12 M12 12C12 7 8 5 3 5c0 5 3 7 9 7z M12 14c0-4 3-6 8-6 0 5-3 6-8 6z";
    public const string Shirt = "M8 3l-5 3 2 4 3-1v12h8V9l3 1 2-4-5-3a4 4 0 0 1-8 0z";
    public const string Check = "M20 6L9 17l-5-5";
    public const string CrossMark = "M18 6L6 18 M6 6l12 12";
}

public static class UI
{
    /// <summary>A line-art icon from a path. Stroke only, round ends.</summary>
    public static View Icon(string data, Color color, double size = 24, double stroke = 2)
    {
        Path p = new()
        {
            Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(data)!,
            Stroke = new SolidColorBrush(color),
            StrokeThickness = stroke,
            StrokeLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Aspect = Stretch.Uniform,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            WidthRequest = size * 0.85,
            HeightRequest = size * 0.85,
        };
        return new Grid { WidthRequest = size, HeightRequest = size, Children = { p }, InputTransparent = true };
    }

    public static Label Text(string text, double size = 16, Color? color = null, bool bold = false, TextAlignment align = TextAlignment.Start, int lines = 0)
    {
        if (size < 14) size = 14;   // nothing under 14
        return new Label
        {
            Text = text,
            FontSize = size,
            TextColor = color ?? Theme.ChildText,
            FontFamily = bold ? Theme.Semibold : Theme.Regular,
            HorizontalTextAlignment = align,
            MaxLines = lines == 0 ? int.MaxValue : lines,
            LineBreakMode = lines == 0 ? LineBreakMode.WordWrap : LineBreakMode.TailTruncation,
        };
    }

    public static Border Card(View content, Color bg, double radius = 16, Thickness? padding = null, Color? stroke = null, double strokeWidth = 0) => new()
    {
        Content = content,
        BackgroundColor = bg,
        Padding = padding ?? new Thickness(16),
        StrokeShape = new RoundRectangle { CornerRadius = radius },
        Stroke = stroke != null ? new SolidColorBrush(stroke) : null,
        StrokeThickness = strokeWidth,
    };

    /// <summary>A filled button at least 44 high; the child's main button is 60.</summary>
    public static Button Primary(string text, Color bg, Color fg, Action onClick, double height = 52)
    {
        Button b = new()
        {
            Text = text, BackgroundColor = bg, TextColor = fg, FontFamily = Theme.Semibold, FontSize = 17,
            HeightRequest = Math.Max(height, 44), CornerRadius = (int)(Math.Max(height, 44) / 2), Padding = new Thickness(20, 0),
        };
        b.Clicked += (_, _) => onClick();
        return b;
    }

    public static Button Outline(string text, Color line, Color fg, Action onClick, double height = 52)
    {
        Button b = new()
        {
            Text = text, BackgroundColor = Colors.Transparent, TextColor = fg, FontFamily = Theme.Semibold, FontSize = 17,
            BorderColor = line, BorderWidth = 2, HeightRequest = Math.Max(height, 44), CornerRadius = (int)(Math.Max(height, 44) / 2),
        };
        b.Clicked += (_, _) => onClick();
        return b;
    }

    public static Button Quiet(string text, Color bg, Color fg, Action onClick, double height = 48)
    {
        Button b = new() { Text = text, BackgroundColor = bg, TextColor = fg, FontFamily = Theme.Semibold, FontSize = 16, HeightRequest = Math.Max(height, 44), CornerRadius = 12 };
        b.Clicked += (_, _) => onClick();
        return b;
    }

    public static Label LinkText(string text, Color color, Action onClick)
    {
        Label l = Text(text, 15, color, bold: true, align: TextAlignment.Center);
        l.TextDecorations = TextDecorations.Underline;
        l.Padding = new Thickness(8, 12);
        l.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(onClick) });
        return l;
    }

    /// <summary>Round dark button with a line icon and a caption beneath, as on the lesson step.</summary>
    public static View RoundAction(string icon, string caption, Action onTap)
    {
        Border circle = new()
        {
            BackgroundColor = Color.FromArgb("#CC12262B"), WidthRequest = 56, HeightRequest = 56,
            StrokeShape = new RoundRectangle { CornerRadius = 28 }, StrokeThickness = 0,
            Content = Icon(icon, Colors.White, 26),
        };
        VerticalStackLayout box = new() { Spacing = 2, HorizontalOptions = LayoutOptions.End, Children = { circle, Text(caption, 14, Colors.White, align: TextAlignment.Center) } };
        box.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(onTap) });
        return box;
    }

    public static View Pill(string text, Color bg, Color fg)
    {
        return new Border
        {
            BackgroundColor = bg, Padding = new Thickness(14, 8), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 20 },
            HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start,
            Content = Text(text, 14, fg, bold: true),
        };
    }

    public static Entry Field(string placeholder, Keyboard? keyboard = null, bool password = false)
    {
        return new Entry
        {
            Placeholder = placeholder, Keyboard = keyboard ?? Keyboard.Default, IsPassword = password, FontSize = 17, FontFamily = Theme.Regular,
            TextColor = Theme.ParentText, PlaceholderColor = Theme.ParentQuiet, HeightRequest = 52, BackgroundColor = Colors.White,
        };
    }

    public static Border FieldBox(Entry e) => new()
    {
        Content = e, Padding = new Thickness(12, 0), BackgroundColor = Colors.White, Stroke = new SolidColorBrush(Theme.ParentLine), StrokeThickness = 1.5,
        StrokeShape = new RoundRectangle { CornerRadius = 12 }
    };

    public static ScrollView Scroll(View content) => new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Never };
}
