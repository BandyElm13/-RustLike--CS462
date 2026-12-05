using UnityEngine;

/// <summary>
/// Trigger on the sword enemy, enabled only during the swing's active frames.
/// The sword script decides whether the contact actually counts.
/// </summary>
public class SwordHitbox : MonoBehaviour
{
    [HideInInspector] public SwordEnemyStats owner;

    private void OnTriggerEnter(Collider other)
    {
        if (owner != null) owner.NotifySwordContact(other);
    }
}
