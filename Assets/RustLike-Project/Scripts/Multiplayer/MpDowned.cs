// This file was written or refactored with the assistance of AI coding tools
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Multiplayer "downed" state for the LOCAL player. PlayerStats calls MpDowned.TryGoDown when health hits 0:
///   - Solo, or no living teammate left in the session: returns false and the normal death screen runs (unchanged).
///   - Otherwise the player falls over (camera drops to the floor and tips sideways, movement and gun off),
///     everyone gets a ping, and a living teammate can HOLD T next to them to revive them.
///   - Revived: back up with Revive Health % of max health and 2 s of invulnerability.
///   - Bleed-out timer still running: you stay down and cannot spectate.
///   - Timer expires and a teammate is still up: you spectate them (MpSpectate) instead of the death screen.
///   - Timer expires with nobody left up, or EVERY player is down: the normal death screen runs.
/// PlayerStats.isDead stays true while downed, so enemies stop attacking and the hotbar/regen stop.
/// </summary>
public class MpDowned : MonoBehaviour
{
    public static bool IsDown => current != null && current.down;
    public static float BleedOutLeft => current != null ? current.bleedLeft : 0f;

    /// <summary>Camera pose from before this player fell over, so a station revive can put their eyes back.</summary>
    public bool TryCameraRest(out Vector3 localPos, out Quaternion localRot)
    {
        localPos = camPos;
        localRot = camRot;
        return cam != null;
    }

    private static MpDowned current;

    private PlayerStats stats;
    private Action finishDeath;
    private bool down;
    private float bleedLeft;
    private float downTime;

    private FirstPersonController controller;
    private Behaviour shooting;
    private Transform cam;
    private Vector3 camPos;
    private Quaternion camRot;
    private Rigidbody body;

    private Transform overlay;
    private TextMeshProUGUI overlayText;

    /// <summary>
    /// Called by PlayerStats.PlayerDeath (multiplayer hook). Returns true if the player went DOWN instead of dying
    /// (then PlayerStats must not load the death scene). finishDeath = the normal death (death scene).
    /// </summary>
    public static bool TryGoDown(PlayerStats stats, Action finishDeath)
    {
        if (stats == null || !MultiplayerSession.InGame) return false;

        // Someone must still be able to help: another connected player who isn't down or dead.
        bool teammateAlive = false;
        foreach (MpPlayer p in MultiplayerSession.Players)
            if (p.Id != MultiplayerSession.LocalId && p.HasState && p.Alive) { teammateAlive = true; break; }
        if (!teammateAlive) return false;

        MpDowned d = stats.GetComponent<MpDowned>();
        if (d == null) d = stats.gameObject.AddComponent<MpDowned>();
        d.Begin(stats, finishDeath);
        return true;
    }

    private void Begin(PlayerStats s, Action finish)
    {
        stats = s;
        finishDeath = finish;
        down = true;
        current = this;
        downTime = Time.time;
        bleedLeft = MpConfig.BleedOutSeconds;
        PlayerStats.currentPlayerHealth = 0;

        controller = GetComponent<FirstPersonController>();
        shooting = GetComponent<PlayerShooting>();
        body = GetComponent<Rigidbody>();
        if (controller != null) { controller.enabled = false; cam = controller.CameraTransform; }
        if (shooting != null) shooting.enabled = false;
        if (body != null && !body.isKinematic) body.linearVelocity = Vector3.zero;
        if (cam != null) { camPos = cam.localPosition; camRot = cam.localRotation; }

        BuildOverlay();

        MultiplayerSession.ReviveReceived += OnRevive;
        MultiplayerSession.AllDownReceived += OnAllDown;
        MultiplayerSession.SessionEnded += OnSessionEnded;
        MpToast.Show("YOU ARE DOWN - your team has been pinged", MpUi.Red, 4f, MultiplayerSession.Local?.Color, true);
    }

    private void Update()
    {
        if (!down) return;

        // fall-over view: eyes drop toward the floor and the head tips onto its side
        if (cam != null)
        {
            float k = Mathf.Clamp01((Time.time - downTime) / 0.6f);
            k = 1f - Mathf.Pow(1f - k, 3f);
            cam.localPosition = Vector3.Lerp(camPos, camPos + Vector3.down * 1.35f, k);
            cam.localRotation = Quaternion.Slerp(camRot, Quaternion.Euler(-10f, 0f, 75f), k);
        }
        // Something else (pause menu, a cinematic...) may switch these back on: keep them off while down.
        if (controller != null && controller.enabled) controller.enabled = false;
        if (shooting != null && shooting.enabled) shooting.enabled = false;

        if (MpConfig.BleedOutSeconds > 0f)
        {
            bleedLeft -= Time.deltaTime;
            if (bleedLeft <= 0f) { Finish(); return; }
        }

        if (overlayText != null)
            overlayText.text = "<size=140%>YOU ARE DOWN</size>\nA teammate can revive you: they hold <color=#FFD180>" + MpConfig.ReviveKey + "</color> next to you" +
                               (MpConfig.BleedOutSeconds > 0f ? "\n<color=#FF6050>Bleeding out in " + Mathf.CeilToInt(bleedLeft) + "s</color>" : "");
    }

    // In the physics step (where movement happens): keep falling with gravity, but no sliding or walking.
    private void FixedUpdate()
    {
        if (!down || body == null || body.isKinematic) return;
        Vector3 up = transform.up;
        body.linearVelocity = up * Mathf.Min(0f, Vector3.Dot(body.linearVelocity, up));
    }

    private void OnRevive(int reviverId)
    {
        if (!down) return;
        down = false;
        Unhook();

        stats.isDead = false;
        int hp = Mathf.Max(1, Mathf.RoundToInt(PlayerStats.maxPlayerHealth * MpConfig.ReviveHealthPercent / 100f));
        PlayerStats.currentPlayerHealth = Mathf.Min(PlayerStats.maxPlayerHealth, hp);
        if (cam != null) { cam.localPosition = camPos; cam.localRotation = camRot; }
        if (controller != null) controller.enabled = true;
        if (shooting != null) shooting.enabled = true;
        ShipCinematics.GrantInvulnerability(2f);
        if (overlay != null) Destroy(overlay.gameObject);

        MpPlayer by = MultiplayerSession.Find(reviverId);
        MpToast.Show("Revived by " + (by != null ? by.RichName : "a teammate"), HoloPanel.Bright, 3f, by?.Color);
        if (current == this) current = null;
    }

    private void OnAllDown()
    {
        if (!down) return;
        MpToast.Show("EVERYONE IS DOWN", MpUi.Red, 3f);
        Finish();
    }

    private void OnSessionEnded(string reason)
    {
        if (down) Finish(); // nobody left to revive you
    }

    // Bleed-out is over (or the session ended / everyone is down). Spectate only once fully dead,
    // and only while someone is still up. This never runs during the timer, so you can't spectate yet.
    private void Finish()
    {
        if (!down) return;
        down = false;
        Unhook();
        if (current == this) current = null;
        if (overlay != null) Destroy(overlay.gameObject);

        if (MpSpectate.TryBegin(stats)) return;

        finishDeath?.Invoke();
    }

    private void Unhook()
    {
        MultiplayerSession.ReviveReceived -= OnRevive;
        MultiplayerSession.AllDownReceived -= OnAllDown;
        MultiplayerSession.SessionEnded -= OnSessionEnded;
    }

    private void OnDestroy()
    {
        Unhook();
        if (current == this) current = null;
    }

    private void BuildOverlay()
    {
        overlay = HoloPanel.CreateCanvas(transform, "MP_Downed_Canvas", 90);
        Image red = HoloPanel.NewImage("Tint", overlay, new Color(0.5f, 0f, 0f, 0.28f), null);
        HoloPanel.Stretch(red.rectTransform, 0f);
        HoloPanel panel = HoloPanel.Create(overlay, "DownedPanel", new Vector2(760f, 150f));
        panel.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -220f);
        overlayText = HoloPanel.NewText(panel.Content, "Text", "", 30f, HoloPanel.Bright, MpUi.Font);
        HoloPanel.Stretch(overlayText.rectTransform, 8f);
        overlayText.textWrappingMode = TextWrappingModes.Normal;
    }
}
