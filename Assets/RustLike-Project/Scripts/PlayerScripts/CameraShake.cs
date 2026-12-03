// This file was written or refactored with the assistance of AI coding tools
using UnityEngine;

/// <summary>
/// Screen shake for a camera. Call CameraShake.Shake(camera, strength, seconds); it adds the
/// component on first use. Applied in LateUpdate on top of FirstPersonController's look rotation
/// (which it sets fresh every frame), so the shake never drifts the view.
/// </summary>
public class CameraShake : MonoBehaviour
{
    private float strength, duration, timeLeft;
    private Vector3 lastOffset;

    public static void Shake(Camera camera, float strength, float seconds)
    {
        if (camera == null) return;
        CameraShake shake = camera.GetComponent<CameraShake>();
        if (shake == null) shake = camera.gameObject.AddComponent<CameraShake>();
        // a stronger/longer shake replaces a weaker one already running
        shake.strength = Mathf.Max(strength, shake.timeLeft > 0f ? shake.strength : 0f);
        shake.duration = Mathf.Max(seconds, 0.01f);
        shake.timeLeft = Mathf.Max(seconds, shake.timeLeft);
    }

    private void LateUpdate()
    {
        // undo last frame's position offset
        transform.localPosition -= lastOffset;
        lastOffset = Vector3.zero;
        // Paused (time stopped): the controller isn't resetting the view, so don't add rotation.
        if (timeLeft <= 0f || Time.deltaTime <= 0f) return;

        timeLeft -= Time.deltaTime;
        float k = Mathf.Clamp01(timeLeft / duration);
        float amount = strength * k * k; // eases out
        float t = Time.time * 40f;

        // small position jitter + rotation kick (degrees)
        lastOffset = new Vector3(Mathf.PerlinNoise(t, 0.1f) - 0.5f, Mathf.PerlinNoise(0.3f, t) - 0.5f, 0f) * amount * 0.3f;
        transform.localPosition += lastOffset;
        transform.localRotation *= Quaternion.Euler(
            (Mathf.PerlinNoise(t, 5.1f) - 0.5f) * amount * 6f,
            (Mathf.PerlinNoise(7.7f, t) - 0.5f) * amount * 6f,
            (Mathf.PerlinNoise(t, 9.3f) - 0.5f) * amount * 4f);
    }
}
