namespace Cosmo;

public partial class MultiThreadedRenderer
{
	private readonly Thread WriteThread;
	private bool WriteThreadRunning = false;

	private readonly DoubleFrameBuffer WriteBuffers = new();

	public TimeSpan WriteThreadElapsed { get; private set; }

    private long _WriteThreadAllocationsBytes;
    public long WriteThreadAllocationsBytes => Interlocked.Read(ref _WriteThreadAllocationsBytes);

    private readonly Action _WTAwaitRenderThreadFinish;
	private readonly Action _WTWriteFrame;

    private void WTAwaitRenderThreadFinish()
	{
        while (!Volatile.Read(ref WriteThreadRunning))
		{
			if (Volatile.Read(ref Quit)) return;
			Thread.Yield();
		}
    }

	private void WTWriteFrame()
	{
        RendererOutputDelegate(WriteBuffers.FrontBuffer, WriteBuffers.RendererWritten);
        Volatile.Write(ref WriteThreadRunning, false);

        if (FrameRateLimiterEnabled)
            Thread.Sleep(10);
    }

    private void WriteThreadProc()
	{
    loop_start:
		var before = GC.GetAllocatedBytesForCurrentThread();

		WriteThreadWait = ExecuteTimed(_WTAwaitRenderThreadFinish);
		if (Volatile.Read(ref Quit)) return;

		WriteThreadElapsed = ExecuteTimed(_WTWriteFrame);

		var after = GC.GetAllocatedBytesForCurrentThread();
		Interlocked.Add(ref _WriteThreadAllocationsBytes, after - before);
		goto loop_start;
	}
}