using System.Text;
using System.Text.Unicode;

namespace Cosmo;

public partial class Renderer
{
	private readonly Thread RenderThread;
	private bool RenderThreadRunning = false;

	private readonly DoubleRenderBuffer RenderBuffers = new(300);

	private RenderBuffer BackBuffer => RenderBuffers.BackBuffer;
	private RenderBuffer FrontBuffer => RenderBuffers.FrontBuffer;

	public TimeSpan RenderThreadElapsed { get; private set; }

	private long _RenderThreadAllocationsBytes;
	public long RenderThreadAllocationsBytes => Interlocked.Read(ref _RenderThreadAllocationsBytes);

	private readonly Action _RTAwaitMainThreadFinish;
	private readonly Action _RTAwaitWriteThreadFinish;
	private readonly Action _RTRenderFrame;

    private void RTAwaitMainThreadFinish()
	{
		while (!Volatile.Read(ref RenderThreadRunning))
			Thread.Yield();
	}

	private void RTAwaitWriteThreadFinish()
	{
		while (Volatile.Read(ref WriteThreadRunning))
			Thread.Yield();
	}

	private void RTRenderFrame()
	{
		var InitialPixelState = LastPixel;

	retry:
        int Written = 0;
		LastPixel = InitialPixelState;
		var BackBuffer = WriteBuffers.BackBuffer.Span;

		//	var clearEnumerator = RenderBuffers.FrontBuffer.ToClear.Keys.GetEnumerator();
		//	var drawEnumerator = RenderBuffers.FrontBuffer.ToDraw.Values.GetEnumerator();

		foreach (var kvp in RenderBuffers.FrontBuffer.ToClear)
		{
			var NewPixel = new Pixel(kvp.Key, (Rune) ' ', DefaultForeground, DefaultBackground, 0);
			if (!RenderPixel(ref BackBuffer, in NewPixel, ref Written))
			{
				WriteBuffers.GrowBackBuffer();
				goto retry;
			}
		}

		foreach (var kvp in RenderBuffers.FrontBuffer.ToDraw)
		{
			var NewPixel = kvp.Value;
			if (!RenderPixel(ref BackBuffer, in NewPixel, ref Written))
			{
				WriteBuffers.GrowBackBuffer();
				goto retry;
			}
		}

		RenderThreadWTWait = ExecuteTimed(_RTAwaitWriteThreadFinish);

		WriteBuffers.RendererWritten = Written;
		WriteBuffers.Swap();

		Volatile.Write(ref WriteThreadRunning, true);
		Volatile.Write(ref RenderThreadRunning, false);

		if (FrameRateLimiterEnabled)
			Thread.Sleep(10);
    }

	private void RenderThreadProc()
	{
		//ThreadAffinity.PinCurrentThread(1);

	loop_start:
		var before = GC.GetAllocatedBytesForCurrentThread();

		RenderThreadMTWait = ExecuteTimed(_RTAwaitMainThreadFinish);
		RenderThreadElapsed = ExecuteTimed(_RTRenderFrame);

		var after = GC.GetAllocatedBytesForCurrentThread();
		Interlocked.Add(ref _RenderThreadAllocationsBytes, after - before);

		goto loop_start;
	}

	private Pixel LastPixel;
	private int GetY(int Index) => Index / Width;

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
}