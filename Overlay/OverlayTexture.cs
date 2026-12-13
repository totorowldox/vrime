using System;
using System.Drawing;
using System.Numerics;
using Valve.VR;
using Vortice;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Vrime.Overlay;

// The dispatcher owns the device, the Direct2D target and both presentation paths.
internal sealed class OverlayTexture : IDisposable
{
    private const Format Format = Vortice.DXGI.Format.B8G8R8A8_UNorm;
    private readonly uint _width, _height;
    private readonly IDXGIFactory2 _factory;
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11Texture2D _texture;
    private readonly ID2D1RenderTarget _target;
    private readonly ID2D1SolidColorBrush _brush;
    private IDXGISwapChain1 _chain;
    private ID3D11Texture2D _buffer;

    internal Texture_t Handle => new() { handle = _texture.NativePointer, eType = ETextureType.DirectX, eColorSpace = EColorSpace.Gamma };

    internal OverlayTexture(int adapterIndex, uint width, uint height)
    {
        _width = width;
        _height = height;
        try
        {
            _factory = DXGI.CreateDXGIFactory1<IDXGIFactory2>();
            IDXGIAdapter1 adapter = null;
            if (adapterIndex >= 0) _factory.EnumAdapters1((uint)adapterIndex, out adapter).CheckError();
            using (adapter)
            {
                var driver = adapter == null ? DriverType.Hardware : DriverType.Unknown;
                D3D11.D3D11CreateDevice(adapter, driver, DeviceCreationFlags.BgraSupport, null,
                    out _device, out _context).CheckError();
            }
            _texture = _device.CreateTexture2D(new Texture2DDescription(Format, width, height,
                1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
            using var factory = D2D1.D2D1CreateFactory<ID2D1Factory>();
            using var surface = _texture.QueryInterface<IDXGISurface>();
            var pixel = new Vortice.DCommon.PixelFormat(Format, Vortice.DCommon.AlphaMode.Ignore);
            _target = factory.CreateDxgiSurfaceRenderTarget(surface, new RenderTargetProperties(pixel));
            _target.SetDpi(96, 96);
            _target.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;
            _brush = _target.CreateSolidColorBrush(new Color4(1, 1, 1, 1));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Attach(nint hwnd)
    {
        _buffer?.Dispose();
        _buffer = null;
        _chain?.Dispose();
        _chain = null;
        if (hwnd == 0) return;
        // DXGI scales the fixed keyboard surface to the child window on resize.
        var desc = new SwapChainDescription1(_width, _height, Format, false,
            Usage.RenderTargetOutput, 2, Scaling.Stretch, SwapEffect.FlipDiscard);
        _chain = _factory.CreateSwapChainForHwnd(_device, hwnd, desc);
        _buffer = _chain.GetBuffer<ID3D11Texture2D>(0);
    }

    internal void Begin(Color4 background)
    {
        _target.BeginDraw();
        _target.Clear(background);
    }

    internal void Fill(RectangleF rect, Color4 color, float radius = 0)
    {
        _brush.Color = color;
        if (radius == 0) _target.FillRectangle(new RawRectF(rect.Left, rect.Top, rect.Right, rect.Bottom), _brush);
        else _target.FillRoundedRectangle(new RoundedRectangle(rect, radius, radius), _brush);
    }

    internal void Text(IDWriteTextLayout layout, float x, float y, Color4 color)
    {
        _brush.Color = color;
        _target.DrawTextLayout(new Vector2(x, y), layout, _brush, DrawTextOptions.EnableColorFont);
    }

    internal void Clip(RectangleF rect) => _target.PushAxisAlignedClip(
        new RawRectF(rect.Left, rect.Top, rect.Right, rect.Bottom), AntialiasMode.Aliased);
    internal void PopClip() => _target.PopAxisAlignedClip();

    internal void End()
    {
        _target.EndDraw().CheckError();
        if (_chain == null) return;
        _context.CopyResource(_buffer, _texture);
        _chain.Present(0, PresentFlags.None).CheckError();
    }

    public void Dispose()
    {
        Attach(0);
        _brush?.Dispose();
        _target?.Dispose();
        _texture?.Dispose();
        _context?.Dispose();
        _device?.Dispose();
        _factory?.Dispose();
    }
}
