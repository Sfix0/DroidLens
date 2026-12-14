using System;
using System.Buffers;

namespace DroidLens.Client.Helpers;

/// <summary>
/// Ultra-lightweight in-place BGRA stream blur using a Downscale -> 3x3 Box Blur -> Bilinear Upscale pipeline.
/// Operating on a tiny ~40px-wide thumbnail keeps CPU cost under ~1% at 30fps with zero per-frame GC allocations.
/// </summary>
public static class FrameBlurHelper
{
    private const int TargetThumbWidth = 40;

    public static void ApplyInPlace(byte[] bgra, int width, int height)
    {
        if (width < 4 || height < 4 || bgra.Length < width * height * 4)
            return;

        int tw = Math.Min(TargetThumbWidth, width);
        int th = Math.Clamp(tw * height / width, 16, 64);
        int thumbBytes = tw * th * 4;

        byte[] thumbA = ArrayPool<byte>.Shared.Rent(thumbBytes);
        byte[] thumbB = ArrayPool<byte>.Shared.Rent(thumbBytes);

        try
        {
            Downscale(bgra, width, height, thumbA, tw, th);
            BoxBlur3x3(thumbA, thumbB, tw, th);
            UpscaleBilinear(thumbB, tw, th, bgra, width, height);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(thumbA);
            ArrayPool<byte>.Shared.Return(thumbB);
        }
    }

    private static void Downscale(byte[] src, int sw, int sh, byte[] dst, int dw, int dh)
    {
        // 4-tap sub-region average per thumbnail pixel to avoid shimmering on fine details.
        for (int y = 0; y < dh; y++)
        {
            int sy0 = y * sh / dh;
            int sy1 = Math.Min(sh - 1, sy0 + Math.Max(1, sh / (dh * 2)));
            int row0 = sy0 * sw;
            int row1 = sy1 * sw;
            int dstRow = y * dw * 4;

            for (int x = 0; x < dw; x++)
            {
                int sx0 = x * sw / dw;
                int sx1 = Math.Min(sw - 1, sx0 + Math.Max(1, sw / (dw * 2)));

                int i00 = (row0 + sx0) * 4;
                int i10 = (row0 + sx1) * 4;
                int i01 = (row1 + sx0) * 4;
                int i11 = (row1 + sx1) * 4;

                int di = dstRow + x * 4;
                dst[di]     = (byte)((src[i00]     + src[i10]     + src[i01]     + src[i11])     >> 2);
                dst[di + 1] = (byte)((src[i00 + 1] + src[i10 + 1] + src[i01 + 1] + src[i11 + 1]) >> 2);
                dst[di + 2] = (byte)((src[i00 + 2] + src[i10 + 2] + src[i01 + 2] + src[i11 + 2]) >> 2);
                dst[di + 3] = 255;
            }
        }
    }

    private static void BoxBlur3x3(byte[] src, byte[] dst, int w, int h)
    {
        for (int y = 0; y < h; y++)
        {
            int ym = Math.Max(0, y - 1);
            int yp = Math.Min(h - 1, y + 1);
            int r0 = ym * w * 4;
            int r1 = y  * w * 4;
            int r2 = yp * w * 4;

            for (int x = 0; x < w; x++)
            {
                int xm = Math.Max(0, x - 1) * 4;
                int xc = x * 4;
                int xp = Math.Min(w - 1, x + 1) * 4;

                int b = src[r0 + xm] + src[r0 + xc] + src[r0 + xp]
                      + src[r1 + xm] + src[r1 + xc] + src[r1 + xp]
                      + src[r2 + xm] + src[r2 + xc] + src[r2 + xp];

                int g = src[r0 + xm + 1] + src[r0 + xc + 1] + src[r0 + xp + 1]
                      + src[r1 + xm + 1] + src[r1 + xc + 1] + src[r1 + xp + 1]
                      + src[r2 + xm + 1] + src[r2 + xc + 1] + src[r2 + xp + 1];

                int r = src[r0 + xm + 2] + src[r0 + xc + 2] + src[r0 + xp + 2]
                      + src[r1 + xm + 2] + src[r1 + xc + 2] + src[r1 + xp + 2]
                      + src[r2 + xm + 2] + src[r2 + xc + 2] + src[r2 + xp + 2];

                int di = r1 + xc;
                dst[di]     = (byte)(b / 9);
                dst[di + 1] = (byte)(g / 9);
                dst[di + 2] = (byte)(r / 9);
                dst[di + 3] = 255;
            }
        }
    }

    private static void UpscaleBilinear(byte[] src, int sw, int sh, byte[] dst, int dw, int dh)
    {
        // Precompute horizontal interpolation indices & 8-bit weights once per frame.
        Span<int> x0Arr = dw <= 4096 ? stackalloc int[dw] : new int[dw];
        Span<int> x1Arr = dw <= 4096 ? stackalloc int[dw] : new int[dw];
        Span<int> wxArr = dw <= 4096 ? stackalloc int[dw] : new int[dw];

        int scaleX = ((sw - 1) << 8) / Math.Max(1, dw - 1);
        for (int x = 0; x < dw; x++)
        {
            int fx = x * scaleX;
            int x0 = fx >> 8;
            int x1 = Math.Min(sw - 1, x0 + 1);
            x0Arr[x] = x0 * 4;
            x1Arr[x] = x1 * 4;
            wxArr[x] = fx & 0xFF;
        }

        int scaleY = ((sh - 1) << 8) / Math.Max(1, dh - 1);
        for (int y = 0; y < dh; y++)
        {
            int fy = y * scaleY;
            int y0 = fy >> 8;
            int y1 = Math.Min(sh - 1, y0 + 1);
            int wy = fy & 0xFF;
            int invWy = 256 - wy;

            int row0 = y0 * sw * 4;
            int row1 = y1 * sw * 4;
            int dstRow = y * dw * 4;

            for (int x = 0; x < dw; x++)
            {
                int ox0 = x0Arr[x];
                int ox1 = x1Arr[x];
                int wx  = wxArr[x];
                int invWx = 256 - wx;

                int w00 = invWx * invWy;
                int w10 = wx    * invWy;
                int w01 = invWx * wy;
                int w11 = wx    * wy;

                int i00 = row0 + ox0;
                int i10 = row0 + ox1;
                int i01 = row1 + ox0;
                int i11 = row1 + ox1;

                int di = dstRow + x * 4;
                dst[di]     = (byte)((src[i00]     * w00 + src[i10]     * w10 + src[i01]     * w01 + src[i11]     * w11) >> 16);
                dst[di + 1] = (byte)((src[i00 + 1] * w00 + src[i10 + 1] * w10 + src[i01 + 1] * w01 + src[i11 + 1] * w11) >> 16);
                dst[di + 2] = (byte)((src[i00 + 2] * w00 + src[i10 + 2] * w10 + src[i01 + 2] * w01 + src[i11 + 2] * w11) >> 16);
                dst[di + 3] = 255;
            }
        }
    }
}
