// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Fully dead players stay in the mission and watch a living (or still-downed) teammate.
/// The view is a loose third-person camera. A and B cycle the crew. The label is "&lt; Name &gt;".
/// Loads the target's scene when they are somewhere else. Ends when the crew wipes or the session closes.
/// </summary>
[DefaultExecutionOrder(50)]
public class MpSpectate : MonoBehaviour
{
    public static bool IsSpectating { get; private set; }

    private static MpSpectate current;

    private Camera cam;
    private AudioListener listener;
    private Transform canvas;
    private TextMeshProUGUI label;
    private int watchId = -1;
    private Vector3 camVelocity;
    private string loadingScene;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsSpectating = false;
        current = null;
    }

    public static void Begin()
    {
        if (!MultiplayerSession.InGame) return;
        MultiplayerSession session = MultiplayerSession.Instance;
        if (session == null) return;
        if (current == null) current = session.gameObject.AddComponent<MpSpectate>();
        current.Open();
    }

    public static void End()
    {
        IsSpectating = false;
        if (current != null) current.Close();
    }

    /// <summary>Stop the local body from playing (called the moment they fully die, before the camera is up).</summary>
    public static void FreezeBody()
    {
        Transform player = ShipCinematics.FindPlayer();
        if (player == null) return;
        PlayerStats stats = player.GetComponent<PlayerStats>();
        if (stats != null) stats.isDead = true;
        if (player.gameObject.activeSelf) player.gameObject.SetActive(false);
    }

    private void Open()
    {
        IsSpectating = true;
        FreezeBody();
        EnsureCamera();
        EnsureLabel();
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Close()
    {
        IsSpectating = false;
        watchId = -1;
        loadingScene = null;
        if (cam != null) Destroy(cam.gameObject);
        cam = null;
        listener = null;
        if (canvas != null) Destroy(canvas.gameObject);
        canvas = null;
        label = null;
    }

    private void OnDestroy()
    {
        if (current == this)
        {
            current = null;
            IsSpectating = false;
        }
    }

    private void Update()
    {
        if (!IsSpectating) return;
        if (!MultiplayerSession.InGame) { End(); return; }

        if (Input.GetKeyDown(KeyCode.A)) Cycle(-1);
        if (Input.GetKeyDown(KeyCode.B)) Cycle(1);

        MpPlayer target = CurrentTarget();
        if (label != null)
        {
            if (target == null)
            {
                label.text = "<  ...  >";
                label.color = HoloPanel.Bright;
            }
            else
            {
                label.text = "<  " + target.Name + "  >";
                label.color = target.Color;
            }
        }

        if (target != null) FollowScene(target);
        // A scene reload spawns a fresh body. Keep it from taking over.
        FreezeBody();
        ClaimEars();
    }

    private void LateUpdate()
    {
        if (!IsSpectating || cam == null) return;
        MpRemoteAvatar avatar = FindAvatar(watchId);
        if (avatar == null) return;

        Vector3 up = avatar.transform.up;
        Vector3 back = Vector3.ProjectOnPlane(-avatar.transform.forward, up);
        if (back.sqrMagnitude < 0.04f) back = Vector3.ProjectOnPlane(avatar.transform.right, up);
        if (back.sqrMagnitude < 0.04f) back = Vector3.forward;
        back.Normalize();

        Vector3 focus = avatar.Position + up * 1.35f;
        Vector3 want = focus + back * 3.4f + up * 1.15f;
        cam.transform.position = Vector3.SmoothDamp(cam.transform.position, want, ref camVelocity, 0.18f);
        Vector3 look = focus - cam.transform.position;
        if (look.sqrMagnitude > 0.001f)
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(look, up), 1f - Mathf.Exp(-10f * Time.deltaTime));
    }

    private void Cycle(int dir)
    {
        List<MpPlayer> crew = Watchable();
        if (crew.Count == 0) { watchId = -1; return; }
        int index = crew.FindIndex(p => p.Id == watchId);
        if (index < 0) index = dir > 0 ? -1 : 0;
        index = (index + dir) % crew.Count;
        if (index < 0) index += crew.Count;
        watchId = crew[index].Id;
        camVelocity = Vector3.zero;
    }

    private MpPlayer CurrentTarget()
    {
        List<MpPlayer> crew = Watchable();
        if (crew.Count == 0) { watchId = -1; return null; }
        foreach (MpPlayer p in crew) if (p.Id == watchId) return p;
        watchId = crew[0].Id;
        return crew[0];
    }

    private static List<MpPlayer> Watchable()
    {
        var crew = new List<MpPlayer>();
        foreach (MpPlayer p in MultiplayerSession.Players)
        {
            if (p == null || p.Id == MultiplayerSession.LocalId || !p.HasState) continue;
            if (p.Dead && !p.Downed) continue; // fully dead: nothing to watch
            if (string.IsNullOrEmpty(p.Scene)) continue;
            crew.Add(p);
        }
        crew.Sort((a, b) =>
        {
            int down = (a.Downed ? 1 : 0).CompareTo(b.Downed ? 1 : 0); // someone still up, then anyone bleeding out
            return down != 0 ? down : a.Slot.CompareTo(b.Slot);
        });
        return crew;
    }

    private void FollowScene(MpPlayer target)
    {
        string scene = target.Scene;
        if (string.IsNullOrEmpty(scene) || scene == loadingScene) return;
        if (scene == SceneManager.GetActiveScene().name) return;
        if (scene == MpConfig.DeathScene || scene == MpConfig.MainMenuScene) return;
        if (!Application.CanStreamedLevelBeLoaded(scene)) return;
        loadingScene = scene;
        SceneManager.LoadScene(scene);
    }

    private static MpRemoteAvatar FindAvatar(int id)
    {
        if (id < 0 || MpGameScene.Instance == null) return null;
        MpGameScene.Instance.Avatars.TryGetValue(id, out MpRemoteAvatar avatar);
        return avatar;
    }

    private void EnsureCamera()
    {
        if (cam != null) return;
        GameObject go = new GameObject("Spectate Camera");
        go.transform.SetParent(transform, false);
        cam = go.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 800f;
        listener = go.AddComponent<AudioListener>();
        go.tag = "MainCamera";
    }

    private void ClaimEars()
    {
        if (cam == null) return;
        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsSortMode.None);
        foreach (Camera c in cameras)
        {
            if (c == null || c == cam) continue;
            c.enabled = false;
            AudioListener other = c.GetComponent<AudioListener>();
            if (other != null && other.enabled) other.enabled = false;
        }
        cam.enabled = true;
        if (listener != null && !listener.enabled) listener.enabled = true;
    }

    private void EnsureLabel()
    {
        if (canvas != null) return;
        canvas = HoloPanel.CreateCanvas(transform, "MP_Spectate", 80);
        label = HoloPanel.NewText(canvas, "Who", "<  ...  >", 54f, HoloPanel.Bright, MpUi.Font);
        HoloPanel.Center(label.rectTransform, new Vector2(0f, -40f), new Vector2(1100f, 80f));
        label.fontStyle = FontStyles.Bold;

        TextMeshProUGUI hint = HoloPanel.NewText(canvas, "Keys", "A                         B", 22f, new Color(1f, 0.82f, 0.5f, 0.55f), MpUi.Font);
        HoloPanel.Center(hint.rectTransform, new Vector2(0f, -92f), new Vector2(1100f, 36f));
    }
}
