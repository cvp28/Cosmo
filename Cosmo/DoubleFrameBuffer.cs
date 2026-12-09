
namespace Cosmo;

/// <summary>
/// Basically just a combo class to combine 2 FrameBuffers into one logical object
/// </summary>
internal class DoubleFrameBuffer
{
	private const int InitialBufferSize = 512;
	private const int BufferGrowthFactor = 2;

    private Memory<byte> _FrameBuffer1;
	private Memory<byte> _FrameBuffer2;

	internal Memory<byte> FrontBuffer;
	internal Memory<byte> BackBuffer;

	internal int RendererWritten = 0;
	
	internal DoubleFrameBuffer()
	{
		_FrameBuffer1 = new byte[InitialBufferSize];
		_FrameBuffer2 = new byte[InitialBufferSize];

		FrontBuffer = _FrameBuffer1;
		BackBuffer = _FrameBuffer2;
	}
	
	internal void Swap() => (FrontBuffer, BackBuffer) = (BackBuffer, FrontBuffer);

	internal void GrowBackBuffer()
	{
        Memory<byte> NewBuffer = new byte[BackBuffer.Length * BufferGrowthFactor];

        BackBuffer.Span.CopyTo(NewBuffer.Span);
        BackBuffer = NewBuffer;
    }
}