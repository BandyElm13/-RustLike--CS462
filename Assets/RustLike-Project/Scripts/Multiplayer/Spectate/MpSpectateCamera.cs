// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orbit camera for spectating. The dead player's own camera is moved around the teammate
/// they are watching: mouse X circles them, mouse Y looks up and down. Runs after the
/// remote avatar has moved this frame so the view doesn't lag a frame behind.
/// </summary>
[DefaultExecutionOrder(100)]
public class MpSpectateCamera : MonoBehaviour
{
    [Tooltip("How far the camera sits from the teammate, in world units.")]
    public float distance = 4.4f;
    [Tooltip("Closest the camera may be pulled in when a wall is in the way.")]
    public float minDistance = 0.85f;
    [Tooltip("Look-at height above the avatar pivot (the pivot is the capsule centre).")]
    public float lookHeight = 0.7f;
    [Tooltip("How quickly the camera catches the teammate's position. Mouse look itself is instant.")]
    public float followSharpness = 14f;

    private Camera cam;
    private Transform self;
    private Transform target;
    private float sensitivity = 2f;
    private float yaw;
    private float pitch = 16f;
    private bool havePose;
    private Vector3 smoothPos;

    public void Attach(Camera playerCamera, float lookSensitivity, Transform player)
    {
        cam = playerCamera;
        self = player;
        sensitivity = lookSensitivity > 0f ? lookSensitivity : 2f;
        if (cam != null)
        {
            cam.enabled = true;
            AudioListener listener = cam.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = true;
            HideViewModels(cam.transform);
        }
    }

    /// <summary>Raw Mouse X / Mouse Y. Scaled here the same way FirstPersonController scales look.</summary>
    public void Look(float mouseX, float mouseY)
    {
        float scale = sensitivity * GameKeys.Sensitivity;
        yaw += mouseX * scale;
        pitch = Mathf.Clamp(pitch - mouseY * scale, -25f, 62f);
    }

    public void SetTarget(Transform avatar, bool snap)
    {
        bool changed = avatar != target;
        target = avatar;
        if (avatar == null) return;
        if (snap || changed) SnapBehind(avatar);
    }

    private void SnapBehind(Transform avatar)
    {
        Vector3 up = SafeUp(avatar);
        Vector3 behind = Planar(-avatar.forward, up);
        if (behind.sqrMagnitude < 0.0001f) behind = Planar(-avatar.right, up);
        if (behind.sqrMagnitude < 0.0001f) behind = Planar(Vector3.forward, up);
        behind.Normalize();

        Vector3 reference = Planar(Vector3.forward, up);
        if (reference.sqrMagnitude < 0.0001f) reference = Planar(Vector3.right, up);
        reference.Normalize();
        Vector3 right = Vector3.Cross(up, reference);
        yaw = Mathf.Atan2(Vector3.Dot(behind, right), Vector3.Dot(behind, reference)) * Mathf.Rad2Deg;
        pitch = 16f;
        havePose = false;
    }

    private void LateUpdate()
    {
        if (cam == null || target == null) return;
        if (ShipCinematics.IsPlaying || PauseMenu.IsPaused) return;

        Vector3 up = SafeUp(target);
        Vector3 reference = Planar(Vector3.forward, up);
        if (reference.sqrMagnitude < 0.0001f) reference = Planar(Vector3.right, up);
        reference.Normalize();
        Vector3 right = Vector3.Cross(up, reference);

        float yawRad = yaw * Mathf.Deg2Rad;
        float pitchRad = pitch * Mathf.Deg2Rad;
        Vector3 flat = reference * Mathf.Cos(yawRad) + right * Mathf.Sin(yawRad);
        Vector3 offset = (flat * Mathf.Cos(pitchRad) + up * Mathf.Sin(pitchRad)).normalized * distance;

        Vector3 look = target.position + up * lookHeight;
        Vector3 desired = look + offset;
        desired = PullIn(look, desired);

        if (!havePose)
        {
            smoothPos = desired;
            havePose = true;
        }
        else
        {
            float k = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            smoothPos = Vector3.Lerp(smoothPos, desired, k);
        }

        Vector3 forward = look - smoothPos;
        if (forward.sqrMagnitude < 0.0001f) forward = flat.sqrMagnitude > 0.0001f ? -flat : Vector3.forward;
        cam.transform.SetPositionAndRotation(smoothPos, Quaternion.LookRotation(forward, up));
    }

    // Walls pull the camera in. The dead player's own body and the avatar don't count.
    private Vector3 PullIn(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float len = delta.magnitude;
        if (len < 0.05f) return to;
        Vector3 dir = delta / len;

        int count = Physics.RaycastNonAlloc(from, dir, hits, len, ~0, QueryTriggerInteraction.Ignore);
        float best = len;
        for (int i = 0; i < count; i++)
        {
            Transform hit = hits[i].transform;
            if (hit == null) continue;
            if (self != null && (hit == self || hit.IsChildOf(self))) continue;
            if (target != null && (hit == target || hit.IsChildOf(target))) continue;
            if (hits[i].distance < best) best = hits[i].distance;
        }

        if (best >= len - 0.01f) return to;
        // Stay in front of the wall. Don't force minDistance if the wall is closer than that.
        float used = best - 0.2f;
        if (used < minDistance) used = Mathf.Min(minDistance, Mathf.Max(0.3f, best - 0.05f));
        return from + dir * used;
    }

    private static readonly RaycastHit[] hits = new RaycastHit[24];
    // What each view-model renderer was doing before spectate hid it. Revive puts those values back.
    private static readonly Dictionary<Renderer, bool> hiddenViews = new Dictionary<Renderer, bool>();

    private static void HideViewModels(Transform cameraTransform)
    {
        Renderer[] renderers = cameraTransform.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            if (!hiddenViews.ContainsKey(r)) hiddenViews[r] = r.enabled;
            r.enabled = false;
        }
    }

    /// <summary>Put view-model renderers back to the enabled state they had before spectate.</summary>
    public static void RestoreViewModels()
    {
        foreach (var kv in hiddenViews)
            if (kv.Key != null) kv.Key.enabled = kv.Value;
        hiddenViews.Clear();
    }

    private static Vector3 SafeUp(Transform t)
    {
        Vector3 up = t.up;
        return up.sqrMagnitude > 0.01f ? up.normalized : Vector3.up;
    }

    private static Vector3 Planar(Vector3 v, Vector3 up)
    {
        return v - up * Vector3.Dot(v, up);
    }
}
