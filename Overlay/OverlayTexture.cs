using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using Valve.VR;
using Vrime.Keyboard;

namespace Vrime.Overlay;

// The dispatcher owns this D3D11 device, including all OpenVR calls that use its context.
internal sealed unsafe class OverlayTexture : IDisposable
{
    private nint _device, _context, _texture;

    [StructLayout(LayoutKind.Sequential)]
    private struct TextureDesc
    {
        public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality;
        public uint Usage, BindFlags, CPUAccessFlags, MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MappedResource
    {
        public nint Data;
        public uint RowPitch, DepthPitch;
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory(in Guid iid, out nint factory);

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags,
        nint levels, uint count, uint sdk, out nint device, out int level, out nint context);

    private static nint* Table(nint instance) => *(nint**)instance;

    public OverlayTexture(int adapterIndex)
    {
        nint factory = 0, adapter = 0;
        try
        {
            if (adapterIndex >= 0)
            {
                Marshal.ThrowExceptionForHR(CreateDXGIFactory(new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369"), out factory));
                // IDXGIFactory::EnumAdapters selects the GPU driving the headset.
                var enumerate = (delegate* unmanaged[Stdcall]<nint, int, nint*, int>)Table(factory)[7];
                Marshal.ThrowExceptionForHR(enumerate(factory, adapterIndex, &adapter));
            }
            Marshal.ThrowExceptionForHR(D3D11CreateDevice(adapter, adapter == 0 ? 1 : 0, 0, 0x20,
                0, 0, 7, out _device, out _, out _context));
            var desc = new TextureDesc
            {
                Width = KeyboardView.Width, Height = KeyboardView.Height,
                MipLevels = 1, ArraySize = 1, SampleCount = 1,
                Format = 87, // DXGI_FORMAT_B8G8R8A8_UNORM; WPF draws an opaque background.
                Usage = 2, BindFlags = 8, CPUAccessFlags = 0x10000, // dynamic shader resource, CPU write
            };
            // ID3D11Device::CreateTexture2D
            var create = (delegate* unmanaged[Stdcall]<nint, TextureDesc*, nint, nint*, int>)Table(_device)[5];
            nint texture;
            Marshal.ThrowExceptionForHR(create(_device, &desc, 0, &texture));
            _texture = texture;
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            if (adapter != 0) Marshal.Release(adapter);
            if (factory != 0) Marshal.Release(factory);
        }
    }

    public Texture_t Upload(BitmapSource source)
    {
        // ID3D11DeviceContext::Map / Unmap. WRITE_DISCARD lets the driver retire the previous frame.
        var map = (delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, MappedResource*, int>)Table(_context)[14];
        var unmap = (delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Table(_context)[15];
        MappedResource frame;
        Marshal.ThrowExceptionForHR(map(_context, _texture, 0, 4, 0, &frame));
        try
        {
            int pitch = (int)frame.RowPitch;
            source.CopyPixels(Int32Rect.Empty, frame.Data, pitch * KeyboardView.Height, pitch);
        }
        finally { unmap(_context, _texture, 0); }
        return new Texture_t { handle = _texture, eType = ETextureType.DirectX, eColorSpace = EColorSpace.Gamma };
    }

    public void Dispose()
    {
        if (_texture != 0) Marshal.Release(_texture);
        if (_context != 0) Marshal.Release(_context);
        if (_device != 0) Marshal.Release(_device);
        _texture = _context = _device = 0;
    }
}
