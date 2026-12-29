using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.Direct3D11.D3D11;

namespace CrimsonEye;

[InlineArray(6)]
internal struct TearSlots
{
    private Vector4 first;
}

[StructLayout(LayoutKind.Sequential)]
internal struct Frame
{
    public Vector4 View;
    public Vector4 Eye;
    public Vector4 Pupil; // XY pupil offset, Z eye shape, W anger.
    public Vector4 Ascii;
    public Vector4 Fx;
    public Vector4 FxMore;
    public Vector4 Style;
    public Vector4 Grid;
    public Vector4 EyeTint; // RGB in XYZ, W enables the override.
    public Vector4 BackgroundTint; // RGB in XYZ, W packs the background style and override flag.
    public TearSlots Drops;
    public Vector4 ClockBounds;
    public Vector4 ClockMotion;

    public static Frame Initial(float time) => new()
    {
        View = new Vector4(0, 0, time, 0.8f),
        Eye = new Vector4(0, 0, 1, 0.4f),
        Ascii = new Vector4(1, 0.55f, 0.49f, 0.55f)
    };
}

internal sealed class Renderer : IDisposable
{
    private const Format BackFormat = Format.B8G8R8A8_UNorm;
    private readonly ID3D11Device device;
    private readonly ID3D11DeviceContext context;
    private readonly IDXGISwapChain1 swapChain = null!;
    private readonly ID3D11VertexShader vertex = null!;
    private readonly ID3D11PixelShader eye = null!;
    private readonly ID3D11PixelShader ascii = null!;
    private readonly ID3D11PixelShader classify = null!;
    private readonly ID3D11PixelShader post = null!;
    private readonly ID3D11Buffer constants = null!;
    private readonly ID3D11Texture2D atlas = null!;
    private readonly ID3D11ShaderResourceView atlasView = null!;
    private ClockOverlay? overlay;
    private ID3D11RenderTargetView? backTarget;
    private ID3D11Texture2D? scene;
    private ID3D11ShaderResourceView? sceneView;
    private ID3D11RenderTargetView? sceneTarget;
    private ID3D11Texture2D? glyphImage;
    private ID3D11ShaderResourceView? glyphView;
    private ID3D11RenderTargetView? glyphTarget;
    private Size size;
    private ID3D11Texture2D? cells;
    private ID3D11ShaderResourceView? cellView;
    private ID3D11RenderTargetView? cellTarget;
    private Size cellGrid;
    private Size sceneSize;
    private bool disposed;
    public string AdapterName { get; }

    public Renderer(nint window)
    {
        device = D3D11CreateDevice(DriverType.Hardware, DeviceCreationFlags.BgraSupport, FeatureLevel.Level_11_0);
        context = device.ImmediateContext;
        try
        {
            using var dxgi = device.QueryInterface<IDXGIDevice>();
            using var adapter = dxgi.GetAdapter();
            AdapterName = adapter.Description.Description;
            using var factory = adapter.GetParent<IDXGIFactory2>();
            var description = new SwapChainDescription1
            {
                Format = BackFormat,
                SampleDescription = new SampleDescription(1, 0),
                BufferUsage = Usage.RenderTargetOutput,
                BufferCount = 2,
                SwapEffect = SwapEffect.Discard,
                Scaling = Scaling.Stretch
            };
            swapChain = factory.CreateSwapChainForHwnd(device, window, description);
            factory.MakeWindowAssociation(window, WindowAssociationFlags.IgnoreAltEnter);
            using var reader = new StreamReader(Asset("Shaders.Eye.hlsl"));
            var source = reader.ReadToEnd();
            vertex = device.CreateVertexShader(Compiler.Compile(source, "Fullscreen", "Eye.hlsl", "vs_5_0").Span);
            eye = device.CreatePixelShader(Compiler.Compile(source, "DrawEye", "Eye.hlsl", "ps_5_0").Span);
            classify = device.CreatePixelShader(Compiler.Compile(source, "DrawCells", "Eye.hlsl", "ps_5_0").Span);
            ascii = device.CreatePixelShader(Compiler.Compile(source, "DrawAscii", "Eye.hlsl", "ps_5_0").Span);
            post = device.CreatePixelShader(Compiler.Compile(source, "DrawEffects", "Eye.hlsl", "ps_5_0").Span);
            constants = device.CreateBuffer(new BufferDescription((uint)Marshal.SizeOf<Frame>(), BindFlags.ConstantBuffer));
            atlas = CreateAtlas(device);
            atlasView = device.CreateShaderResourceView(atlas);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public bool Draw(Size area, Frame frame, string? capture = null, ClockOptions? clock = null,
        bool reducedMotion = false, Rectangle? clockArea = null)
    {
        if (area.Width < 1 || area.Height < 1)
            return false;
        if (area != size)
            Resize(area);

        int cellWidth = (int)MathF.Round(11 - 7 * frame.View.W);
        int cellHeight = (int)MathF.Round(cellWidth * (20f / 12));
        var grid = new Size(2 * (int)Math.Ceiling(size.Width * 0.5 / cellWidth),
            2 * (int)Math.Ceiling(size.Height * 0.5 / cellHeight));
        frame.Grid = new Vector4(grid.Width * 0.5f, grid.Height * 0.5f, cellWidth, cellHeight);
        if (frame.Ascii.X > 0.5f && grid != cellGrid)
            ResizeCells(grid);

        frame.View.X = size.Width;
        frame.View.Y = size.Height;
        if (clock is { Enabled: true })
        {
            overlay ??= new ClockOverlay(device);
            var region = new Rectangle(Point.Empty, size);
            if (clockArea is { Width: > 0, Height: > 0 } safe && region.Contains(safe))
                region = safe;
            overlay.Prepare(ref frame, region, clock, reducedMotion, DateTime.Now);
        }
        else if (overlay != null)
        {
            overlay.Dispose();
            overlay = null;
        }
        context.UpdateSubresource(frame, constants);
        context.VSSetShader(vertex);
        context.PSSetConstantBuffer(0, constants);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);

        context.OMSetRenderTargets(sceneTarget!);
        context.RSSetViewport(new Vortice.Mathematics.Viewport(sceneSize.Width, sceneSize.Height));
        context.PSSetShader(eye);
        context.Draw(3, 0);

        if (frame.Ascii.X > 0.5f)
        {
            context.OMSetRenderTargets(cellTarget!);
            context.RSSetViewport(new Vortice.Mathematics.Viewport(grid.Width, grid.Height));
            context.PSSetShader(classify);
            context.PSSetShaderResource(0, sceneView!);
            context.PSSetShaderResource(1, atlasView);
            context.Draw(3, 0);
        }

        context.OMSetRenderTargets(glyphTarget!);
        context.RSSetViewport(new Vortice.Mathematics.Viewport(size.Width, size.Height));
        context.PSSetShader(ascii);
        context.PSSetShaderResource(0, sceneView!);
        context.PSSetShaderResource(1, atlasView);
        context.PSSetShaderResource(3, cellView!);
        context.Draw(3, 0);
        context.PSSetShaderResource(3, null!);
        context.PSSetShaderResource(0, null!);
        context.OMSetRenderTargets(backTarget!);
        context.PSSetShader(post);
        context.PSSetShaderResource(2, glyphView!);
        if (overlay != null)
        {
            context.PSSetShaderResource(4, overlay.Current);
            context.PSSetShaderResource(5, overlay.Previous!);
        }
        context.Draw(3, 0);
        if (overlay != null)
        {
            context.PSSetShaderResource(4, null!);
            context.PSSetShaderResource(5, null!);
        }
        context.PSSetShaderResource(2, null!);
        if (capture is not null)
            Capture(capture);
        var result = swapChain.Present(0, PresentFlags.None);
        result.CheckError();
        return result.Code != 0x087A0001; // DXGI_STATUS_OCCLUDED
    }

    private unsafe void Capture(string path)
    {
        using var back = swapChain.GetBuffer<ID3D11Texture2D>(0);
        using var staging = device.CreateTexture2D(BackFormat, (uint)size.Width, (uint)size.Height,
            bindFlags: BindFlags.None, usage: ResourceUsage.Staging, cpuAccessFlags: CpuAccessFlags.Read);
        context.CopyResource(staging, back);
        context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped).CheckError();
        try
        {
            using var image = new Bitmap(size.Width, size.Height, (int)mapped.RowPitch,
                PixelFormat.Format32bppArgb, mapped.DataPointer);
            image.Save(path, ImageFormat.Png);
        }
        finally
        {
            context.Unmap(staging, 0);
        }
    }

    private void Resize(Size area)
    {
        context.UnsetRenderTargets();
        ReleaseTargets();
        swapChain.ResizeBuffers(0, (uint)area.Width, (uint)area.Height, Format.Unknown, SwapChainFlags.None).CheckError();
        using var back = swapChain.GetBuffer<ID3D11Texture2D>(0);
        backTarget = device.CreateRenderTargetView(back);
        sceneSize = new Size((area.Width + 1) / 2, (area.Height + 1) / 2);
        scene = device.CreateTexture2D(BackFormat, (uint)sceneSize.Width, (uint)sceneSize.Height,
            bindFlags: BindFlags.RenderTarget | BindFlags.ShaderResource);
        sceneTarget = device.CreateRenderTargetView(scene);
        sceneView = device.CreateShaderResourceView(scene);
        glyphImage = device.CreateTexture2D(BackFormat, (uint)area.Width, (uint)area.Height,
            bindFlags: BindFlags.RenderTarget | BindFlags.ShaderResource);
        glyphView = device.CreateShaderResourceView(glyphImage);
        glyphTarget = device.CreateRenderTargetView(glyphImage);
        size = area;
    }

    private void ResizeCells(Size grid)
    {
        cellView?.Dispose();
        cellTarget?.Dispose();
        cells?.Dispose();
        cells = device.CreateTexture2D(BackFormat, (uint)grid.Width, (uint)grid.Height,
            bindFlags: BindFlags.RenderTarget | BindFlags.ShaderResource);
        cellView = device.CreateShaderResourceView(cells);
        cellTarget = device.CreateRenderTargetView(cells);
        cellGrid = grid;
    }

    private void ReleaseTargets()
    {
        glyphView?.Dispose();
        glyphTarget?.Dispose();
        glyphImage?.Dispose();
        sceneView?.Dispose();
        sceneTarget?.Dispose();
        scene?.Dispose();
        backTarget?.Dispose();
    }

    internal static Stream Asset(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream($"CrimsonEye.{name}") ??
        throw new FileNotFoundException($"Не найден ресурс {name}.");

    private static unsafe ID3D11Texture2D CreateAtlas(ID3D11Device device)
    {
        const int glyphWidth = 12;
        const int glyphHeight = 20;
        const string characters = " .,:;irsXA253hMHGS#9B&@%$";
        using var fontFile = Asset("Assets.Mono.ttf");
        using var buffer = new MemoryStream();
        fontFile.CopyTo(buffer);
        using var fonts = new PrivateFontCollection();
        var fontBytes = buffer.ToArray();
        fixed (byte* fontAddress = fontBytes)
        {
            fonts.AddMemoryFont((nint)fontAddress, fontBytes.Length);
            using var font = new Font(fonts.Families[0], 18, FontStyle.Regular, GraphicsUnit.Pixel);
            var glyphs = new List<byte[]>();
            foreach (char character in characters)
            {
                using var bitmap = new Bitmap(glyphWidth, glyphHeight, PixelFormat.Format32bppArgb);
                using var graphics = Graphics.FromImage(bitmap);
                graphics.Clear(Color.Black);
                graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                graphics.DrawString(character.ToString(), font, Brushes.White, 0, -1, StringFormat.GenericTypographic);
                var pixels = new byte[glyphWidth * glyphHeight];
                for (var y = 0; y < glyphHeight; y++)
                for (var x = 0; x < glyphWidth; x++)
                    pixels[y * glyphWidth + x] = bitmap.GetPixel(x, y).R;
                glyphs.Add(pixels);
            }

            var ordered = glyphs.OrderBy(glyph => glyph.Sum(value => (int)value)).ToArray();
            int stride = glyphWidth * ordered.Length;
            byte[] texture = new byte[stride * glyphHeight];
            for (var index = 0; index < ordered.Length; index++)
            for (var y = 0; y < glyphHeight; y++)
                Array.Copy(ordered[index], y * glyphWidth, texture, y * stride + index * glyphWidth, glyphWidth);
            fixed (byte* address = texture)
                return device.CreateTexture2D(new Texture2DDescription(Format.R8_UNorm, (uint)stride, glyphHeight,
                    1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable),
                    new SubresourceData((nint)address, (uint)stride, (uint)texture.Length));
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        context.ClearState();
        ReleaseTargets();
        cellView?.Dispose();
        cellTarget?.Dispose();
        cells?.Dispose();
        atlasView?.Dispose();
        overlay?.Dispose();
        atlas?.Dispose();
        constants?.Dispose();
        post?.Dispose();
        ascii?.Dispose();
        classify?.Dispose();
        eye?.Dispose();
        vertex?.Dispose();
        swapChain?.Dispose();
        context.Dispose();
        device.Dispose();
    }
}
