
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace Cosmo;

public unsafe abstract partial class RendererBase
{
	public int Width { get; protected set; }
	public int Height { get; protected set; }

	protected int TotalCellCount => Width * Height;

	public bool FrameRateLimiterEnabled { get; set; } = false;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	protected int ScreenToIndex(int X, int Y) => Y % Height * Width + (X % Width);
	protected int GetY(int Index) => Index / Width;

	protected Pixel LastPixel;

	protected static readonly nint OutputHandle = OperatingSystem.IsWindows() ? Interop.k32GetStdHandle(-11) : 1;

	public delegate void OutputDelegate(ReadOnlyMemory<byte> Buffer, int Length);
	protected readonly OutputDelegate RendererOutputDelegate;

	public RendererBase(int Width, int Height, OutputDelegate CustomOutputDelegate = null)
	{
		this.Width = Width;
		this.Height = Height;

		PrecacheSequences();

		#region Platform-specific Writing Delegates
		if (CustomOutputDelegate is not null) RendererOutputDelegate = CustomOutputDelegate;
		else if (OperatingSystem.IsWindows()) RendererOutputDelegate = WindowsStdoutDelegate;
		else if (OperatingSystem.IsLinux()) RendererOutputDelegate = LinuxStdoutDelegate;
		#endregion
	}

	protected void InititalizeTerminal()
	{
		Memory<byte> ClearSequence = new(Encoding.UTF8.GetBytes($"\u001b[0m\u001b[38;2;255;255;255m\u001b[48;2;0;0;0m{new string(' ', TotalCellCount)}\u001b[;H"));

		// Set up the screen state (set screen to full white on black and reset cursor to home)
		RendererOutputDelegate(ClearSequence, ClearSequence.Length);

		// Set up render state
		LastPixel = new(0, (Rune) ' ', Color24.White, Color24.Black, 0);
	}

	private static void WindowsStdoutDelegate(ReadOnlyMemory<byte> Buffer, int Length)
	{
		using var hBuffer = Buffer.Pin();
		Interop.k32WriteFile(OutputHandle, (byte*) hBuffer.Pointer, (uint) Length, out _, nint.Zero);
	}

	private static void LinuxStdoutDelegate(ReadOnlyMemory<byte> Buffer, int Length)
	{
		using var hBuffer = Buffer.Pin();
		_ = Interop.libcWrite(1, (byte*) hBuffer.Pointer, (uint) Length);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static TimeSpan ExecuteTimed(Action ActionToMeasure)
	{
		var start = Stopwatch.GetTimestamp();
		ActionToMeasure();
		return Stopwatch.GetElapsedTime(start);
	}

	public abstract void Flush();
	public abstract void Resize(int Width, int Height);
	public abstract void Refresh();
	protected abstract void TryModifyPixel(int Index, Rune Character, Color24 Foreground, Color24 Background, byte StyleMask);

	// Every possible combination of style transition is precomputed and pre-encoded to UTF8
	protected readonly Memory<byte>[,] StyleTransitionSequences = new Memory<byte>[256, 256];

	private void PrecacheSequences()
	{
		for (int r = 0; r < 256; r++)
			for (int s = 0; s < 256; s++)
				StyleTransitionSequences[r, s] = GetStyleTransitionSequence((byte) r, (byte) s);
	}

	/// <summary>
	/// <para>Takes two style masks: a current one and a new one and produces</para>
	/// <br/>
	/// <para>a reset mask (all of the styles that need to be reset)</para>
	/// <br/>
	/// <para>and a set mask (all of the styles that need to be set)</para>
	/// </summary>
	/// <param name="CurrentStyle">The currently applied style mask (all styles that have been flushed to the screen)</param>
	/// <param name="NewStyle">The desired style mask to be applied</param>
	/// <returns></returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	protected static (byte ResetMask, byte SetMask) MakeStyleTransitionMasks(byte CurrentStyle, byte NewStyle)
	{
		byte r = (byte) (~NewStyle & CurrentStyle);
		byte s = (byte) ((NewStyle | r) ^ CurrentStyle);

		return (r, s);
	}

	private byte[] GetStyleTransitionSequence(byte ResetMask, byte SetMask)
	{
		string temp = "\u001b[";

		if (ResetMask != 0)
			temp += GetResetSequence(ResetMask);

		temp += GetSetSequence(SetMask);

		temp = temp.TrimEnd(';');
		temp += 'm';

		return Encoding.UTF8.GetBytes(temp);
	}

	private string GetSetSequence(byte SetMask)
	{
		string temp = string.Empty;

		Span<Style> Codes = stackalloc Style[8];

		UnpackStyle(SetMask, ref Codes, out int Count);

		for (int i = 0; i < Count; i++)
			if ((SetMask & Codes[i].GetMask()) >= 1)
				temp += $"{Codes[i].GetCode()};";

		return temp;
	}

	private string GetResetSequence(byte ResetMask)
	{
		string temp = string.Empty;

		Span<Style> Codes = stackalloc Style[8];

		UnpackStyle(ResetMask, ref Codes, out int Count);

		for (int i = 0; i < Count; i++)
			if ((ResetMask & Codes[i].GetMask()) >= 1)
			{
				temp += $"{Codes[i].GetResetCode()};";
			}

		return temp;
	}

	/// <summary>
	/// <para>Gets every stylecode enum contained in the packed byte and returns them in "Dest"</para>
	/// <para>This allows client code to easily prevent heap allocations from parsing packed styles</para>
	/// <br/>
	/// <para>(Dest should be a minimum size of 8)</para>
	/// </summary>
	/// <param name="PackedStyle">Packed style byte</param>
	/// <param name="Dest">Unpacked style codes</param>
	/// <param name="Length">Count of style codes that were written to the span</param>
	private static void UnpackStyle(byte PackedStyle, ref Span<Style> Dest, out int Length)
	{
		if (Dest.Length < 8)
		{
			Length = 0;
			return;
		}

		int Index = 0;

		for (int i = 1; i != 128; i *= 2)
			if ((PackedStyle & i) >= 1)
			{
				Dest[Index] = (Style) i;
				Index++;
			}

		Length = Index;
	}
}