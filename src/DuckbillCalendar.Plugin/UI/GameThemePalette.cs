using System.Numerics;

namespace DuckbillCalendar.Plugin;

// Kept identical across the three plugins apart from the namespace. No runtime dependency between plugins.
internal sealed record GameThemePalette(bool Light, Vector4 Surface, Vector4 Inset, Vector4 Field,
    Vector4 Input, Vector4 Text, Vector4 Muted, Vector4 Border, Vector4 Accent, Vector4 Selection)
{
    public const float OverlayOpacity = .985f;
    public const int DefaultBrightness = 100, DefaultDepth = 50, DefaultTransparency = 5;
    public const int MinBrightness = 80, MaxBrightness = 120;
    public float Depth { get; init; } = .5f;
    private static readonly GameThemePalette Smoke = new(false, Hex(0x383b40, .95f), Hex(0x24272c, .58f), Hex(0x494c52), Hex(0x292c31),
        Hex(0xf2efe8), Hex(0xc0bcb5), Hex(0x85827b), Hex(0xf0cb78), Hex(0x595d64));
    private static readonly GameThemePalette Pearl = new(true, Hex(0xd0d2d3, .95f), Hex(0xb7bbbf, .50f), Hex(0xbec1c4), Hex(0xe1e3e4),
        Hex(0x40352f), Hex(0x645c56), Hex(0x8d8982), Hex(0x916521), Hex(0xaeb2b7));
    private static (int Brightness, int Depth, int Transparency, GameThemePalette Palette)? smokeCache, pearlCache;
    public static int NormalizeBrightness(int value) => Math.Clamp(value, MinBrightness, MaxBrightness);
    public static int NormalizeDepth(int value) => Math.Clamp(value, 0, 100);
    public static int NormalizeTransparency(int value) => Math.Clamp(value, 0, 50);
    public static GameThemePalette For(bool light, int brightness = DefaultBrightness, int depth = DefaultDepth, int transparency = DefaultTransparency)
    {
        brightness = NormalizeBrightness(brightness); depth = NormalizeDepth(depth); transparency = NormalizeTransparency(transparency);
        ref var cache = ref (light ? ref pearlCache : ref smokeCache);
        if (cache is { } hit && hit.Brightness == brightness && hit.Depth == depth && hit.Transparency == transparency) return hit.Palette;
        var basis = light ? Pearl : Smoke;
        var amount = (brightness - DefaultBrightness) / 20f;
        Vector4 SurfaceColor(Vector4 color) => Vector4.Lerp(color,
            (amount >= 0 ? Vector4.One : Vector4.Zero) with { W = color.W }, Math.Abs(amount) * (amount >= 0 ? .15f : .22f));
        Vector4 TextColor(Vector4 color) => Vector4.Lerp(color,
            (light ? Vector4.Zero : Vector4.One) with { W = color.W }, Math.Max(0, light ? -amount : amount) * .15f);
        var palette = basis with { Surface = SurfaceColor(basis.Surface) with { W = 1 - transparency / 100f }, Inset = SurfaceColor(basis.Inset),
            Field = SurfaceColor(basis.Field), Input = SurfaceColor(basis.Input), Selection = SurfaceColor(basis.Selection),
            Border = SurfaceColor(basis.Border), Text = TextColor(basis.Text), Muted = TextColor(basis.Muted), Depth = depth / 100f };
        cache = (brightness, depth, transparency, palette);
        return palette;
    }
    public Vector4 Hover => Vector4.Lerp(Field, Light ? Vector4.One : Hex(0x8b8d90), .22f);
    public Vector4 Pressed => Vector4.Lerp(Input, Field, .35f);
    public static Vector4 Hex(uint rgb, float alpha = 1) => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, alpha);
}
