using System.Text.Unicode;

namespace Cosmo;

public unsafe partial class Renderer
{
	private readonly Thread RenderThread;
	private bool DoRender = false;

	private readonly DoubleRenderBuffer RenderBuffers = new(300);

	private RenderBuffer BackBuffer => RenderBuffers.BackBuffer;
	private RenderBuffer FrontBuffer => RenderBuffers.FrontBuffer;

    private void RenderThreadProc()
	{
		ThreadAffinity.PinCurrentThread(1);

	loop_start:
		
		var RenderThreadElapsed = ExecuteTimed(delegate
		{
			RenderThreadMTWait = ExecuteTimed(() => { while (!Volatile.Read(ref DoRender)) Thread.Yield(); });

			int Written = 0;

			var clearEnumerator = RenderBuffers.FrontBuffer.ToClear.Keys.GetEnumerator();
			var drawEnumerator = RenderBuffers.FrontBuffer.ToDraw.Values.GetEnumerator();

			while (clearEnumerator.MoveNext())
			{
				var NewPixel = new Pixel(clearEnumerator.Current, ' ', DefaultForeground, DefaultBackground, 0);
				RenderPixel(WriteBuffers.BackBuffer.Span, in NewPixel, ref Written);
			}

			while (drawEnumerator.MoveNext())
			{
				var NewPixel = drawEnumerator.Current;
				RenderPixel(WriteBuffers.BackBuffer.Span, in NewPixel, ref Written);
			}

			RenderThreadWTWait = ExecuteTimed(() => { while (Volatile.Read(ref DoWrite)) Thread.Yield(); });

			WriteBuffers.RendererWritten = Written;
			WriteBuffers.Swap();

			Volatile.Write(ref DoWrite, true);
			Volatile.Write(ref DoRender, false);
		});

        if (FrameRateLimiterEnabled)
            Thread.Sleep(10);

		goto loop_start;
	}

	private Pixel LastPixel;
	private int GetY(int Index) => Index / Width;

	private void RenderPixel(Span<byte> buffer, in Pixel NewPixel, ref int Written)
	{
		var LastIndex = LastPixel.Index;
		var CurrentIndex = NewPixel.Index;

		int temp;

		// First, handle position
		if (CurrentIndex - LastIndex != 1)
		{
			if (GetY(LastIndex) == GetY(CurrentIndex) && CurrentIndex > LastIndex)
			{
				int count = CurrentIndex - LastIndex - 1;

				Utf8.TryWrite(buffer[Written..], $"\u001b[{count}C", out temp);         // If indices are on same line and spaced further than 1 cell apart, shift right
				Written += temp;
			}
			else
			{
				(int Y, int X) = Math.DivRem(CurrentIndex, Width);

				Utf8.TryWrite(buffer[Written..], $"\u001b[{Y + 1};{X + 1}H", out temp); // If anywhere else, set absolute position
				Written += temp;
			}
		}

		// Then, handle colors and styling
		if (NewPixel.Foreground != LastPixel.Foreground)
		{ 
			NewPixel.Foreground.AsForegroundVT(buffer[Written..], out temp);
			Written += temp;
		}
		

		if (NewPixel.Background != LastPixel.Background)
		{
			NewPixel.Background.AsBackgroundVT(buffer[Written..], out temp);
			Written += temp;
		}

		if (NewPixel.Style != LastPixel.Style)
		{
			(byte ResetMask, byte SetMask) = MakeStyleTransitionMasks(LastPixel.Style, NewPixel.Style);

			Utf8.FromUtf16(StyleTransitionSequences[ResetMask, SetMask], buffer[Written..], out _, out temp);
			Written += temp;
		}

		Utf8.TryWrite(buffer[Written..], $"{NewPixel.Character}", out temp);
		Written += temp;

		LastPixel = NewPixel;
	}
}
