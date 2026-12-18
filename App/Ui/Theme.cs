using System.Windows;
using System.Windows.Media;
using CTool.Core;

namespace CTool.Ui;

/// <summary>Light/dark palette and accent color. Brushes are recolored in place, so open windows update live.</summary>
public static class Theme
{
    public static bool Light => Store.Config.Theme == "light";

    // key -> (dark, light)
    static readonly (string Key, string Dark, string Light)[] Base =
    {
        ("BgBrush",          "#0F1015", "#EDF0F5"),
        ("SideBrush",        "#0B0C10", "#F8F9FC"),
        ("CardBrush",        "#171821", "#FFFFFF"),
        ("CardHoverBrush",   "#20222D", "#F1F3F8"),
        ("LineBrush",        "#252734", "#DFE3EC"),
        ("LineHoverBrush",   "#363A4D", "#C5CCDB"),
        ("TextBrush",        "#F1F2F7", "#0F1522"),
        ("SubBrush",         "#8F94A8", "#566073"),
        ("SafeBrush",        "#34D399", "#059669"),
        ("CarefulBrush",     "#FBBF24", "#B45309"),
        ("RiskyBrush",       "#F87171", "#DC2626"),
        ("DangerBgBrush",    "#3A1F22", "#FDECEC"),
        ("DangerTextBrush",  "#FFB4AE", "#B91C1C"),
        ("CheckBorderBrush", "#5A5A68", "#9AA2B4"),
        ("ThumbBrush",       "#45454F", "#C5C9D4"),
        ("AltRowBrush",      "#19191F", "#F7F8FB"),
        ("InsetBrush",       "#12131A", "#F3F5F9"),
        ("OverlayBrush",     "#990A0B10", "#99E9EBF2"),
        ("PopupBrush",       "#1F2230", "#FFFFFF"),
        ("SafeSoftBrush",    "#173A2E", "#D9F5EA"),
        ("CarefulSoftBrush", "#3A2F14", "#FDF0D5"),
        ("HeroSubBrush",     "#C9CCE0", "#4A5068"),
        ("GlassBrush",       "#22FFFFFF", "#B3FFFFFF"),
        ("GlassLineBrush",   "#33FFFFFF", "#1F000000"),
        // Buttons and nav hover: raised in dark, white with a border in light.
        ("ButtonBrush",      "#20222D", "#FFFFFF"),
        ("NavHoverBrush",    "#171821", "#ECEFF5"),
    };

    public record Accent(string Key, string Ar, string En, string From, string To, string Solid,
        string SoftDark, string SoftLight, string HeroDark, string HeroLight, string KickDark, string KickLight,
        string NumDark, string NumLight, string LineDark, string LineLight);

    public static readonly Accent[] Accents =
    {
        new("blue",   "أزرق وبنفسجي", "Blue & violet", "#5B8CFF", "#8B5CF6", "#6C8CFF", "#1D2442", "#E6EBFF", "#1E2550,#2A1B4A", "#E3E9FF,#EEE6FF", "#B8C2FF", "#4F46E5", "#9DB4FF", "#4F6BF5", "#2E3358", "#D6DCF7"),
        new("green",  "أخضر وتركواز", "Green & teal",  "#10B981", "#06B6D4", "#22C59A", "#13332C", "#DDF6EE", "#0F3A33,#0E2F3C", "#DDF7EE,#DDF2F7", "#9BE8CF", "#047857", "#6EE7C2", "#059669", "#1E4A42", "#C7EBDF"),
        new("orange", "برتقالي وبمبي", "Sunset",       "#F97316", "#EC4899", "#FB7C4B", "#3A2318", "#FFE8DC", "#45230F,#3F1530", "#FFE8DA,#FDE2F0", "#FFC7A8", "#C2410C", "#FFB088", "#EA580C", "#5A3322", "#F6D5C4"),
        new("pink",   "بمبي وبنفسجي", "Pink & violet", "#EC4899", "#8B5CF6", "#F062A8", "#3A1A30", "#FCE4F1", "#451A3A,#2A1B4A", "#FDE2F0,#EEE6FF", "#F9B4D9", "#BE185D", "#F79BCB", "#DB2777", "#5A2A4C", "#F3CFE2"),
    };

    public static Accent Current => Accents.FirstOrDefault(a => a.Key == Store.Config.Accent) ?? Accents[0];
    public static Color AccentColor => C(Current.Solid);
    public static Color Color(string key) => ((SolidColorBrush)Application.Current.Resources[key]).Color;

    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static void Apply()
    {
        var r = Application.Current.Resources;
        bool l = Light;
        foreach (var (key, dark, light) in Base) Solid(r, key, C(l ? light : dark));

        var a = Current;
        // On white, the bright accent is too faint for text and links; light uses its deeper shade.
        Solid(r, "AccentBrush", C(l ? a.NumLight : a.Solid));
        Solid(r, "AccentSoftBrush", C(l ? a.SoftLight : a.SoftDark));
        Solid(r, "HeroKickerBrush", C(l ? a.KickLight : a.KickDark));
        Solid(r, "HeroNumberBrush", C(l ? a.NumLight : a.NumDark));
        Solid(r, "HeroLineBrush", C(l ? a.LineLight : a.LineDark));
        Gradient(r, "AccentGradient", C(a.From), C(a.To));
        var hero = (l ? a.HeroLight : a.HeroDark).Split(',');
        Gradient(r, "HeroGradient", C(hero[0]), C(hero[1]), C(l ? "#FFFFFF" : "#171821"));
        r["AppFlow"] = L.En ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        // Light cards float on a soft shadow; dark cards don't need one.
        if (r["CardShadow"] is System.Windows.Media.Effects.DropShadowEffect s && !s.IsFrozen) s.Opacity = l ? 0.07 : 0;

    }

    static void Solid(ResourceDictionary r, string key, Color c)
    {
        if (r[key] is SolidColorBrush b && !b.IsFrozen) b.Color = c;
        else r[key] = new SolidColorBrush(c);
    }

    static void Gradient(ResourceDictionary r, string key, params Color[] stops)
    {
        if (r[key] is LinearGradientBrush g && !g.IsFrozen && g.GradientStops.Count == stops.Length)
        {
            for (int i = 0; i < stops.Length; i++) g.GradientStops[i].Color = stops[i];
            return;
        }
        var n = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        double[] at = stops.Length == 3 ? new[] { 0, 0.6, 1 } : new double[] { 0, 1 };
        for (int i = 0; i < stops.Length; i++) n.GradientStops.Add(new GradientStop(stops[i], at[i]));
        r[key] = n;
    }
}
