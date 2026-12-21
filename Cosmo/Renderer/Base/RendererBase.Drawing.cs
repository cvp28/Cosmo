
using System.Text;

namespace Cosmo;

public partial class RendererBase
{
	public Color24 DefaultForeground { get; set; } = Color24.White;
	public Color24 DefaultBackground { get; set; } = Color24.Black;
	
	// Experimental "Run-based" writing API
	public void WriteAt(int X, int Y, params ReadOnlySpan<Run> Runs)
	{
		int CurrentX = X;

		Run State = new()
		{
			Foreground = DefaultForeground,
			Background = DefaultBackground,
			Style = Style.None
		};
		
		foreach (var Run in Runs)
		{
			if (Run.Foreground is not null)
				State.Foreground = Run.Foreground;

			if (Run.Background is not null)
				State.Background = Run.Background;

			if (Run.Style is not null)
				State.Style = Run.Style;
			
			if (Run.Text is not null)
			{
				WriteAt(CurrentX, Y, Run.Text, State.Foreground.Value, State.Background.Value, State.Style.Value);
				CurrentX += Run.Text.Length;
			}
		}
	}

	public void WriteAt(int X, int Y, string Text) => WriteAt(X, Y, Text, DefaultForeground, DefaultBackground, Style.None);
	
	public void WriteAt(int X, int Y, Rune Character) => WriteAt(X, Y, Character, DefaultForeground, DefaultBackground, Style.None);
	
	public void WriteAt(int X, int Y, string Text, Color24 Foreground, Color24 Background, Style Style)
	{
		int i = 0;
		foreach (var rune in Text.EnumerateRunes())
		{
			WriteAt(X + i, Y, rune, Foreground, Background, Style);
			i++;
		}
	}
	
	public void WriteAt(int X, int Y, Rune Character, Color24 Foreground, Color24 Background, Style Style)
	{
		int Index = ScreenToIndex(X, Y);
		TryModifyPixel(Index, Character, Foreground, Background, (byte) Style);
	}
	
	public void DrawBox(int X, int Y, int Width, int Height)
	{
		var TopLeftIndex = ScreenToIndex(X, Y);
		var TopRightIndex = ScreenToIndex(X + Width - 1, Y);
		var BottomLeftIndex = ScreenToIndex(X, Y + Height - 1);
		var BottomRightIndex = ScreenToIndex(X + Width - 1, Y + Height - 1);
		
		TryModifyPixel(TopLeftIndex, (Rune) '╭', Color24.White, Color24.Black, 0);
		TryModifyPixel(TopRightIndex, (Rune) '╮', Color24.White, Color24.Black, 0);
		TryModifyPixel(BottomLeftIndex, (Rune) '╰', Color24.White, Color24.Black, 0);
		TryModifyPixel(BottomRightIndex, (Rune) '╯', Color24.White, Color24.Black, 0);
		
		for (int i = 0; i < Width - 2; i++)
		{
			var TopIndex = ScreenToIndex(X + 1 + i, Y);
			var BottomIndex = ScreenToIndex(X + 1 + i, Y + Height - 1);
			
			TryModifyPixel(TopIndex, (Rune) '─', Color24.White, Color24.Black, 0);
			TryModifyPixel(BottomIndex, (Rune) '─', Color24.White, Color24.Black, 0);
		}
		
		for (int i = 1; i < Height - 1; i++)
		{
			var NextLeftIndex = ScreenToIndex(X, Y + i);
			var NextRightIndex = ScreenToIndex(X + Width - 1, Y + i);
			
			TryModifyPixel(NextLeftIndex, (Rune) '│', Color24.White, Color24.Black, 0);
			TryModifyPixel(NextRightIndex, (Rune) '│', Color24.White, Color24.Black, 0);
		}
	}
	
	public void DrawLine(int x1, int y1, int x2, int y2)
	{
		// Blatantly stolen from DotDotDot on GitHub
		// Testing purposes only
		
		// Bresenham's line algorithm
		int x_diff = x1 > x2 ? x1 - x2 : x2 - x1;
		int y_diff = y1 > y2 ? y1 - y2 : y2 - y1;
		int x_direction = x1 <= x2 ? 1 : -1;
		int y_direction = y1 <= y2 ? 1 : -1;

		int err = (x_diff > y_diff ? x_diff : -y_diff) / 2;
		while (true)
		{
			TryModifyPixel(ScreenToIndex(x1, y1), (Rune) '*', Color24.White, Color24.Black, 0);
			if (x1 == x2 && y1 == y2)
			{
				break;
			}
			int err2 = err;
			if (err2 > -x_diff)
			{
				err -= y_diff;
				x1 += x_direction;
			}
			if (err2 < y_diff)
			{
				err += x_diff;
				y1 += y_direction;
			}
		}
	}

	private readonly Rune[] RenderBlacklist = [ (Rune) '\n', (Rune) '\r', (Rune) '\t' ];

	public void DrawPixelBuffer2D(int X, int Y, int BufferWidth, in Span<Pixel> Buffer)
	{
		int StartIndex = ScreenToIndex(X, Y);

		for (int i = 0; i < Buffer.Length; i++)
		{
			var CurrentPixel = Buffer[i];

			(int OffY, int OffX) = Math.DivRem(i, BufferWidth);

			if (!RenderBlacklist.Contains(CurrentPixel.Character))
				TryModifyPixel(StartIndex + ScreenToIndex(OffX, OffY), CurrentPixel.Character, CurrentPixel.Foreground, CurrentPixel.Background, CurrentPixel.Style);
		}
	}
}

public struct Run
{
	// Null properties basically mean "fallback to previous state"
	public string Text			= null;
	public Color24? Foreground	= null;
	public Color24? Background	= null;
	public Style? Style			= null;

	public Run() { }

	public static bool AssumeImplicitForeground
	{
        get;

        set
		{
			field = value;
			ImplicitColorHandler = value ? Fg : Bg;
		}
	} = true;

	private static Func<Color24, Run> ImplicitColorHandler = Fg;

	public static Run Txt(string Text)				=> new() { Text = Text };

	public static Run Fg(byte R, byte G, byte B)	=> new() { Foreground = new(R, G, B) };
	public static Run Fg(Color24 Color)				=> new() { Foreground = Color };

	public static Run Bg(byte R, byte G, byte B)	=> new() { Background = new(R, G, B) };
	public static Run Bg(Color24 Color)				=> new() { Background = Color };

	public static Run St(Style Style)				=> new() { Style = Style };

	public static implicit operator Run(string Text)	=> Txt(Text);
	public static implicit operator Run(Color24 Color)	=> ImplicitColorHandler(Color);
	public static implicit operator Run(Style Style)	=> St(Style);
}