using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// TEMPORARY: logs the state of the first-person hands to the Console when a scene starts and again
/// one second later, to find out why they disappear. Runs by itself (nothing to add to a scene).
/// Delete this file once the problem is fixed.
/// </summary>
public class HandsDiagnostics : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        var go = new GameObject("[HandsDiagnostics]");
        DontDestroyOnLoad(go);
        go.AddComponent<HandsDiagnostics>();
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
    private void Start() => StartCoroutine(Run());
    private void OnSceneLoaded(Scene s, LoadSceneMode m) => StartCoroutine(Run());

    private IEnumerator Run()
    {
        yield return null;                    // after Awake/Start of everything in the scene
        Report("frame 1");
        yield return new WaitForSeconds(1f);  // after the Animator has been running a while
        Report("after 1s");
    }

    private static void Report(string when)
    {
        var sb = new StringBuilder($"[HandsDiagnostics] {when}, scene '{SceneManager.GetActiveScene().name}'\n");
        FirstPersonHand[] hands = FindObjectsByType<FirstPersonHand>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (hands.Length == 0)
            sb.AppendLine("  NO FirstPersonHand in this scene. If the Player was spawned from Player.prefab, the prefab doesn't contain the hands.");

        foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            sb.AppendLine($"  Camera '{c.name}': enabled={c.isActiveAndEnabled}, cullingMask={c.cullingMask}, near={c.nearClipPlane}, far={c.farClipPlane}, fov={c.fieldOfView:F1}");

        foreach (FirstPersonHand hand in hands)
        {
            Transform t = hand.transform;
            Animator anim = hand.GetComponent<Animator>();
            Renderer[] rends = hand.GetComponentsInChildren<Renderer>(true);
            int on = 0, shown = 0;
            Bounds b = default; bool hasBounds = false;
            foreach (Renderer r in rends)
            {
                if (r.enabled && r.gameObject.activeInHierarchy) on++;
                if (r.isVisible) shown++;
                if (!hasBounds) { b = r.bounds; hasBounds = true; } else b.Encapsulate(r.bounds);
            }
            Transform armature = t.Find("Armature");

            sb.AppendLine($"  Hand '{t.name}' ({hand.HandSide}): active={hand.gameObject.activeInHierarchy}, layer={LayerMask.LayerToName(hand.gameObject.layer)}");
            sb.AppendLine($"    parent='{(t.parent ? t.parent.name : "none")}', localPos={t.localPosition}, lossyScale={t.lossyScale}");
            if (armature != null)
                sb.AppendLine($"    Armature localPos={armature.localPosition}, localScale={armature.localScale}, localEuler={armature.localEulerAngles}");
            sb.AppendLine($"    renderers: {on}/{rends.Length} enabled, {shown} seen by a camera this frame");
            if (hasBounds) sb.AppendLine($"    world bounds center={b.center}, size={b.size}");

            Camera cam = Camera.main;
            if (cam != null && hasBounds)
            {
                Vector3 local = cam.transform.InverseTransformPoint(b.center);
                sb.AppendLine($"    bounds center relative to main camera (x right, y up, z forward) = {local}");
            }

            if (anim != null)
            {
                string state = "n/a";
                if (anim.runtimeAnimatorController != null && anim.isActiveAndEnabled)
                {
                    AnimatorStateInfo si = anim.GetCurrentAnimatorStateInfo(0);
                    foreach (string n in new[] { "Gun_Idle", "Gun_Run", "Gun_Shoot", "Gun_Grab", "Gun_Insert", "Def_Idle", "Def_Run", "Def_Receive" })
                        if (si.IsName(n)) state = n;
                }
                sb.AppendLine($"    Animator: enabled={anim.isActiveAndEnabled}, controller={(anim.runtimeAnimatorController ? anim.runtimeAnimatorController.name : "NONE")}, avatar={(anim.avatar ? anim.avatar.name : "none")}, state={state}");
            }
        }
        Debug.Log(sb.ToString());
    }
}
