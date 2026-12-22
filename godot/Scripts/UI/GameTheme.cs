using Godot;

namespace SupermarketTycoon.UI;

/// <summary>
/// The look of the interface: one theme, built in code, that every window, button and dialog inherits.
/// Change a colour here and the whole game follows.
/// </summary>
public static class GameTheme
{
    public static readonly Color Panel = new("#18222f");
    public static readonly Color PanelRaised = new("#223042");
    public static readonly Color Line = new("#34465c");
    public static readonly Color Text = new("#e9eff6");
    public static readonly Color Muted = new("#9fb0c3");
    public static readonly Color Accent = new("#2fa66a");
    public static readonly Color AccentBright = new("#46c987");
    public static readonly Color Gold = new("#ffd166");
    public static readonly Color Bad = new("#ff8a75");

    private static Theme? _theme;

    public static Font Regular => GD.Load<Font>("res://Assets/Fonts/Inter-Medium.otf");
    public static Font SemiBold => GD.Load<Font>("res://Assets/Fonts/Inter-SemiBold.otf");
    public static Font Bold => GD.Load<Font>("res://Assets/Fonts/Inter-Bold.otf");

    public static Theme Shared => _theme ??= Build();

    public static StyleBoxFlat Box(Color fill, int radius = 6, int padX = 10, int padY = 5, Color? border = null, int borderWidth = 0) => new()
    {
        BgColor = fill,
        CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
        ContentMarginLeft = padX, ContentMarginRight = padX, ContentMarginTop = padY, ContentMarginBottom = padY,
        BorderColor = border ?? Colors.Transparent,
        BorderWidthLeft = borderWidth, BorderWidthRight = borderWidth, BorderWidthTop = borderWidth, BorderWidthBottom = borderWidth,
        AntiAliasing = true,
    };

    /// <summary>A floating card with a soft shadow, for windows that sit over the world.</summary>
    public static StyleBoxFlat Card(int radius = 10)
    {
        StyleBoxFlat box = Box(Panel, radius, 0, 0, Line, 1);
        box.ShadowColor = new Color(0, 0, 0, 0.35f);
        box.ShadowSize = 14;
        box.ShadowOffset = new Vector2(0, 4);
        return box;
    }

    private static Theme Build()
    {
        var t = new Theme { DefaultFont = Regular, DefaultFontSize = 15 };

        // Panels.
        StyleBoxFlat bar = Box(new Color(Panel, 0.96f), 8, 0, 0, Line, 1);
        bar.ShadowColor = new Color(0, 0, 0, 0.22f);
        bar.ShadowSize = 6;
        t.SetStylebox("panel", "PanelContainer", bar);
        t.SetStylebox("panel", "Panel", Box(Panel, 8));

        // Text.
        t.SetColor("font_color", "Label", Text);
        t.SetColor("font_color", "RichTextLabel", Text);

        // Buttons of every kind.
        foreach (string type in new[] { "Button", "OptionButton", "MenuButton" })
        {
            t.SetStylebox("normal", type, Box(PanelRaised, 6, 11, 5, Line, 1));
            t.SetStylebox("hover", type, Box(new Color("#2d4058"), 6, 11, 5, new Color("#4d6785"), 1));
            t.SetStylebox("pressed", type, Box(Accent, 6, 11, 5, AccentBright, 1));
            t.SetStylebox("hover_pressed", type, Box(new Color("#37b878"), 6, 11, 5, AccentBright, 1));
            t.SetStylebox("disabled", type, Box(new Color(PanelRaised, 0.45f), 6, 11, 5, new Color(Line, 0.4f), 1));
            t.SetStylebox("focus", type, Box(Colors.Transparent, 6, 11, 5, AccentBright, 1));
            t.SetColor("font_color", type, Text);
            t.SetColor("font_hover_color", type, Colors.White);
            t.SetColor("font_pressed_color", type, Colors.White);
            t.SetColor("font_hover_pressed_color", type, Colors.White);
            t.SetColor("font_focus_color", type, Text);
            t.SetColor("font_disabled_color", type, new Color(Muted, 0.55f));
        }

        foreach (string type in new[] { "CheckBox", "CheckButton" })
        {
            t.SetStylebox("normal", type, Box(Colors.Transparent, 6, 4, 3));
            t.SetStylebox("hover", type, Box(new Color(1, 1, 1, 0.05f), 6, 4, 3));
            t.SetStylebox("pressed", type, Box(Colors.Transparent, 6, 4, 3));
            t.SetStylebox("hover_pressed", type, Box(new Color(1, 1, 1, 0.05f), 6, 4, 3));
            t.SetColor("font_color", type, Text);
            t.SetColor("font_pressed_color", type, Text);
            t.SetColor("font_hover_pressed_color", type, Colors.White);
        }

        // Tick boxes and switches, drawn so that "off" is as plain to see as "on".
        const string box = "<rect x='1.5' y='1.5' width='17' height='17' rx='4' fill='{0}' stroke='{1}' stroke-width='1.6'/>{2}";
        const string tick = "<path d='M5.5 10.4 L8.8 13.6 L14.8 6.8' fill='none' stroke='white' stroke-width='2.2' stroke-linecap='round' stroke-linejoin='round'/>";
        t.SetIcon("checked", "CheckBox", Svg(20, 20, string.Format(box, "#2fa66a", "#46c987", tick)));
        t.SetIcon("unchecked", "CheckBox", Svg(20, 20, string.Format(box, "#101822", "#6b8199", "")));
        t.SetIcon("checked_disabled", "CheckBox", Svg(20, 20, string.Format(box, "#28503c", "#3c6b53", tick)));
        t.SetIcon("unchecked_disabled", "CheckBox", Svg(20, 20, string.Format(box, "#101822", "#3a4959", "")));
        t.SetConstant("h_separation", "CheckBox", 9);
        const string track = "<rect x='1' y='1' width='40' height='20' rx='10' fill='{0}' stroke='{1}' stroke-width='1.4'/><circle cx='{2}' cy='11' r='7' fill='white'/>";
        foreach (string state in new[] { "", "_mirrored", "_disabled", "_disabled_mirrored" })
        {
            t.SetIcon("checked" + state, "CheckButton", Svg(42, 22, string.Format(track, "#2fa66a", "#46c987", 31)));
            t.SetIcon("unchecked" + state, "CheckButton", Svg(42, 22, string.Format(track, "#2b394a", "#6b8199", 11)));
        }

        // Typing.
        foreach (string type in new[] { "LineEdit", "TextEdit" })
        {
            t.SetStylebox("normal", type, Box(new Color("#101822"), 6, 10, 5, Line, 1));
            t.SetStylebox("focus", type, Box(new Color("#101822"), 6, 10, 5, AccentBright, 1));
            t.SetStylebox("read_only", type, Box(new Color("#101822"), 6, 10, 5, new Color(Line, 0.5f), 1));
            t.SetColor("font_color", type, Text);
        }

        // Lists, tables and tabs.
        foreach (string type in new[] { "ItemList", "Tree" })
        {
            t.SetStylebox("panel", type, Box(new Color("#121b26"), 6, 6, 6, Line, 1));
            t.SetStylebox("selected", type, Box(new Color(Accent, 0.45f), 4, 4, 2));
            t.SetStylebox("selected_focus", type, Box(new Color(Accent, 0.55f), 4, 4, 2));
            t.SetStylebox("hovered", type, Box(new Color(1, 1, 1, 0.05f), 4, 4, 2));
            t.SetStylebox("focus", type, new StyleBoxEmpty());
            t.SetColor("font_color", type, new Color("#d5dfea"));
            t.SetColor("font_selected_color", type, Colors.White);
            t.SetColor("guide_color", type, new Color(1, 1, 1, 0.05f));
        }

        t.SetStylebox("title_button_normal", "Tree", Box(PanelRaised, 3, 6, 4));
        t.SetStylebox("title_button_hover", "Tree", Box(new Color("#2d4058"), 3, 6, 4));
        t.SetStylebox("title_button_pressed", "Tree", Box(Accent, 3, 6, 4));
        t.SetColor("title_button_color", "Tree", Muted);
        t.SetFont("title_button_font", "Tree", SemiBold);
        t.SetStylebox("panel", "TabContainer", Box(new Color("#1c2836"), 8, 10, 10, Line, 1));
        foreach (string type in new[] { "TabContainer", "TabBar" })
        {
            t.SetStylebox("tab_selected", type, Box(Accent, 6, 14, 6));
            t.SetStylebox("tab_unselected", type, Box(PanelRaised, 6, 14, 6));
            t.SetStylebox("tab_hovered", type, Box(new Color("#2d4058"), 6, 14, 6));
            t.SetStylebox("tab_focus", type, new StyleBoxEmpty());
            t.SetColor("font_selected_color", type, Colors.White);
            t.SetColor("font_unselected_color", type, Muted);
        }

        // Pop-ups, tooltips and message boxes.
        t.SetStylebox("panel", "PopupMenu", Box(Panel, 8, 6, 6, Line, 1));
        t.SetStylebox("hover", "PopupMenu", Box(new Color(Accent, 0.6f), 4, 6, 3));
        t.SetColor("font_color", "PopupMenu", Text);
        t.SetStylebox("panel", "PopupPanel", Box(Panel, 8, 6, 6, Line, 1));
        t.SetStylebox("panel", "TooltipPanel", Box(new Color("#0d141d"), 6, 10, 7, Line, 1));
        t.SetColor("font_color", "TooltipLabel", Text);
        t.SetFontSize("font_size", "TooltipLabel", 14);
        t.SetStylebox("panel", "AcceptDialog", Box(Panel, 0, 14, 12));
        StyleBoxFlat border = Box(PanelRaised, 10, 0, 0, Line, 1);
        border.ExpandMarginTop = 34;
        border.ExpandMarginLeft = border.ExpandMarginRight = border.ExpandMarginBottom = 2;
        t.SetStylebox("embedded_border", "Window", border);
        t.SetStylebox("embedded_unfocused_border", "Window", border);
        t.SetColor("title_color", "Window", Text);
        t.SetFont("title_font", "Window", SemiBold);
        t.SetFontSize("title_font_size", "Window", 16);

        // Slim scroll bars, sliders and rules.
        foreach (string type in new[] { "VScrollBar", "HScrollBar" })
        {
            t.SetStylebox("scroll", type, Box(new Color(1, 1, 1, 0.04f), 5, 4, 4));
            t.SetStylebox("grabber", type, Box(new Color("#45596f"), 5, 4, 4));
            t.SetStylebox("grabber_highlight", type, Box(new Color("#5d7792"), 5, 4, 4));
            t.SetStylebox("grabber_pressed", type, Box(Accent, 5, 4, 4));
        }

        t.SetStylebox("slider", "HSlider", Box(new Color("#101822"), 4, 0, 3));
        t.SetStylebox("grabber_area", "HSlider", Box(Accent, 4, 0, 3));
        t.SetStylebox("grabber_area_highlight", "HSlider", Box(AccentBright, 4, 0, 3));
        t.SetStylebox("background", "ProgressBar", Box(new Color("#101822"), 5, 0, 0));
        t.SetStylebox("fill", "ProgressBar", Box(Accent, 5, 0, 0));
        t.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = new Color(Line, 0.8f), Thickness = 1 });
        t.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = new Color(Line, 0.8f), Thickness = 1, Vertical = true });
        return t;
    }

    /// <summary>A small icon from SVG shapes, drawn at twice its size so it stays sharp when the interface is scaled up.</summary>
    private static Texture2D Svg(int width, int height, string shapes)
    {
        var image = new Image();
        image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' width='{width}' height='{height}' viewBox='0 0 {width} {height}'>{shapes}</svg>", 2f);
        ImageTexture texture = ImageTexture.CreateFromImage(image);
        texture.SetSizeOverride(new Vector2I(width, height));
        return texture;
    }

    /// <summary>A heading in the bold face.</summary>
    public static Label Title(string text, int size)
    {
        var label = new Label { Text = text };
        label.AddThemeFontOverride("font", Bold);
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }

    /// <summary>Makes a button the main action of its window.</summary>
    public static Button Primary(Button button)
    {
        button.AddThemeStyleboxOverride("normal", Box(Accent, 6, 14, 6, AccentBright, 1));
        button.AddThemeStyleboxOverride("hover", Box(new Color("#37b878"), 6, 14, 6, AccentBright, 1));
        button.AddThemeStyleboxOverride("pressed", Box(new Color("#25895a"), 6, 14, 6, AccentBright, 1));
        button.AddThemeColorOverride("font_color", Colors.White);
        button.AddThemeFontOverride("font", SemiBold);
        return button;
    }
}
