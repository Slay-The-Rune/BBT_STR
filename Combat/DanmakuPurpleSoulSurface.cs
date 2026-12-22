using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 紫魂战斗框。按 <c>obj_purplecontrols</c> Draw 把 142×142 的 surface 铺进当前框：
/// 横轨是滚动的箭头带加三道 <c>#AA00AA</c> 线，格子是 <c>#3B003B</c> 线加半径 4 的亮点。
/// 箭头用 <c>spr_pinkarrows</c>：第 1 帧平铺后乘 <c>#3B003B</c>，第 0 帧做相减遮罩。位置、滚动和 180° 翻转跟 Draw 一致。
/// </summary>
internal static class DanmakuPurpleSoulSurface
{
    private static Session Data => SoulSimulation.State<Session>();

    private sealed class Session
    {
        internal readonly byte[] BoxPixels = new byte[Width * Width * 4];
        internal readonly byte[] StripPixels = new byte[Width * StripHeight * 4];
        internal Image? BoxImage;
        internal ImageTexture? BoxTexture;
        internal Node2D? RailOverlay;
    }

    internal const float Surface = 142f;

    internal static readonly Color Light = Color.Color8(0xAA, 0x00, 0xAA);

    internal static readonly Color Darker = Color.Color8(0x3B, 0x00, 0x3B);

    // A pattern can draw moving strands over the normal scrolling background.
    // Scope to this simulation so a paused settings preview keeps its own rails.
    internal static void AttachRailOverlay(Node2D layer) => Data.RailOverlay = layer;

    internal static void DetachRailOverlay(Node2D layer)
    {
        if (ReferenceEquals(Data.RailOverlay, layer))
            Data.RailOverlay = null;
    }

    private const int Width = 142;

    private const int ArrowStepX = 32;

    private const int ArrowStepY = 24;

    private const int StripHeight = 27 + 9;

    private const byte LightR = 0xAA;

    private const byte DarkR = 0x3B;

    internal static ImageTexture BoxTexture
    {
        get
        {
            EnsureTextures();
            return Data.BoxTexture!;
        }
    }

    internal static void Paint(DanmakuPurpleSoulMode mode, float bgY)
    {
        EnsureTextures();
        Array.Clear(Data.BoxPixels);
        if (mode == DanmakuPurpleSoulMode.Grid)
            PaintGrid();
        else
            PaintRails(bgY);

        Data.BoxImage!.SetData(Width, Width, false, Image.Format.Rgba8, Data.BoxPixels);
        Data.BoxTexture!.Update(Data.BoxImage);
    }

    private static void EnsureTextures()
    {
        if (Data.BoxTexture != null)
            return;

        Data.BoxImage = Image.CreateEmpty(Width, Width, false, Image.Format.Rgba8);
        Data.BoxTexture = ImageTexture.CreateFromImage(Data.BoxImage);
    }

    private static void PaintRails(float bgY)
    {
        Array.Clear(Data.StripPixels);
        var tile = DanmakuPurpleSoulAssets.ArrowPixels(1);
        var mask = DanmakuPurpleSoulAssets.ArrowPixels(0);
        var spriteWidth = DanmakuPurpleSoulAssets.ArrowWidth;
        var spriteHeight = DanmakuPurpleSoulAssets.ArrowHeight;
        if (tile != null)
        {
            var row = StripHeight - bgY;
            do
            {
                for (var x = -1; x < Width; x += ArrowStepX)
                    Blit(Data.StripPixels, Width, StripHeight, tile, spriteWidth, spriteHeight, x, row, false);

                row += ArrowStepY;
            }
            while (row < StripHeight);
        }

        if (mask != null)
        {
            for (var x = -1; x < Width; x += ArrowStepX)
                Blit(Data.StripPixels, Width, StripHeight, mask, spriteWidth, spriteHeight, x, 0f, true);
        }

        const int center = 70;
        Stamp(0, center - StripHeight, false);
        Stamp(Width, (center - StripHeight) + (9 * 2), true);
        Stamp(Width, center + StripHeight + 2, true);
        Stamp(0, ((center + StripHeight) - (9 * 2)) + 2, false);

        if (Data.RailOverlay is { } layer && GodotObject.IsInstanceValid(layer) && layer.IsInsideTree())
            return;

        var laneY = -56;
        for (var i = 0; i < 3; i++)
        {
            FillRect(0, center + laneY, 1, Width, LightR, LightR);
            laneY += 56;
        }
    }

    private static void PaintGrid()
    {
        const int center = 70;
        const int span = 60;
        for (var lane = -span; lane <= span; lane += 40)
        {
            var at = center + lane;
            FillRect(at, center - span, (span * 2) + 1, 1, DarkR, DarkR);
            FillRect(center - span, at, 1, (span * 2) + 1, DarkR, DarkR);
        }

        for (var laneY = -span; laneY <= span; laneY += 40)
        {
            for (var laneX = -span; laneX <= span; laneX += 40)
                FillCircle(center + laneX, center + laneY, 4);
        }
    }

    private static void Blit(
        byte[] pixels,
        int stride,
        int height,
        byte[] sprite,
        int spriteWidth,
        int spriteHeight,
        float originX,
        float originY,
        bool subtract)
    {
        if (sprite.Length < spriteWidth * spriteHeight * 4)
            return;

        var x0 = Mathf.FloorToInt(originX);
        var y0 = Mathf.FloorToInt(originY);
        for (var y = 0; y < spriteHeight; y++)
        {
            var py = y0 + y;
            if ((uint)py >= (uint)height)
                continue;

            for (var x = 0; x < spriteWidth; x++)
            {
                var source = ((y * spriteWidth) + x) * 4;
                var sourceAlpha = sprite[source + 3];
                if (sourceAlpha == 0)
                    continue;

                var px = x0 + x;
                if ((uint)px >= (uint)stride)
                    continue;

                var i = ((py * stride) + px) * 4;
                if (subtract)
                {
                    pixels[i + 3] = (byte)Math.Max(0, pixels[i + 3] - sourceAlpha);
                    continue;
                }

                pixels[i] = (byte)(sprite[source] * DarkR / 255);
                pixels[i + 1] = 0;
                pixels[i + 2] = (byte)(sprite[source + 2] * DarkR / 255);
                pixels[i + 3] = sourceAlpha;
            }
        }
    }

    private static void Stamp(int anchorX, int anchorY, bool turn)
    {
        var state = Data;
        for (var y = 0; y < StripHeight; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var src = ((y * Width) + x) * 4;
                var alpha = state.StripPixels[src + 3];
                if (alpha == 0)
                    continue;

                var dx = turn ? anchorX - x : anchorX + x;
                var dy = turn ? anchorY - y : anchorY + y;
                if ((uint)dx >= Width || (uint)dy >= Width)
                    continue;

                var dst = ((dy * Width) + dx) * 4;
                if (alpha == 255 || state.BoxPixels[dst + 3] == 0)
                {
                    state.BoxPixels[dst] = state.StripPixels[src];
                    state.BoxPixels[dst + 1] = state.StripPixels[src + 1];
                    state.BoxPixels[dst + 2] = state.StripPixels[src + 2];
                    state.BoxPixels[dst + 3] = alpha;
                    continue;
                }

                var keep = state.BoxPixels[dst + 3] * (255 - alpha) / 255;
                var outA = alpha + keep;
                var dr = state.BoxPixels[dst];
                var dg = state.BoxPixels[dst + 1];
                var db = state.BoxPixels[dst + 2];
                state.BoxPixels[dst] = (byte)(((state.StripPixels[src] * alpha) + (dr * keep)) / outA);
                state.BoxPixels[dst + 1] = (byte)(((state.StripPixels[src + 1] * alpha) + (dg * keep)) / outA);
                state.BoxPixels[dst + 2] = (byte)(((state.StripPixels[src + 2] * alpha) + (db * keep)) / outA);
                state.BoxPixels[dst + 3] = (byte)outA;
            }
        }
    }

    private static void FillRect(int x, int y, int height, int width, byte r, byte b)
    {
        var state = Data;
        if (width < 0)
        {
            x += width;
            width = -width;
        }

        if (height < 0)
        {
            y += height;
            height = -height;
        }

        var x1 = Math.Clamp(x, 0, Width);
        var y1 = Math.Clamp(y, 0, Width);
        var x2 = Math.Clamp(x + width, 0, Width);
        var y2 = Math.Clamp(y + height, 0, Width);
        for (var py = y1; py < y2; py++)
        {
            for (var px = x1; px < x2; px++)
            {
                var i = ((py * Width) + px) * 4;
                state.BoxPixels[i] = r;
                state.BoxPixels[i + 1] = 0;
                state.BoxPixels[i + 2] = b;
                state.BoxPixels[i + 3] = 255;
            }
        }
    }

    private static void FillCircle(int centerX, int centerY, int radius)
    {
        var state = Data;
        var limit = radius * radius;
        for (var y = centerY - radius; y <= centerY + radius; y++)
        {
            if ((uint)y >= Width)
                continue;

            for (var x = centerX - radius; x <= centerX + radius; x++)
            {
                if ((uint)x >= Width)
                    continue;

                var dx = x - centerX;
                var dy = y - centerY;
                if ((dx * dx) + (dy * dy) > limit)
                    continue;

                var i = ((y * Width) + x) * 4;
                state.BoxPixels[i] = LightR;
                state.BoxPixels[i + 1] = 0;
                state.BoxPixels[i + 2] = LightR;
                state.BoxPixels[i + 3] = 255;
            }
        }
    }

}
