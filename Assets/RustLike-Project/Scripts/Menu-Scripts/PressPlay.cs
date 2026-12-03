// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class PressPlay : MonoBehaviour
{
    // Must match a scene name added to File > Build Profiles (Scene List)
    [SerializeField] private string sceneToLoad = "Hub";
    [SerializeField] private AudioClip clickSound;
    [SerializeField] public AudioSource audioSource;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
        button.onClick.AddListener(OnClick);

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();
    }

    private void OnClick()
    {
        StartCoroutine(PlayThenLoad());
    }

    private IEnumerator PlayThenLoad()
    {
        // A scene that isn't in File > Build Profiles > Scene List (or a typo) can't load: say so instead of hanging.
        if (!Application.CanStreamedLevelBeLoaded(sceneToLoad))
        {
            Debug.LogError($"PressPlay: scene '{sceneToLoad}' can't be loaded. Check the name matches the scene file exactly " +
                           "and that it is in File > Build Profiles > Scene List.", this);
            yield break;
        }

        // Block repeat clicks while the sound plays
        button.interactable = false;

        if (clickSound != null && audioSource != null)
        {
            audioSource.PlayOneShot(clickSound, GameAudioSettings.Sfx);
            // Loading the scene would cut the sound off, so wait for it to finish
            yield return new WaitForSecondsRealtime(clickSound.length);
        }

        // New run: Time Alive and score from the previous run are cleared here.
        RunTimer.ResetRun();
        EnemyStats.currentScore = 0;
        ShipState.ResetRun(); // new run: ship back at its home planet with a full tank (HubScripts)
        ProceduralDungeons.DungeonRunState.ResetRun(); //Generate a new dungeon for the new run
        PowerupInventory.ResetRun(); // new run: empty hotbar (it carries over between scenes otherwise)
        WaveManager.ResetRun(); // new run: start again from wave 1
        SceneManager.LoadScene(sceneToLoad);
    }


}
