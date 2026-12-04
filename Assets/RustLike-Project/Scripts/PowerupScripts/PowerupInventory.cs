// This file was written or refactored with the assistance of AI coding tools
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Player powerup pickup + hotbar (on the Player). No powerup effects yet: listen to PowerupUsed for those.
///  - Near a powerup (within Grab Range): "E to Grab X". E (Interact) plays Grank's grab animation, removes the
///    powerup from the world and puts it in the first free hotbar slot.
///  - The hotbar (10 slots, keys 1-0) slides up from the bottom once you hold anything.
///  - Pressing a slot's key selects it (again to deselect), or scroll the mouse wheel to step through the slots
///    (wraps around). If it holds a powerup: "F to Use X". F plays the insert
///    animation, empties the slot and equips it. Only Max Equipped (3) can be equipped at once;
///    call Unequip(type) when a powerup ends to free its spot (and its USB on the arm).
/// G only works near a powerup and F only with a selected, filled slot. Both wait while the hands are
/// busy, the game is paused, or the player is dead. UI is drawn in the style of Bandy's pause menu.
///
/// The hotbar's contents are static, like the score and run time: every scene builds a new Player
/// (planet, dungeon, hub), and they all share the same 10 slots, so picked-up powerups come with you
/// into the dungeon and back. PressPlay calls ResetRun() for a new run; GameSaveSystem saves/loads them.
/// </summary>
public class PowerupInventory : MonoBehaviour
{
    public const int SlotCount = 10;

    [Header("Controls")]
    [Tooltip("How close (world units) the player must be to a powerup to grab it.")]
    [SerializeField] private float grabRange = 3f;
    [Tooltip("Mouse scroll wheel steps through the hotbar slots (wraps around). Number keys still work.")]
    [SerializeField] private bool scrollSelectsSlot = true;
    [Tooltip("Flip the scroll direction (off: scroll down = next slot to the right).")]
    [SerializeField] private bool invertScroll = false;
    [Tooltip("How many used powerups can be equipped (inserted into the arm) at once. Call Unequip to free a spot.")]
    [SerializeField] private int maxEquipped = 3;
    [Tooltip("Insert animation speed for Ammo (1 = normal), so a reload in a fight is quick.")]
    [SerializeField] private float ammoInsertSpeed = 2f;

    [Header("Dropping (Drop key, default Q)")]
    [Tooltip("One prefab per powerup type (Prefabs/Powerups). Used for dropped powerups and multiplayer copies.")]
    [SerializeField] private GameObject[] powerupPrefabs;
    [Tooltip("Forward speed of a dropped powerup.")]
    [SerializeField] private float dropSpeed = 4f;
    [Tooltip("Upward speed of a dropped powerup (the little pop before it falls).")]
    [SerializeField] private float dropUpSpeed = 3f;

    [Header("Look")]
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private AudioClip selectSound;
    [SerializeField] private AudioClip grabSound;
    [SerializeField] private AudioClip useSound;
    [SerializeField, Range(0f, 1f)] private float soundVolume = 0.7f;

    /// <summary>Raised when a powerup is used (F). Powerup effects will hook in here.</summary>
    public static event Action<PowerupType> PowerupUsed;
    /// <summary>Raised when a powerup is picked up (G).</summary>
    public static event Action<PowerupType> PowerupGrabbed;

    // Static so the hotbar carries over between scenes (each scene has its own Player).
    private static readonly PowerupType?[] slots = new PowerupType?[SlotCount];

    /// <summary>New run: empty hotbar. Called by PressPlay (and automatically when Play is pressed in the editor).</summary>
    public static void ResetRun()
    {
        for (int i = 0; i < SlotCount; i++) slots[i] = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => ResetRun();

    /// <summary>Hotbar for a save file: one entry per slot, the PowerupType number or -1 for empty.</summary>
    public static System.Collections.Generic.List<int> SaveSlots()
    {
        var list = new System.Collections.Generic.List<int>(SlotCount);
        for (int i = 0; i < SlotCount; i++) list.Add(slots[i].HasValue ? (int)slots[i].Value : -1);
        return list;
    }

    /// <summary>Put a saved hotbar back (see SaveSlots). Unknown numbers are skipped.</summary>
    public static void LoadSlots(System.Collections.Generic.List<int> saved)
    {
        ResetRun();
        if (saved == null) return;
        for (int i = 0; i < SlotCount && i < saved.Count; i++)
            if (saved[i] >= 0 && System.Enum.IsDefined(typeof(PowerupType), saved[i]))
                slots[i] = (PowerupType)saved[i];

        // If a Player already exists (loading into the same scene), redraw its hotbar.
        foreach (PowerupInventory inv in FindObjectsByType<PowerupInventory>())
            if (inv.hotbar != null) inv.RefreshSlots();
    }
    private int selected = -1;
    private readonly System.Collections.Generic.List<PowerupType> equipped =
        new System.Collections.Generic.List<PowerupType>();

    /// <summary>Powerups currently equipped (used and still active), oldest first.</summary>
    public System.Collections.Generic.IReadOnlyList<PowerupType> Equipped => equipped;
    public int MaxEquipped => maxEquipped;
    public bool EquipFull => equipped.Count >= maxEquipped;

    /// <summary>
    /// Free an equipped spot (call when a powerup's effect ends). Removes one of that type and hides
    /// one USB from the arm. Returns false if none of that type is equipped.
    /// </summary>
    public bool Unequip(PowerupType type)
    {
        if (!equipped.Remove(type)) return false;
        if (hands != null) hands.PopStack();
        RefreshEquipped();
        return true;
    }

    private FirstPersonHands hands;
    private PlayerStats stats;
    private PlayerShooting shooting;
    private AudioSource audioSource;

    // UI
    private GameObject grabPrompt, usePrompt;
    private TextMeshProUGUI grabText, useText;
    private RectTransform hotbar;
    private HoloPanel grabPanel, usePanel;
    private readonly Image[] slotFrames = new Image[SlotCount];
    private readonly Image[] slotIcons = new Image[SlotCount];
    private readonly TextMeshProUGUI[] slotNames = new TextMeshProUGUI[SlotCount];
    private TextMeshProUGUI equippedText;
    private float hotbarShown;
    private string lastGrabText, lastUseText;

    private const float HotbarY = -470f, HotbarHiddenY = -640f;

    private static readonly KeyCode[] SlotKeys =
    {
        KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5,
        KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9, KeyCode.Alpha0
    };

    public PowerupType? GetSlot(int index) => slots[index];

    /// <summary>Font used by the powerup UI (ActivePowerupsPanel reuses it).</summary>
    public TMP_FontAsset Font => font;

    // ------------------------------------------------------------------ dropping

    private static GameObject[] prefabs; // shared so MpPowerupSync can make teammates' powerups

    /// <summary>The world prefab for a powerup type (null if the Player has none set).</summary>
    public static GameObject PrefabOf(PowerupType type)
    {
        if (prefabs != null)
            foreach (GameObject p in prefabs)
                if (p != null && p.TryGetComponent(out Powerup pu) && pu.Type == type) return p;
        return null;
    }

    /// <summary>Gives a world powerup a small collider + gravity (planet or flat) so it falls and lands upright.</summary>
    public static Collider MakeFall(GameObject powerup, Vector3 velocity)
    {
        powerup.layer = 2; // Ignore Raycast: shots and ground checks pass through it
        SphereCollider c = powerup.AddComponent<SphereCollider>();
        c.center = new Vector3(0f, 0.3f, 0f);
        c.radius = 0.3f;
        GravityBody g = powerup.AddComponent<GravityBody>(); // also adds the Rigidbody
        g.Body.interpolation = RigidbodyInterpolation.Interpolate;
        g.Body.linearVelocity = velocity;
        return c;
    }

    private bool Drop(PowerupType type)
    {
        GameObject prefab = PrefabOf(type);
        if (prefab == null) return false;

        GravityBody body = GetComponent<GravityBody>();
        Vector3 up = body != null ? body.UpDirection : Vector3.up;
        FirstPersonController fpc = GetComponent<FirstPersonController>();
        Transform view = fpc != null && fpc.Camera != null ? fpc.Camera.transform : transform;
        Vector3 forward = Vector3.ProjectOnPlane(view.forward, up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(transform.forward, up).normalized;

        GameObject g = Instantiate(prefab, transform.position + up * 0.5f + forward, Quaternion.LookRotation(forward, up));
        Vector3 velocity = forward * dropSpeed + up * dropUpSpeed;
        Collider c = MakeFall(g, velocity);
        foreach (Collider own in GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(c, own);
        MpPowerupSync.Spawned(g.GetComponent<Powerup>(), velocity);
        return true;
    }

    private void Start()
    {
        if (powerupPrefabs != null && powerupPrefabs.Length > 0) prefabs = powerupPrefabs;
        hands = GetComponent<FirstPersonHands>();
        stats = GetComponent<PlayerStats>();
        shooting = GetComponent<PlayerShooting>();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        BuildUI();
        RefreshSlots();
        RefreshEquipped();
    }

    private void Update()
    {
        bool blocked = PauseMenu.IsPaused || (stats != null && stats.isDead);
        bool handsBusy = hands != null && hands.IsBusy;

        // --- select a slot (1-0)
        if (!blocked)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (!Input.GetKeyDown(SlotKeys[i])) continue;

                selected = selected == i ? -1 : i;
                Play(selectSound);
                RefreshSlots();
            }

            // --- mouse wheel: next / previous slot, wrapping around (only while the hotbar is showing)
            float wheel = scrollSelectsSlot ? Input.GetAxis("Mouse ScrollWheel") : 0f;
            if (Mathf.Abs(wheel) > 0.001f && HasAny())
            {
                int step = wheel < 0f ? 1 : -1;      // scroll down = next slot (to the right)
                if (invertScroll) step = -step;

                if (selected < 0) selected = step > 0 ? 0 : SlotCount - 1;
                else selected = (selected + step + SlotCount) % SlotCount;

                Play(selectSound);
                RefreshSlots();
            }
        }

        // --- grab
        Powerup nearest = blocked ? null : NearestPowerup();
        int freeSlot = FirstFreeSlot();

        if (nearest != null && !handsBusy && GameKeys.Down(GameAction.Interact) && freeSlot >= 0)
        {
            if (hands == null || hands.PlayGrab())
            {
                PowerupType type = nearest.Type;
                slots[freeSlot] = type;
                MpPowerupSync.Taken(nearest); // gone for teammates too
                Destroy(nearest.gameObject);
                Play(grabSound);
                RefreshSlots();
                PowerupGrabbed?.Invoke(type);
                nearest = null;
            }
        }

        // --- use
        PowerupType? held = selected >= 0 ? slots[selected] : null;

        // Same type already in the arm (and it lasts): stacks onto it, using no new spot or arm USB.
        bool stacks = held.HasValue && held.Value != PowerupType.Health && held.Value != PowerupType.Ammo && equipped.Contains(held.Value);

        if (!blocked && held.HasValue && !handsBusy && (!EquipFull || stacks) && GameKeys.Down(GameAction.Use))
        {
            if (hands == null || hands.PlayUse(held.Value == PowerupType.Ammo ? ammoInsertSpeed : 1f, !stacks))
            {
                slots[selected] = null;
                if (!stacks) equipped.Add(held.Value);
                Play(useSound);
                RefreshSlots();
                RefreshEquipped();
                PowerupUsed?.Invoke(held.Value);
                held = null;
            }
        }

        // --- drop: the selected powerup pops out in front of the player and falls (Minecraft style)
        if (!blocked && held.HasValue && !handsBusy && GameKeys.Down(GameAction.Drop) && Drop(held.Value))
        {
            slots[selected] = null;
            Play(selectSound);
            RefreshSlots();
            held = null;
        }

        // --- prompts
        string grab = null;

        if (nearest != null)
            grab = freeSlot >= 0
                ? Key(GameAction.Interact) + " to Grab " + Named(nearest.Type)
                : "Hotbar full";

        SetPrompt(grabPrompt, grabPanel, grabText, grab, ref lastGrabText);
        // Another prompt in the same spot (dungeon exit, return-to-ship countdown): sit one row lower.
        if (grab != null)
            grabPanel.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, ShipCinematics.PromptShowing ? -225f : -150f);

        bool hotbarVisible = !blocked && HasAny();
        string use = null;

        if (hotbarVisible && held.HasValue)
            use = EquipFull && !stacks
                ?"Equipped full (" + equipped.Count + "/" + maxEquipped + ")"
                : Key(GameAction.Use) + " to Use " + Named(held.Value);

        SetPrompt(usePrompt, usePanel, useText, use, ref lastUseText);

        // --- hotbar slide
        hotbarShown = Mathf.MoveTowards(
            hotbarShown,
            hotbarVisible ? 1f : 0f,
            Time.unscaledDeltaTime * 4f
        );

        float k = 1f - Mathf.Pow(1f - hotbarShown, 3f);
        hotbar.anchoredPosition = new Vector2(
            0f,
            Mathf.Lerp(HotbarHiddenY, HotbarY, k)
        );

        hotbar.gameObject.SetActive(hotbarShown > 0f);
    }

    // ------------------------------------------------------------------
    // Inventory

    private Powerup NearestPowerup()
    {
        Powerup best = null;
        float bestDist = grabRange * grabRange;

        foreach (Powerup p in Powerup.All)
        {
            if (p == null) continue;

            float d = (p.transform.position - transform.position).sqrMagnitude;

            if (d <= bestDist)
            {
                bestDist = d;
                best = p;
            }
        }

        return best;
    }

    private int FirstFreeSlot()
    {
        for (int i = 0; i < SlotCount; i++)
            if (!slots[i].HasValue) return i;

        return -1;
    }

    private bool HasAny()
    {
        for (int i = 0; i < SlotCount; i++)
            if (slots[i].HasValue) return true;

        return false;
    }

    private void Play(AudioClip clip)
    {
        if (clip != null)
            audioSource.PlayOneShot(clip, soundVolume * GameAudioSettings.Sfx);
    }

    private static string Key(GameAction action) =>
        "<color=#FFD180>" + GameKeys.KeyName(action) + "</color>";

    private static string Named(PowerupType type) =>
        "<color=#" + ColorUtility.ToHtmlStringRGB(Powerup.ColorOf(type)) +
        ">" + Powerup.DisplayName(type) + "</color>";

    // ------------------------------------------------------------------
    // UI

    private static void SetPrompt(
        GameObject prompt,
        HoloPanel panel,
        TMP_Text text,
        string message,
        ref string last)
    {
        bool show = !string.IsNullOrEmpty(message);

        if (prompt.activeSelf != show)
            prompt.SetActive(show);

        if (show && message != last)
        {
            text.text = message;
            panel.Glitch();
        }

        last = show ? message : null;
    }

    private void RefreshSlots()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            bool isSelected = i == selected;

            slotFrames[i].color = isSelected ? HoloPanel.Bright : HoloPanel.DimOrange;
            slotFrames[i].rectTransform.localScale = Vector3.one * (isSelected ? 1.08f : 1f);

            PowerupType? item = slots[i];

            slotIcons[i].enabled = item.HasValue;
            slotNames[i].text = item.HasValue ? Powerup.DisplayName(item.Value) : "";

            if (item.HasValue)
                slotIcons[i].color = Powerup.ColorOf(item.Value);
        }

        if (shooting != null)
        {
            PowerupType? selectedItem = selected >= 0 ? slots[selected] : null;

            shooting.SetLaserColor(
                selectedItem.HasValue
                    ? Powerup.ColorOf(selectedItem.Value)
                    : (Color?)null
            );
        }
    }

    private void RefreshEquipped()
    {
        if (equippedText == null) return;

        equippedText.text = "EQUIPPED " + equipped.Count + "/" + maxEquipped;
        equippedText.color = EquipFull ? HoloPanel.Bright : HoloPanel.Orange;
    }

    private void BuildUI()
    {
        Transform root = HoloPanel.CreateCanvas(transform, "PowerupUI_Canvas", 50);

        // "E to Grab X": just below the crosshair
        grabPanel = HoloPanel.Create(root, "GrabPrompt", new Vector2(480f, 64f));
        grabPanel.GetComponent<RectTransform>().anchoredPosition =
            new Vector2(0f, -150f);

        grabText = HoloPanel.NewText(
            grabPanel.Content, "Text", "", 32f, HoloPanel.Orange, font
        );

        HoloPanel.Stretch(grabText.rectTransform, 0f);
        grabText.enableAutoSizing = true; grabText.fontSizeMin = 18f; grabText.fontSizeMax = 32f; // long key names (rebindable) shrink to fit
        grabPrompt = grabPanel.gameObject;
        grabPrompt.SetActive(false);

        // hotbar: 10 slots along the bottom
        const float slot = 72f, gap = 10f, pad = 16f;

        float width = SlotCount * slot + (SlotCount - 1) * gap + pad * 2f;

        HoloPanel bar = HoloPanel.Create(
            root, "Hotbar", new Vector2(width, slot + pad * 2f)
        );

        hotbar = bar.GetComponent<RectTransform>();
        hotbar.anchoredPosition = new Vector2(0f, HotbarHiddenY);

        for (int i = 0; i < SlotCount; i++)
        {
            float x = -width * 0.5f + pad + slot * 0.5f + i * (slot + gap);

            Image frame = HoloPanel.NewImage(
                "Slot" + (i + 1), bar.Content,
                HoloPanel.DimOrange, HoloPanel.RoundedSprite()
            );

            frame.type = Image.Type.Sliced;

            HoloPanel.Center(
                frame.rectTransform,
                new Vector2(x, 0f),
                new Vector2(slot, slot)
            );

            Image inner = HoloPanel.NewImage(
                "Inner", frame.transform,
                new Color(0.04f, 0.03f, 0.02f, 0.85f),
                HoloPanel.RoundedSprite()
            );

            inner.type = Image.Type.Sliced;
            HoloPanel.Stretch(inner.rectTransform, 3f);

            Image icon = HoloPanel.NewImage(
                "Icon", frame.transform, Color.white,
                HoloPanel.RoundedSprite()
            );

            icon.type = Image.Type.Sliced;

            HoloPanel.Center(
                icon.rectTransform,
                new Vector2(0f, 6f),
                new Vector2(32f, 32f)
            );

            TextMeshProUGUI key = HoloPanel.NewText(
                frame.transform, "Key",
                ((i + 1) % 10).ToString(),
                18f, HoloPanel.Orange, font
            );

            HoloPanel.Center(
                key.rectTransform,
                new Vector2(-slot * 0.5f + 12f, slot * 0.5f - 12f),
                new Vector2(20f, 20f)
            );

            TextMeshProUGUI name = HoloPanel.NewText(
                frame.transform, "Name", "",
                13f, HoloPanel.Orange, font
            );

            HoloPanel.Center(
                name.rectTransform,
                new Vector2(0f, -slot * 0.5f + 12f),
                new Vector2(slot, 18f)
            );

            slotFrames[i] = frame;
            slotIcons[i] = icon;
            name.enableAutoSizing = true; name.fontSizeMin = 9f; name.fontSizeMax = 13f; // "Mega Laser" fits the slot
            slotNames[i] = name;
        }

        // equipped counter, sitting on the hotbar's top-right edge
        equippedText = HoloPanel.NewText(
            hotbar, "Equipped", "", 20f, HoloPanel.Orange, font
        );

        equippedText.alignment = TextAlignmentOptions.Right;

        HoloPanel.Center(
            equippedText.rectTransform,
            new Vector2(width * 0.5f - 100f, (slot + pad * 2f) * 0.5f + 16f),
            new Vector2(220f, 26f)
        );

        // "F to Use X": just above the hotbar (moves with it)
        usePanel = HoloPanel.Create(
            hotbar, "UsePrompt", new Vector2(420f, 56f)
        );

        usePanel.GetComponent<RectTransform>().anchoredPosition =
            new Vector2(0f, (slot + pad * 2f) * 0.5f + 44f);

        useText = HoloPanel.NewText(
            usePanel.Content, "Text", "", 28f, HoloPanel.Orange, font
        );

        HoloPanel.Stretch(useText.rectTransform, 0f);
        useText.enableAutoSizing = true; useText.fontSizeMin = 16f; useText.fontSizeMax = 28f;
        usePrompt = usePanel.gameObject;
        usePrompt.SetActive(false);
    }
}