using System;
using System.Collections.Generic;
using UnityEngine;

public enum RippedIcon
{
    Trophy,
    Palette,
    Gear,
    Hand,
    Coin,
    Back,
    Next,
    Minus,
    Plus,
    Speaker,
    Bolt,
    Monitor,
    Person,
    Check,
    Sliders
}

public static class RippedUi
{
    private const int IconSize = 128;
    private const float PixelsPerUnit = 420f;

    private static readonly Dictionary<RippedIcon, Texture2D> icons = new Dictionary<RippedIcon, Texture2D>();
    private static readonly Dictionary<string, Texture2D> shapes = new Dictionary<string, Texture2D>();
    private static Texture2D wallpaper;

    public static Texture2D Icon(RippedIcon icon)
    {
        if (icons.TryGetValue(icon, out Texture2D cached) && cached != null)
        {
            return cached;
        }

        Texture2D texture = Render(IconSize, IconSize, (x, y) => IconDistance(icon, x, y));
        icons[icon] = texture;
        return texture;
    }

    public static Texture2D RoundedRect(float width, float height, float radius)
    {
        int w = Mathf.Clamp(Mathf.RoundToInt(width * PixelsPerUnit), 8, 1024);
        int h = Mathf.Clamp(Mathf.RoundToInt(height * PixelsPerUnit), 8, 1024);
        float r = Mathf.Min(radius * PixelsPerUnit, Mathf.Min(w, h) * 0.5f);
        string key = "rect" + w + "x" + h + "r" + Mathf.RoundToInt(r);
        if (shapes.TryGetValue(key, out Texture2D cached) && cached != null)
        {
            return cached;
        }

        float halfW = w * 0.5f;
        float halfH = h * 0.5f;
        Texture2D texture = Render(w, h, (x, y) => Box(x, y, halfW, halfH, halfW, halfH, r));
        shapes[key] = texture;
        return texture;
    }

    public static Texture2D Circle()
    {
        if (shapes.TryGetValue("circle", out Texture2D cached) && cached != null)
        {
            return cached;
        }

        Texture2D texture = Render(IconSize, IconSize, (x, y) => Circ(x, y, 64f, 64f, 62f));
        shapes["circle"] = texture;
        return texture;
    }

    public static Texture2D Ring(float thickness)
    {
        int percent = Mathf.RoundToInt(Mathf.Clamp(thickness, 0.02f, 0.5f) * 100f);
        string key = "ring" + percent;
        if (shapes.TryGetValue(key, out Texture2D cached) && cached != null)
        {
            return cached;
        }

        float inner = 62f * (1f - percent / 100f);
        Texture2D texture = Render(IconSize, IconSize, (x, y) => Cut(Circ(x, y, 64f, 64f, 62f), Circ(x, y, 64f, 64f, inner)));
        shapes[key] = texture;
        return texture;
    }

    public static Texture2D Wallpaper(float width, float height, float radius)
    {
        if (wallpaper != null)
        {
            return wallpaper;
        }

        int w = Mathf.RoundToInt(width * PixelsPerUnit);
        int h = Mathf.RoundToInt(height * PixelsPerUnit);
        float r = radius * PixelsPerUnit;
        Color32[] pixels = new Color32[w * h];
        Color top = new Color(0.11f, 0.18f, 0.36f);
        Color bottom = new Color(0.04f, 0.06f, 0.12f);
        Color glow = new Color(0.25f, 0.4f, 0.85f);
        float glowX = w * 0.2f;
        float glowY = h * 0.85f;
        float glowRadius = w * 0.55f;

        for (int y = 0; y < h; y++)
        {
            float t = y / (float)(h - 1);
            Color baseColor = Color.Lerp(bottom, top, t);
            for (int x = 0; x < w; x++)
            {
                float dx = x - glowX;
                float dy = y - glowY;
                float g = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / glowRadius);
                Color color = Color.Lerp(baseColor, glow, g * g * 0.45f);
                float edge = Box(x + 0.5f, y + 0.5f, w * 0.5f, h * 0.5f, w * 0.5f, h * 0.5f, r);
                byte alpha = (byte)(Mathf.Clamp01(0.5f - edge) * 255f);
                pixels[y * w + x] = new Color32((byte)(color.r * 255f), (byte)(color.g * 255f), (byte)(color.b * 255f), alpha);
            }
        }

        Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        wallpaper = texture;
        return texture;
    }

    private static Texture2D Render(int width, int height, Func<float, float, float> distance)
    {
        Color32[] pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float d = distance(x + 0.5f, y + 0.5f);
                byte alpha = (byte)(Mathf.Clamp01(0.5f - d) * 255f);
                pixels[y * width + x] = new Color32(255, 255, 255, alpha);
            }
        }

        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private static float IconDistance(RippedIcon icon, float x, float y)
    {
        switch (icon)
        {
            case RippedIcon.Trophy:
                return Trophy(x, y);
            case RippedIcon.Palette:
                return Palette(x, y);
            case RippedIcon.Gear:
                return Gear(x, y);
            case RippedIcon.Hand:
                return Hand(x, y);
            case RippedIcon.Coin:
                return Coin(x, y);
            case RippedIcon.Back:
                return Back(x, y);
            case RippedIcon.Next:
                return Back(128f - x, y);
            case RippedIcon.Minus:
                return Seg(x, y, 34f, 64f, 94f, 64f, 12f);
            case RippedIcon.Plus:
                return Union(Seg(x, y, 34f, 64f, 94f, 64f, 12f), Seg(x, y, 64f, 34f, 64f, 94f, 12f));
            case RippedIcon.Speaker:
                return Speaker(x, y);
            case RippedIcon.Bolt:
                return Bolt(x, y);
            case RippedIcon.Monitor:
                return Monitor(x, y);
            case RippedIcon.Person:
                return Person(x, y);
            case RippedIcon.Sliders:
                return Sliders(x, y);
            default:
                return Union(Seg(x, y, 30f, 66f, 54f, 42f, 14f), Seg(x, y, 54f, 42f, 98f, 92f, 14f));
        }
    }

    private static float Trophy(float x, float y)
    {
        float cup = Union(Box(x, y, 64f, 86f, 26f, 20f, 4f), Circ(x, y, 64f, 66f, 26f));
        float handleLeft = Cut(Circ(x, y, 32f, 88f, 15f), Circ(x, y, 32f, 88f, 8f));
        float handleRight = Cut(Circ(x, y, 96f, 88f, 15f), Circ(x, y, 96f, 88f, 8f));
        float neck = Box(x, y, 64f, 44f, 8f, 8f, 2f);
        float stem = Box(x, y, 64f, 32f, 14f, 4f, 2f);
        float baseShape = Box(x, y, 64f, 20f, 28f, 6f, 3f);
        return Union(Union(Union(cup, handleLeft), Union(handleRight, neck)), Union(stem, baseShape));
    }

    private static float Palette(float x, float y)
    {
        float body = Circ(x, y, 64f, 64f, 52f);
        float holes = Union(Union(Circ(x, y, 40f, 72f, 9f), Circ(x, y, 52f, 98f, 9f)), Union(Circ(x, y, 82f, 98f, 9f), Circ(x, y, 100f, 74f, 9f)));
        float thumb = Circ(x, y, 88f, 36f, 14f);
        return Cut(Cut(body, holes), thumb);
    }

    private static float Gear(float x, float y)
    {
        float shape = Circ(x, y, 64f, 64f, 34f);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * 45f * Mathf.Deg2Rad;
            float c = Mathf.Cos(angle);
            float s = Mathf.Sin(angle);
            shape = Union(shape, Seg(x, y, 64f + c * 30f, 64f + s * 30f, 64f + c * 45f, 64f + s * 45f, 17f));
        }

        return Cut(shape, Circ(x, y, 64f, 64f, 16f));
    }

    private static float Hand(float x, float y)
    {
        float palm = Box(x, y, 64f, 46f, 30f, 24f, 12f);
        float fingers = Union(Union(Seg(x, y, 40f, 64f, 40f, 100f, 12f), Seg(x, y, 54f, 64f, 54f, 108f, 12f)), Union(Seg(x, y, 68f, 64f, 68f, 108f, 12f), Seg(x, y, 82f, 64f, 82f, 98f, 12f)));
        float thumb = Seg(x, y, 34f, 50f, 14f, 78f, 12f);
        return Union(Union(palm, fingers), thumb);
    }

    private static float Coin(float x, float y)
    {
        float disk = Circ(x, y, 64f, 64f, 50f);
        float groove = Cut(Circ(x, y, 64f, 64f, 38f), Circ(x, y, 64f, 64f, 32f));
        return Cut(disk, groove);
    }

    private static float Back(float x, float y)
    {
        return Union(Seg(x, y, 84f, 100f, 46f, 64f, 14f), Seg(x, y, 46f, 64f, 84f, 28f, 14f));
    }

    private static float Speaker(float x, float y)
    {
        float body = Box(x, y, 34f, 64f, 10f, 14f, 3f);
        float cone = Union(Tri(x, y, 44f, 50f, 44f, 78f, 76f, 100f), Tri(x, y, 44f, 50f, 76f, 100f, 76f, 28f));
        float angle = Mathf.Atan2(y - 64f, x - 80f);
        float waves = 100f;
        if (Mathf.Abs(angle) < 0.8f)
        {
            float ringA = Cut(Circ(x, y, 80f, 64f, 26f), Circ(x, y, 80f, 64f, 18f));
            float ringB = Cut(Circ(x, y, 80f, 64f, 42f), Circ(x, y, 80f, 64f, 34f));
            waves = Union(ringA, ringB);
        }

        return Union(Union(body, cone), waves);
    }

    private static float Bolt(float x, float y)
    {
        return Union(Tri(x, y, 82f, 118f, 34f, 58f, 64f, 58f), Tri(x, y, 46f, 70f, 94f, 70f, 50f, 10f));
    }

    private static float Monitor(float x, float y)
    {
        float frame = Cut(Box(x, y, 64f, 74f, 48f, 34f, 8f), Box(x, y, 64f, 74f, 40f, 26f, 4f));
        float stem = Seg(x, y, 64f, 40f, 64f, 26f, 8f);
        float footing = Box(x, y, 64f, 20f, 22f, 4f, 2f);
        return Union(Union(frame, stem), footing);
    }

    private static float Person(float x, float y)
    {
        float head = Circ(x, y, 64f, 88f, 22f);
        float body = Mathf.Max(Circ(x, y, 64f, 22f, 44f), y - 62f);
        return Union(head, body);
    }

    private static float Sliders(float x, float y)
    {
        float[] rows = { 96f, 64f, 32f };
        float[] knobs = { 84f, 44f, 76f };
        float shape = 100f;
        for (int i = 0; i < rows.Length; i++)
        {
            float line = Cut(Seg(x, y, 22f, rows[i], 106f, rows[i], 8f), Circ(x, y, knobs[i], rows[i], 16f));
            shape = Union(shape, Union(line, Circ(x, y, knobs[i], rows[i], 10f)));
        }

        return shape;
    }

    private static float Union(float a, float b)
    {
        return Mathf.Min(a, b);
    }

    private static float Cut(float a, float b)
    {
        return Mathf.Max(a, -b);
    }

    private static float Circ(float x, float y, float cx, float cy, float r)
    {
        float dx = x - cx;
        float dy = y - cy;
        return Mathf.Sqrt(dx * dx + dy * dy) - r;
    }

    private static float Box(float x, float y, float cx, float cy, float hw, float hh, float r)
    {
        float qx = Mathf.Abs(x - cx) - hw + r;
        float qy = Mathf.Abs(y - cy) - hh + r;
        float ox = Mathf.Max(qx, 0f);
        float oy = Mathf.Max(qy, 0f);
        return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
    }

    private static float Seg(float x, float y, float ax, float ay, float bx, float by, float thickness)
    {
        float pax = x - ax;
        float pay = y - ay;
        float bax = bx - ax;
        float bay = by - ay;
        float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
        float dx = pax - bax * h;
        float dy = pay - bay * h;
        return Mathf.Sqrt(dx * dx + dy * dy) - thickness * 0.5f;
    }

    private static float Tri(float x, float y, float ax, float ay, float bx, float by, float cx, float cy)
    {
        float e0x = bx - ax;
        float e0y = by - ay;
        float e1x = cx - bx;
        float e1y = cy - by;
        float e2x = ax - cx;
        float e2y = ay - cy;
        float v0x = x - ax;
        float v0y = y - ay;
        float v1x = x - bx;
        float v1y = y - by;
        float v2x = x - cx;
        float v2y = y - cy;

        float t0 = Mathf.Clamp01((v0x * e0x + v0y * e0y) / (e0x * e0x + e0y * e0y));
        float t1 = Mathf.Clamp01((v1x * e1x + v1y * e1y) / (e1x * e1x + e1y * e1y));
        float t2 = Mathf.Clamp01((v2x * e2x + v2y * e2y) / (e2x * e2x + e2y * e2y));
        float p0x = v0x - e0x * t0;
        float p0y = v0y - e0y * t0;
        float p1x = v1x - e1x * t1;
        float p1y = v1y - e1y * t1;
        float p2x = v2x - e2x * t2;
        float p2y = v2y - e2y * t2;

        float s = Mathf.Sign(e0x * e2y - e0y * e2x);
        float d0 = p0x * p0x + p0y * p0y;
        float d1 = p1x * p1x + p1y * p1y;
        float d2 = p2x * p2x + p2y * p2y;
        float c0 = s * (v0x * e0y - v0y * e0x);
        float c1 = s * (v1x * e1y - v1y * e1x);
        float c2 = s * (v2x * e2y - v2y * e2x);

        float dx = Mathf.Min(Mathf.Min(d0, d1), d2);
        float dy = Mathf.Min(Mathf.Min(c0, c1), c2);
        return -Mathf.Sqrt(dx) * Mathf.Sign(dy);
    }
}
