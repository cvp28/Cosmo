namespace Cosmo;

public partial class Renderer
{
	private readonly Thread WriteThread;
	private bool WriteThreadRunning = false;

	private readonly DoubleFrameBuffer WriteBuffers = new();

	private readonly Action<ReadOnlyMemory<byte>, int> RendererOutputDelegate;

	public TimeSpan WriteThreadElapsed { get; private set; }

    private long _WriteThreadAllocationsBytes;
    public long WriteThreadAllocationsBytes => Interlocked.Read(ref _WriteThreadAllocationsBytes);

    private readonly Action _WTAwaitRenderThreadFinish;
	private readonly Action _WTWriteFrame;

    private void WTAwaitRenderThreadFinish()
	{
        while (!Volatile.Read(ref WriteThreadRunning))
            Thread.Yield();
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
        //ThreadAffinity.PinCurrentThread(2);

    loop_start:
		var before = GC.GetAllocatedBytesForCurrentThread();

		WriteThreadWait = ExecuteTimed(_WTAwaitRenderThreadFinish);
		WriteThreadElapsed = ExecuteTimed(_WTWriteFrame);

		var after = GC.GetAllocatedBytesForCurrentThread();
		Interlocked.Add(ref _WriteThreadAllocationsBytes, after - before);
		goto loop_start;
	}
}