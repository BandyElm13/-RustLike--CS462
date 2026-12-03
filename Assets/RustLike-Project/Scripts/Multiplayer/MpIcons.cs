using UnityEngine;

/// <summary>
/// Generated sprites for multiplayer UI: a small astronaut (helmet + visor + body + backpack) drawn in white
/// so Image.color tints it to the player's slot colour (yellow / red / blue / green, like the concept art).
/// The visor and outline stay dark at any tint. Used on the minimap, team HUD, lobby slots and death pings.
/// </summary>
public static class MpIcons
{
    private static Sprite astronaut, ring, dot, bar;

    // ---- Picture icons: the 4 astronaut concepts (idle pose), cropped PNGs in Multiplayer/Resources/.
    //   MpAstronaut_1..4.png      full body (lobby player cards)
    //   MpAstronautHead_1..4.png  tighter helmet + chest crop (minimap, team HUD, pings, crew list)
    // If a PNG is missing, the generated white astronaut tinted in the slot colour is used instead.
    private static readonly Sprite[] pictures = new Sprite[MpConfig.MaxPlayers];
    private static readonly Sprite[] heads = new Sprite[MpConfig.MaxPlayers];
    private static readonly bool[] loaded = new bool[MpConfig.MaxPlayers];

    private static void LoadPictures(int slot)
    {
        if (slot < 0 || slot >= MpConfig.MaxPlayers || loaded[slot]) return;
        loaded[slot] = true;
        pictures[slot] = Resources.Load<Sprite>("MpAstronaut_" + (slot + 1));
        heads[slot] = Resources.Load<Sprite>("MpAstronautHead_" + (slot + 1));
        if (heads[slot] == null) heads[slot] = pictures[slot];
        if (pictures[slot] == null) pictures[slot] = heads[slot];
    }

    /// <summary>True if this slot has its concept-art picture (then don't tint it: use IconTint).</summary>
    public static bool HasPicture(int slot) { LoadPictures(slot); return slot >= 0 && slot < MpConfig.MaxPlayers && pictures[slot] != null; }

    /// <summary>The player's icon: concept picture if imported, else the generated astronaut. small = tight crop.</summary>
    public static Sprite For(int slot, bool small)
    {
        LoadPictures(slot);
        if (slot >= 0 && slot < MpConfig.MaxPlayers)
        {
            Sprite s = small ? heads[slot] : pictures[slot];
            if (s != null) return s;
        }
        return Astronaut();
    }

    /// <summary>Image.color for For(): white for pictures (true colours), the slot colour for the generated one.</summary>
    public static Color IconTint(int slot) => HasPicture(slot) ? Color.white : MpConfig.SlotColor(slot);

    /// <summary>Astronaut icon (64x64, white body, dark visor/outline).</summary>
    public static Sprite Astronaut()
    {
        if (astronaut != null) return astronaut;
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
            // shapes (signed distance, < 0 inside)
            float helmet = Vector2.Distance(p, new Vector2(32f, 42f)) - 15f;
            float body = RoundBox(p, new Vector2(32f, 17f), new Vector2(13f, 13f), 6f);
            float pack = RoundBox(p, new Vector2(32f, 22f), new Vector2(17f, 10f), 4f);
            float visor = RoundBox(p, new Vector2(35f, 43f), new Vector2(9f, 6f), 5f);
            float suit = Mathf.Min(helmet, Mathf.Min(body, pack));

            float aSuit = Mathf.Clamp01(0.5f - suit);
            float aOutline = Mathf.Clamp01(0.5f - (suit - 2.5f));
            float aVisor = Mathf.Clamp01(0.5f - visor);

            // outline (dark) under the white suit, visor dark with a small white glint
            Color c = new Color(0.06f, 0.05f, 0.05f, aOutline);
            c = Color.Lerp(c, new Color(1f, 1f, 1f, 1f), aSuit);
            Color visorCol = new Color(0.08f, 0.09f, 0.12f, 1f);
            if (Vector2.Distance(p, new Vector2(39f, 46f)) < 2.2f) visorCol = new Color(0.85f, 0.9f, 1f, 1f);
            c = Color.Lerp(c, visorCol, aVisor * aSuit);
            px[y * size + x] = c;
        }
        tex.SetPixels(px);
        tex.Apply();
        astronaut = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        astronaut.name = "MP_Astronaut";
        return astronaut;
    }

    /// <summary>Thin circle outline (for the "downed" pulse on the map / screen).</summary>
    public static Sprite Ring()
    {
        if (ring != null) return ring;
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Mathf.Abs(Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f)) - 28f) - 2.5f;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d)));
        }
        tex.Apply();
        ring = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return ring;
    }

    /// <summary>Plain white square (bars, fills).</summary>
    public static Sprite White()
    {
        if (bar != null) return bar;
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var px = new Color[16];
        for (int i = 0; i < 16; i++) px[i] = Color.white;
        tex.SetPixels(px);
        tex.Apply();
        bar = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
        return bar;
    }

    /// <summary>Round dot.</summary>
    public static Sprite Dot()
    {
        if (dot != null) return dot;
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(16f, 16f)) - 13f;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d)));
        }
        tex.Apply();
        dot = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return dot;
    }

    private static float RoundBox(Vector2 p, Vector2 center, Vector2 half, float r)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x - center.x) - (half.x - r), Mathf.Abs(p.y - center.y) - (half.y - r));
        Vector2 qm = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f));
        return qm.magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
    }

    // ------------------------------------------------------------------ ping sound

    private static AudioClip ping;

    /// <summary>Short two-tone alert (generated, so it needs no audio file).</summary>
    public static AudioClip PingSound()
    {
        if (ping != null) return ping;
        const int rate = 44100;
        int n = (int)(rate * 0.42f);
        float[] data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float f = t < 0.18f ? 880f : (t > 0.22f ? 660f : 0f);
            float local = t < 0.18f ? t : t - 0.22f;
            float env = f == 0f ? 0f : Mathf.Clamp01(local * 60f) * Mathf.Clamp01((0.18f - local) * 25f);
            data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * 0.35f * env;
        }
        ping = AudioClip.Create("MP_Ping", n, 1, rate, false);
        ping.SetData(data, 0);
        return ping;
    }
}
