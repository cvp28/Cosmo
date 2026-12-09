
namespace Cosmo;

public readonly struct Pixel
{
	public readonly int Index;
	
	public readonly char Character;

	public readonly Color24 Foreground;
	public readonly Color24 Background;
	
	public readonly byte Style;
	
	internal Pixel(int Index, char Character, Color24 Foreground, Color24 Background, byte Style)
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