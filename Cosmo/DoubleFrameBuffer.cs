
namespace Cosmo;

/// <summary>
/// Basically just a combo class to combine 2 FrameBuffers into one logical object
/// </summary>
internal class DoubleFrameBuffer
{
	private readonly Memory<byte> _FrameBuffer1;
	private readonly Memory<byte> _FrameBuffer2;
	
	internal Memory<byte> FrontBuffer { get; private set; }
	internal Memory<byte> BackBuffer { get; set; }

	internal int RendererWritten = 0;
	
	internal DoubleFrameBuffer()
	{
		_FrameBuffer1 = new(new byte[2048], 0, 2048);
		_FrameBuffer2 = new(new byte[2048], 0, 2048);

		FrontBuffer = _FrameBuffer1;
		BackBuffer = _FrameBuffer2;
	}
	
	internal void Swap() => (FrontBuffer, BackBuffer) = (BackBuffer, FrontBuffer);
}