using System.Text;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Cosmo;

public unsafe partial class Renderer
{
	public int Width { get; private set; }
	public int Height { get; private set; }
	
	private int TotalCellCount => Width * Height;
	
	public int BufferDumpQuantity = 0;

	public bool FrameRateLimiterEnabled { get; set; } = false;

	public delegate void OutputDelegate(ReadOnlyMemory<byte> Buffer, int Length);

	public Renderer(int Width, int Height, OutputDelegate CustomOutputDelegate = null)
	{
		this.Width = Width;
		this.Height = Height;

		PrecacheSequences();

		#region Platform-specific Writing Delegates
		if (CustomOutputDelegate is not null)	RendererOutputDelegate = CustomOutputDelegate;
		else if (OperatingSystem.IsWindows())	RendererOutputDelegate = WindowsStdoutDelegate;
		else if (OperatingSystem.IsLinux())		RendererOutputDelegate = LinuxStdoutDelegate;
		#endregion

        #region Renderer Thread Delegates
        _MTAwaitRenderThreadFinish = MTAwaitRenderThreadFinish;

        _RTAwaitMainThreadFinish = RTAwaitMainThreadFinish;
        _RTAwaitWriteThreadFinish = RTAwaitWriteThreadFinish;
        _RTRenderFrame = RTRenderFrame;

        _WTAwaitRenderThreadFinish = WTAwaitRenderThreadFinish;
        _WTWriteFrame = WTWriteFrame;
        #endregion

		// This sounds kinda british...
		#region Threading Init
		//ThreadAffinity.PinCurrentThread(0);

		RenderThread = new(RenderThreadProc)
		{
			Name = "Render Thread",
			IsBackground = true,
			Priority = ThreadPriority.AboveNormal
		};

		WriteThread = new(WriteThreadProc)
		{
			Name = "Write Thread",
			IsBackground = true,
			Priority = ThreadPriority.Normal
		};
		
		RenderThread.Start();
		WriteThread.Start();
        #endregion

        InititalizeTerminal();
	}

	private static readonly nint OutputHandle = OperatingSystem.IsWindows() ? k32GetStdHandle(-11) : 1;

	private static void WindowsStdoutDelegate(ReadOnlyMemory<byte> Buffer, int Length)
	{
		using var hBuffer = Buffer.Pin();
		k32WriteFile(OutputHandle, (byte*) hBuffer.Pointer, (uint) Length, out _, nint.Zero);
	}

	private static void LinuxStdoutDelegate(ReadOnlyMemory<byte> Buffer, int Length)
	{
		using var hBuffer = Buffer.Pin();
		_ = libcWrite(1, (byte*) hBuffer.Pointer, (uint) Length);
	}

	private void InititalizeTerminal()
	{
		Memory<byte> ClearSequence = new(Encoding.UTF8.GetBytes($"\u001b[0m\u001b[38;2;255;255;255m\u001b[48;2;0;0;0m{new string(' ', TotalCellCount)}\u001b[;H"));

        // Set up the screen state (set screen to full white on black and reset cursor to home)
        RendererOutputDelegate(ClearSequence, ClearSequence.Length);
		
		// Set up render state
		LastPixel = new(0, (Rune) ' ', Color24.White, Color24.Black, 0);
	}
	
	/// <summary>
	/// Resizes the canvas.
	/// </summary>
	/// <param name="NewWidth">The new width</param>
	/// <param name="NewHeight">The new height</param>
	public void Resize(int NewWidth = 0, int NewHeight = 0)
	{
		while (Volatile.Read(ref RenderThreadRunning));

		if (NewWidth == 0)
			NewWidth = Console.WindowWidth;
		
		if (NewHeight == 0)
			NewHeight = Console.WindowHeight;
		
		Width = NewWidth;
		Height = NewHeight;
		
		Console.Clear();
		
		FrontBuffer.ToDraw.Clear();
		FrontBuffer.ToClear.Clear();
		FrontBuffer.ToSkip.Clear();
		
		BackBuffer.ToDraw.Clear();
		BackBuffer.ToClear.Clear();
		BackBuffer.ToSkip.Clear();

		InititalizeTerminal();
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private int ScreenIX(int X, int Y) => Y % Height * Width + (X % Width);
	
	/// <summary>
	/// CURRENTLY INOPERATIVE. Would normally flush the render buffers to disk for debugging purposes. This will be implemented in a future release.
	/// </summary>
	/// <param name="Quantity">Number of frames to begin flushing</param>
	public void DoBufferDump(int Quantity)
	{
		BufferDumpQuantity = Quantity;
		if (File.Exists(@".\BufferDump.txt"))
			File.Delete(@".\BufferDump.txt");

		File.AppendAllText(@".\BufferDump.txt", "Buffer Dump\n\n");
	}
	
	public TimeSpan MainThreadWait { get; private set; }
	public TimeSpan RenderThreadMTWait { get; private set; }
	public TimeSpan RenderThreadWTWait { get; private set; }
	public TimeSpan WriteThreadWait { get; private set; }
	
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static TimeSpan ExecuteTimed(Action ActionToMeasure)
	{
		var start = Stopwatch.GetTimestamp();
		ActionToMeasure();
		return Stopwatch.GetElapsedTime(start);
	}

	private readonly Action _MTAwaitRenderThreadFinish;

	private void MTAwaitRenderThreadFinish()
	{
		while (Volatile.Read(ref RenderThreadRunning))
			Thread.Yield();
	}

	public void Flush()
	{
		// Time our wait for the render thread to finish
		MainThreadWait = ExecuteTimed(_MTAwaitRenderThreadFinish);
		
		RenderBuffers.Swap();

		Volatile.Write(ref RenderThreadRunning, true);

		BackBuffer.ToClear.Clear();
		BackBuffer.ToDraw.Clear();
		BackBuffer.ToSkip.Clear();
		
		// Accessing FrontBuffer from the main thread would otherwise be wrong
		// But, we are only reading from it here, so it should be fine
		
		foreach (var p in FrontBuffer.ToSkip) BackBuffer.ToClear[p.Index] = p;
		foreach (var p in FrontBuffer.ToDraw) BackBuffer.ToClear[p.Key] = p.Value;
	}

	public void Refresh()
	{
		BackBuffer.ToClear.Clear();
		BackBuffer.ToDraw.Clear();
		BackBuffer.ToSkip.Clear();

		FrontBuffer.ToClear.Clear();
		FrontBuffer.ToDraw.Clear();
		FrontBuffer.ToSkip.Clear();

		InititalizeTerminal();
	}

	// Every possible combination of style transition is precomputed and pre-encoded to UTF8
	private readonly Memory<byte>[,] StyleTransitionSequences = new Memory<byte>[256,256];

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
	private static (byte ResetMask, byte SetMask) MakeStyleTransitionMasks(byte CurrentStyle, byte NewStyle)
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

		StyleHelper.UnpackStyle(SetMask, ref Codes, out int Count);

		for (int i = 0; i < Count; i++)
			if ((SetMask & Codes[i].GetMask()) >= 1)
				temp += $"{Codes[i].GetCode()};";

		return temp;
	}

	private string GetResetSequence(byte ResetMask)
	{
		string temp = string.Empty;

		Span<Style> Codes = stackalloc Style[8];

		StyleHelper.UnpackStyle(ResetMask, ref Codes, out int Count);

		for (int i = 0; i < Count; i++)
			if ((ResetMask & Codes[i].GetMask()) >= 1)
			{
				temp += $"{Codes[i].GetResetCode()};";
			}

		return temp;
	}
}

public static class StyleHelper
{
	/// <summary>
	/// <para>Gets every stylecode enum contained in the packed byte and returns them in "Dest"</para>
	/// <para>This allows client code to easily prevent heap allocations from parsing packed styles</para>
	/// <br/>
	/// <para>(Dest should be a minimum size of 8)</para>
	/// </summary>
	/// <param name="PackedStyle">Packed style byte</param>
	/// <param name="Dest">Unpacked style codes</param>
	/// <param name="Length">Count of style codes that were written to the span</param>
	public static void UnpackStyle(byte PackedStyle, ref Span<Style> Dest, out int Length)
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