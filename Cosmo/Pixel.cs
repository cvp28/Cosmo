
using System.Runtime.InteropServices;
using System.Text;

namespace Cosmo;

[StructLayout(LayoutKind.Auto)]
public readonly struct Pixel
{
	public readonly int Index;
	
	public readonly Rune Character;

	public readonly Color24 Foreground;
	public readonly Color24 Background;
	
	public readonly byte Style;
	
	public Pixel(int Index, Rune Character, Color24 Foreground, Color24 Background, byte Style)
	{
		this.Index = Index;
		this.Character = Character;
		this.Foreground = Foreground;
		this.Background = Background;
		this.Style = Style;
	}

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
}