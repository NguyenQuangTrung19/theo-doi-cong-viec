using System.Windows;
using System.Windows.Media;

namespace DangUy;

public static class ButtonIcon
{
    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.RegisterAttached("Glyph", typeof(Geometry), typeof(ButtonIcon));

    public static void SetGlyph(DependencyObject element, Geometry? value) => element.SetValue(GlyphProperty, value);

    public static Geometry? GetGlyph(DependencyObject element) => (Geometry?)element.GetValue(GlyphProperty);
}
