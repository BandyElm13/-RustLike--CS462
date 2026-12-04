// This file was written or refactored with the assistance of AI coding tools
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class PressQuit : MonoBehaviour
{
    [SerializeField] private AudioClip clickSound;
    [SerializeField] private AudioSource audioSource;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
        button.onClick.AddListener(OnClick);

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();
    }

    private GameObject confirm; // "ARE YOU SURE?" pop-up, built on first use (same look as the Join/Host menus)

    private void OnClick()
    {
        if (confirm == null)
        {
            Transform canvas = HoloPanel.CreateCanvas(null, "Quit_Confirm", 600);
            canvas.gameObject.AddComponent<GraphicRaycaster>(); // CreateCanvas has none; without it clicks go through
            confirm = canvas.gameObject;
            MpUi.Blocker(canvas);
            Transform c = MpUi.Panel(canvas, "QuitPanel", Vector2.zero, new Vector2(560f, 280f)).Content;
            MpUi.Text(c, "ARE YOU SURE?", 46f, HoloPanel.Orange, new Vector2(0f, 55f), new Vector2(500f, 60f));
            MpUi.Button(c, "Yes", new Vector2(-120f, -55f), new Vector2(200f, 60f), () => { confirm.SetActive(false); StartCoroutine(PlayThenQuit()); });
            MpUi.Button(c, "No", new Vector2(120f, -55f), new Vector2(200f, 60f), () => confirm.SetActive(false));
        }
        confirm.SetActive(true);
    }

    private void Update()
    {
        if (confirm != null && confirm.activeSelf && Input.GetKeyDown(KeyCode.Escape)) confirm.SetActive(false);
    }

    private void OnDestroy()
    {
        if (confirm != null) Destroy(confirm);
    }

    private IEnumerator PlayThenQuit()
    {
        // Block repeat clicks while the sound plays
        button.interactable = false;

        if (clickSound != null && audioSource != null)
        {
            audioSource.PlayOneShot(clickSound, GameAudioSettings.Sfx);
            // Quitting would cut the sound off, so wait for it to finish
            yield return new WaitForSecondsRealtime(clickSound.length);
        }

#if UNITY_EDITOR
        // Application.Quit is ignored in the editor, so stop play mode instead
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
