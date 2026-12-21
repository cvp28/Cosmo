using System.Runtime.InteropServices;
using System.Text;

namespace Cosmo;

[StructLayout(LayoutKind.Auto)]
public readonly struct Pixel(int Index, Rune Character, Color24 Foreground, Color24 Background, byte Style)
{
	public readonly int Index = Index;
	
	public readonly Rune Character = Character;

	public readonly Color24 Foreground = Foreground;
	public readonly Color24 Background = Background;
	
	public readonly byte Style = Style;

	public static bool operator ==(Pixel x, Pixel y)
    {
        return x.Index == y.Index
            && x.Character == y.Character
            && x.Foreground == y.Foreground
            && x.Background == y.Background
            && x.Style == y.Style;
    }

    public static bool operator !=(Pixel x, Pixel y)
        => !(x == y);

	// These are just so that the compiler warnings would shut the fuck up
	// at no point should either of these methods be used by the renderer for determining pixel equality
	public override bool Equals(object obj)
	{
		return obj is Pixel pixel &&
			   Index == pixel.Index &&
			   Character.Equals(pixel.Character) &&
			   Foreground.Equals(pixel.Foreground) &&
			   Background.Equals(pixel.Background) &&
			   Style == pixel.Style;
	}

	public override int GetHashCode() => HashCode.Combine(Index, Character, Foreground, Background, Style);
}