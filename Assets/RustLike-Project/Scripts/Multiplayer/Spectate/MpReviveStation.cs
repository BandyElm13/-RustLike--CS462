// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Hub revive station. A living player walks up to the ReviveStation on the ship, holds Interact,
/// and pays MpConfig.StationReviveCost from the team score to bring one fully dead teammate back
/// at ReviveSpawn. The popup matches the other HUD housings: "Revive [name]", the cost, and the hold line,
/// with a radial wheel and a manufacture sound while Interact is held.
/// Added by MpGameScene. Does nothing in scenes that have no station.
/// </summary>
public class MpReviveStation : MonoBehaviour
{
    private static readonly Color Orange = new Color32(255, 121, 0, 255);
    private static readonly Color HousingColor = new Color32(25, 25, 27, 255);
    private static readonly Color KeyColor = new Color(1f, 0.82f, 0.5f, 1f);

    private static Sprite ring;
    private static AudioClip repairClip;

    private readonly List<MpPlayer> dead = new List<MpPlayer>();

    private Transform station;
    private float nextFind;
    private Image housing;
    private Image wheel;
    private TextMeshProUGUI nameText;
    private TextMeshProUGUI costText;
    private TextMeshProUGUI holdText;
    private TextMeshProUGUI switchText;
    private AudioSource source;

    private float hold;
    private int selected;
    private int holdingId = -1;
    private bool waitingRelease;
    private bool playing;

    private void Awake() => Build();

    private void Update()
    {
        if (!MultiplayerSession.InGame || PauseMenu.IsPaused || ShipCinematics.IsPlaying
            || SceneManager.GetActiveScene().name != MpConfig.StartScene)
        {
            CancelHold();
            Hide();
            return;
        }

        if (station == null)
        {
            if (Time.unscaledTime < nextFind) { Hide(); return; }
            nextFind = Time.unscaledTime + 0.5f;
            station = MpSpectate.FindReviveStation();
            if (station == null) { Hide(); return; }
            EnsureAudio();
        }

        Transform player = ShipCinematics.FindPlayer();
        PlayerStats stats = player != null ? player.GetComponent<PlayerStats>() : null;
        bool canHelp = stats != null && !stats.isDead && !MpSpectate.IsSpectating && !MpDowned.IsDown;
        if (!canHelp || DistanceTo(player) > MpConfig.StationReviveRange)
        {
            CancelHold();
            Hide();
            return;
        }

        CollectDead();
        if (dead.Count == 0)
        {
            CancelHold();
            Hide();
            return;
        }

        if (selected >= dead.Count) selected = 0;
        if (hold <= 0f && !waitingRelease)
        {
            if (GameKeys.Down(GameAction.Left)) selected = (selected + dead.Count - 1) % dead.Count;
            if (GameKeys.Down(GameAction.Right)) selected = (selected + 1) % dead.Count;
        }

        MpPlayer target = dead[selected];
        if (holdingId >= 0 && target.Id != holdingId)
        {
            int keep = IndexOf(holdingId);
            if (keep >= 0) { selected = keep; target = dead[selected]; }
            else CancelHold();
        }

        bool afford = MultiplayerSession.TeamScore >= MpConfig.StationReviveCost;
        Show(target, afford);

        bool held = GameKeys.Held(GameAction.Interact);
        if (!held) waitingRelease = false;
        if (!afford || !held || waitingRelease)
        {
            if (hold > 0f || playing) CancelHold();
            return;
        }

        if (hold <= 0f)
        {
            holdingId = target.Id;
            PlayRepair();
        }
        hold += Time.deltaTime;
        float u = Mathf.Clamp01(hold / Mathf.Max(0.1f, MpConfig.StationReviveHoldSeconds));
        if (wheel != null) wheel.fillAmount = u;
        if (u < 1f) return;

        int id = target.Id;
        waitingRelease = true;
        hold = 0f;
        holdingId = -1;
        playing = false; // let the clip finish its last chord
        if (wheel != null) wheel.fillAmount = 0f;
        MultiplayerSession.SendStationRevive(id);
    }

    private void CollectDead()
    {
        dead.Clear();
        foreach (MpPlayer p in MultiplayerSession.Players)
            if (p.Id != MultiplayerSession.LocalId && p.Dead)
                dead.Add(p);
    }

    private int IndexOf(int id)
    {
        for (int i = 0; i < dead.Count; i++)
            if (dead[i].Id == id) return i;
        return -1;
    }

    private float DistanceTo(Transform player)
    {
        Vector3 point = player.position;
        float best = Vector3.Distance(point, station.position);
        Renderer[] renders = station.GetComponentsInChildren<Renderer>();
        for (int i = 0; i < renders.Length; i++)
        {
            if (renders[i] == null) continue;
            float d = Vector3.Distance(point, renders[i].bounds.ClosestPoint(point));
            if (d < best) best = d;
        }
        return best;
    }

    private void Show(MpPlayer target, bool afford)
    {
        if (housing != null && !housing.gameObject.activeSelf) housing.gameObject.SetActive(true);

        string name = target != null && !string.IsNullOrEmpty(target.Name) ? target.Name : "Teammate";
        if (nameText != null)
        {
            nameText.text = "Revive " + name;
            nameText.color = target != null ? target.Color : Orange;
        }
        if (costText != null)
        {
            costText.text = MpConfig.StationReviveCost.ToString();
            costText.color = afford ? Orange : MpUi.Red;
        }
        if (holdText != null)
        {
            holdText.text = afford
                ? "Hold " + GameKeys.KeyName(GameAction.Interact) + " to revive"
                : "Not enough points";
            holdText.color = afford ? KeyColor : MpUi.Red;
        }
        if (switchText != null)
        {
            switchText.text = dead.Count > 1
                ? GameKeys.KeyName(GameAction.Left) + "  " + GameKeys.KeyName(GameAction.Right) + "  to choose"
                : "";
        }
    }

    private void Hide()
    {
        if (housing != null && housing.gameObject.activeSelf) housing.gameObject.SetActive(false);
        if (wheel != null) wheel.fillAmount = 0f;
    }

    private void CancelHold()
    {
        hold = 0f;
        holdingId = -1;
        if (wheel != null) wheel.fillAmount = 0f;
        if (playing && source != null) source.Stop();
        playing = false;
    }

    private void EnsureAudio()
    {
        if (station == null) return;
        Transform child = station.Find("ReviveStationAudio");
        GameObject go;
        if (child != null) go = child.gameObject;
        else
        {
            go = new GameObject("ReviveStationAudio");
            go.transform.SetParent(station, false);
        }
        source = go.GetComponent<AudioSource>();
        if (source == null) source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 1f;
        source.minDistance = 1.5f;
        source.maxDistance = 18f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.clip = RepairClip();
    }

    private void PlayRepair()
    {
        EnsureAudio();
        if (source == null) return;
        source.volume = 0.9f * Mathf.Clamp01(GameAudioSettings.Sfx);
        source.clip = RepairClip();
        source.time = 0f;
        source.Play();
        playing = true;
    }

    private void Build()
    {
        const float w = 520f;
        const float h = 196f;
        float cx = w * 0.5f;

        Transform canvas = HoloPanel.CreateCanvas(transform, "MP_Revive_Canvas", 70);
        housing = HealthHUD.CreateElement<Image>(canvas, "Revive_Housing", Vector2.zero, new Vector2(w, h));
        RectTransform rect = housing.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, 72f);

        housing.color = new Color(HousingColor.r, HousingColor.g, HousingColor.b, 0.9f);
        int iw = Mathf.RoundToInt(w);
        int ih = Mathf.RoundToInt(h);
        housing.sprite = HealthHUD.CreateSprite(iw, ih, (x, y) => Mathf.Min(
            HealthHUD.RoundedDistance(x, y, cx, ih - 14f, 62f, 14f, 6.75f),
            HealthHUD.RoundedDistance(x, y, cx, (ih - 19f) * 0.5f, cx, (ih - 23f) * 0.5f, 6.75f)));

        HealthHUD.CreateText(housing.transform, "Revive", new Vector2(cx - 60f, 0f), new Vector2(120f, 28f), Orange, MpUi.Font);

        Image track = HealthHUD.CreateElement<Image>(housing.transform, "WheelTrack", new Vector2(28f, -50f), new Vector2(112f, 112f));
        track.sprite = Ring();
        track.color = new Color(1f, 1f, 1f, 0.16f);

        wheel = HealthHUD.CreateElement<Image>(housing.transform, "Wheel", new Vector2(28f, -50f), new Vector2(112f, 112f));
        wheel.sprite = Ring();
        wheel.color = Orange;
        wheel.type = Image.Type.Filled;
        wheel.fillMethod = Image.FillMethod.Radial360;
        wheel.fillOrigin = (int)Image.Origin360.Top;
        wheel.fillClockwise = true;
        wheel.fillAmount = 0f;

        nameText = HealthHUD.CreateText(housing.transform, "Revive", new Vector2(156f, -46f), new Vector2(340f, 40f), Orange, MpUi.Font);
        costText = HealthHUD.CreateText(housing.transform, "1000", new Vector2(156f, -90f), new Vector2(340f, 36f), Orange, MpUi.Font);
        holdText = HealthHUD.CreateText(housing.transform, "Hold E to revive", new Vector2(156f, -128f), new Vector2(340f, 30f), KeyColor, MpUi.Font);
        switchText = HealthHUD.CreateText(housing.transform, "", new Vector2(156f, -158f), new Vector2(340f, 24f), KeyColor, MpUi.Font);

        nameText.fontSize = 26f;
        nameText.overflowMode = TextOverflowModes.Ellipsis;
        nameText.richText = false;
        costText.fontSize = 28f;
        holdText.fontSize = 18f;
        switchText.fontSize = 16f;

        housing.gameObject.SetActive(false);
    }

    private static Sprite Ring()
    {
        if (ring != null) return ring;
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };
        Color32[] pixels = new Color32[size * size];
        float c = (size - 1) * 0.5f;
        float outer = c - 2f;
        float inner = outer * 0.68f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float a = 0f;
                if (d >= inner && d <= outer) a = 1f;
                else if (d < inner) a = Mathf.Clamp01((d - (inner - 1.6f)) / 1.6f);
                else a = Mathf.Clamp01(1f - (d - outer) / 1.6f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        ring = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        ring.hideFlags = HideFlags.HideAndDontSave;
        return ring;
    }

    /// <summary>
    /// A few seconds of a machine building someone: motor hum, speeding servo ticks, a rising tone,
    /// and a short chord as the hold finishes. Length matches the hold so it lands with the wheel.
    /// </summary>
    private static AudioClip RepairClip()
    {
        if (repairClip != null) return repairClip;
        const int rate = 22050;
        float seconds = Mathf.Max(0.5f, MpConfig.StationReviveHoldSeconds);
        int n = Mathf.RoundToInt(seconds * rate);
        float[] d = new float[n];
        float noise = 0f;
        System.Random rng = new System.Random(462);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float u = t / seconds;
            float white = (float)rng.NextDouble() * 2f - 1f;
            noise += 0.12f * (white - noise);

            float humHz = Mathf.Lerp(62f, 128f, u);
            float hum = Mathf.Sin(2f * Mathf.PI * humHz * t) * 0.22f;
            hum += Mathf.Sin(2f * Mathf.PI * humHz * 2f * t) * 0.07f;

            float tickRate = Mathf.Lerp(5.5f, 16f, u * u);
            float phase = t * tickRate;
            float frac = phase - Mathf.Floor(phase);
            float tick = frac < 0.045f ? (1f - frac / 0.045f) * Mathf.Sin(frac * 420f) * 0.34f : 0f;
            float whir = (frac > 0.045f && frac < 0.16f) ? noise * 2.4f : noise * 0.35f;

            float toneHz = Mathf.Lerp(190f, 640f, u * u);
            float tone = Mathf.Sin(2f * Mathf.PI * toneHz * t) * (0.04f + 0.14f * u);

            float chord = 0f;
            float tail = seconds - 0.32f;
            if (t > tail)
            {
                float e = Mathf.Clamp01((t - tail) / 0.32f);
                chord = (Mathf.Sin(2f * Mathf.PI * 220f * t)
                       + Mathf.Sin(2f * Mathf.PI * 277f * t)
                       + Mathf.Sin(2f * Mathf.PI * 330f * t)) * 0.1f * e;
            }

            float env = Mathf.Clamp01(t / 0.04f);
            d[i] = Mathf.Clamp((hum + tick + whir + tone + chord) * env, -1f, 1f);
        }

        repairClip = AudioClip.Create("ReviveManufacture", n, 1, rate, false);
        repairClip.hideFlags = HideFlags.HideAndDontSave;
        repairClip.SetData(d, 0);
        return repairClip;
    }
}
