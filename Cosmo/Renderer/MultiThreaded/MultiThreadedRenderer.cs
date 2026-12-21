using System.Text;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Cosmo;

public unsafe partial class MultiThreadedRenderer : RendererBase
{

	public MultiThreadedRenderer(int Width, int Height, OutputDelegate CustomOutputDelegate = null) : base(Width, Height, CustomOutputDelegate)
	{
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
	
	/// <summary>
	/// Resizes the canvas.
	/// </summary>
	/// <param name="NewWidth">The new width</param>
	/// <param name="NewHeight">The new height</param>
	public override void Resize(int NewWidth = 0, int NewHeight = 0)
	{
		while (Volatile.Read(ref RenderThreadRunning));

		if (NewWidth == 0)
			NewWidth = Console.WindowWidth;
		
		if (NewHeight == 0)
			NewHeight = Console.WindowHeight;
		
		Width = NewWidth;
		Height = NewHeight;
		
		FrontBuffer.ToDraw.Clear();
		FrontBuffer.ToClear.Clear();
		FrontBuffer.ToSkip.Clear();
		
		BackBuffer.ToDraw.Clear();
		BackBuffer.ToClear.Clear();
		BackBuffer.ToSkip.Clear();

		InititalizeTerminal();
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

	public override void Flush()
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

	private bool Quit = false;

	public void Join()
	{
		Volatile.Write(ref Quit, true);

		RenderThread.Join();
		WriteThread.Join();
	}

	public override void Refresh()
	{
		BackBuffer.ToClear.Clear();
		BackBuffer.ToDraw.Clear();
		BackBuffer.ToSkip.Clear();

		FrontBuffer.ToClear.Clear();
		FrontBuffer.ToDraw.Clear();
		FrontBuffer.ToSkip.Clear();

		InititalizeTerminal();
	}

	// Entry point for modifying the screen
	protected override void TryModifyPixel(int Index, Rune Character, Color24 Foreground, Color24 Background, byte StyleMask)
	{
		// If this space is not actually going to be visible, cull it
		if (Rune.IsWhiteSpace(Character) && Background == DefaultBackground && StyleMask == 0)
			return;

		var NewPixel = new Pixel(Index, Character, Foreground, Background, StyleMask);

		// If we are adding a pixel to a screen location that was already going to be cleared,
		// then remove that location from the clear list since we are going to overwrite or skip it anyways
		if (BackBuffer.ToClear.Remove(Index, out Pixel OldPixel))
		{
			if (OldPixel == NewPixel)
				BackBuffer.ToSkip.Add(NewPixel);
			else
				BackBuffer.ToDraw[Index] = NewPixel;
		}
		else
		{
			BackBuffer.ToDraw[Index] = NewPixel;
		}

		return;
	}
}