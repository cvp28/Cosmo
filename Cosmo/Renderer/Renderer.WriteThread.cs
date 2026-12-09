using System.Diagnostics;

namespace Cosmo;

public unsafe partial class Renderer
{
	private readonly Thread WriteThread;
	private bool DoWrite = false;

	private readonly DoubleFrameBuffer WriteBuffers = new();

	private readonly Action<ReadOnlyMemory<byte>, int> PlatformWriteStdout;

    private void WriteThreadProc()
	{
        ThreadAffinity.PinCurrentThread(2);

    loop_start:
		var WriteThreadElapsed = ExecuteTimed(delegate
		{
			WriteThreadWait = ExecuteTimed(() => { while (!Volatile.Read(ref DoWrite)) Thread.Yield(); });

			PlatformWriteStdout(WriteBuffers.FrontBuffer, WriteBuffers.RendererWritten);

			Volatile.Write(ref DoWrite, false);
		});
		
		if (FrameRateLimiterEnabled)
			Thread.Sleep(10);

		goto loop_start;
	}
}