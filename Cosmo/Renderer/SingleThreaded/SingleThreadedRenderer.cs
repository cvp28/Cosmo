using System.Text;
using System.Text.Unicode;

namespace Cosmo;

// Declaration length rivaling modern C++
public unsafe partial class SingleThreadedRenderer(int Width, int Height, RendererBase.OutputDelegate CustomOutputDelegate = null) : RendererBase(Width, Height, CustomOutputDelegate)
{
	private const int InitialRenderBufSize = 300;
	private const int InitialFrameBufSize = 512;
	private const int FrameBufGrowthFactor = 2;

	private readonly RenderBuffer RenderBuf = new(InitialRenderBufSize);
	private Memory<byte> FrameBuf = new byte[InitialFrameBufSize];
	private int FramebufWritten;

	/// <summary>
	/// Resizes the canvas.
	/// </summary>
	/// <param name="NewWidth">The new width</param>
	/// <param name="NewHeight">The new height</param>
	public override void Resize(int NewWidth = 0, int NewHeight = 0)
	{
		if (NewWidth == 0)
			NewWidth = Console.WindowWidth;
		
		if (NewHeight == 0)
			NewHeight = Console.WindowHeight;
		
		Width = NewWidth;
		Height = NewHeight;
		
		RenderBuf.ToDraw.Clear();
		RenderBuf.ToClear.Clear();
		RenderBuf.ToSkip.Clear();

		InititalizeTerminal();
	}

	private void RenderFrame()
	{
		var InitialPixelState = LastPixel;

	retry:
		int Written = 0;
		LastPixel = InitialPixelState;
		var WriteBuf = FrameBuf.Span;

		foreach (var kvp in RenderBuf.ToClear)
		{
			var NewPixel = new Pixel(kvp.Key, (Rune) ' ', DefaultForeground, DefaultBackground, 0);

			if (!RenderPixel(ref WriteBuf, in NewPixel, ref Written))
			{
				GrowBackBuffer();
				goto retry;
			}
		}

		foreach (var kvp in RenderBuf.ToDraw)
		{
			var NewPixel = kvp.Value;

			if (!RenderPixel(ref WriteBuf, in NewPixel, ref Written))
			{
				GrowBackBuffer();
				goto retry;
			}
		}

		FramebufWritten = Written;
	}

	private bool RenderPixel(ref Span<byte> BackBuffer, in Pixel NewPixel, ref int Written)
	{
		var LastIndex = LastPixel.Index;
		var CurrentIndex = NewPixel.Index;

		int temp;

		// First, handle position
		if (CurrentIndex - LastIndex != 1)
		{
			if (GetY(LastIndex) == GetY(CurrentIndex) && CurrentIndex > LastIndex)
			{
				// If indices are on same line and spaced further than 1 cell apart, shift right
				int Count = CurrentIndex - LastIndex - 1;

				if (!Utf8.TryWrite(BackBuffer[Written..], $"\u001b[{Count}C", out temp))
					return false;

				Written += temp;
			}
			else
			{
				// If anywhere else, set absolute position
				(int Y, int X) = Math.DivRem(CurrentIndex, Width);

				if (!Utf8.TryWrite(BackBuffer[Written..], $"\u001b[{Y + 1};{X + 1}H", out temp))
					return false;

				Written += temp;
			}
		}

		// Then, handle colors and styling
		if (NewPixel.Foreground != LastPixel.Foreground)
		{
			if (!Utf8.TryWrite(BackBuffer[Written..], $"\u001b[38;2;{NewPixel.Foreground.R};{NewPixel.Foreground.G};{NewPixel.Foreground.B}m", out temp))
				return false;

			Written += temp;
		}

		if (NewPixel.Background != LastPixel.Background)
		{
			if (!Utf8.TryWrite(BackBuffer[Written..], $"\u001b[48;2;{NewPixel.Background.R};{NewPixel.Background.G};{NewPixel.Background.B}m", out temp))
				return false;

			Written += temp;
		}

		if (NewPixel.Style != LastPixel.Style)
		{
			var Slice = BackBuffer[Written..];

			(byte ResetMask, byte SetMask) = MakeStyleTransitionMasks(LastPixel.Style, NewPixel.Style);
			var Sequence = StyleTransitionSequences[ResetMask, SetMask];

			if (Sequence.Length > Slice.Length)
				return false;

			Sequence.Span.CopyTo(Slice);
			Written += Sequence.Length;
		}

		if (!Utf8.TryWrite(BackBuffer[Written..], $"{NewPixel.Character}", out temp))
			return false;

		Written += temp;

		LastPixel = NewPixel;
		return true;
	}

	internal void GrowBackBuffer()
	{
		Memory<byte> NewBuffer = new byte[FrameBuf.Length * FrameBufGrowthFactor];

		FrameBuf.Span.CopyTo(NewBuffer.Span);
		FrameBuf = NewBuffer;
	}

	public override void Flush()
	{
		RenderFrame();
		RendererOutputDelegate(FrameBuf, FramebufWritten);

		RenderBuf.ToClear.Clear();
		
		foreach (var p in RenderBuf.ToSkip) RenderBuf.ToClear[p.Index] = p;
		foreach (var p in RenderBuf.ToDraw) RenderBuf.ToClear[p.Key] = p.Value;

		RenderBuf.ToSkip.Clear();
		RenderBuf.ToDraw.Clear();

		if (FrameRateLimiterEnabled)
			Thread.Sleep(10);
	}

	public override void Refresh()
	{
		RenderBuf.ToClear.Clear();
		RenderBuf.ToDraw.Clear();
		RenderBuf.ToSkip.Clear();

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
		if (RenderBuf.ToClear.Remove(Index, out Pixel OldPixel))
		{
			if (OldPixel == NewPixel)
				RenderBuf.ToSkip.Add(NewPixel);
			else
				RenderBuf.ToDraw[Index] = NewPixel;
		}
		else
		{
			RenderBuf.ToDraw[Index] = NewPixel;
		}

		return;
	}
}