// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The testing hub: a hologram panel in the same style as the pause menu and the multiplayer screens.
/// It is built in code and only opened after the password. Closing it returns to whatever scene is loaded.
/// </summary>
public class TestingHub
{
    private GameObject root;
    private TextMeshProUGUI status;
    private Button godButton;
    private Button noclipButton;
    private readonly Button[] killButtons = new Button[MpConfig.MaxPlayers];
    private readonly Button[] reviveButtons = new Button[MpConfig.MaxPlayers];
    private readonly int[] crewIds = new int[MpConfig.MaxPlayers];

    public bool IsOpen => root != null && root.activeSelf;

    public void Build(Transform canvas)
    {
        root = HoloPanel.NewRect("TestingHub", canvas).gameObject;
        HoloPanel.Stretch((RectTransform)root.transform, 0f);

        MpUi.Blocker(root.transform, 0.72f);
        HoloPanel panel = MpUi.Panel(root.transform, "TestingHubPanel", Vector2.zero, new Vector2(1180f, 900f));
        Transform content = panel.Content;

        MpUi.Text(content, "TESTING HUB", 46f, HoloPanel.Orange, new Vector2(0f, 400f), new Vector2(1080f, 56f));
        MpUi.Text(content, "DEBUG  ·  F8 CLOSES  ·  SCROLL THE LIST", 20f, HoloPanel.Bright,
            new Vector2(0f, 354f), new Vector2(1080f, 28f));

        RectTransform viewport = HoloPanel.NewRect("List", content);
        HoloPanel.Center(viewport, new Vector2(0f, 16f), new Vector2(1100f, 600f));
        viewport.gameObject.AddComponent<RectMask2D>();
        Image hit = viewport.gameObject.AddComponent<Image>();
        hit.color = new Color(0f, 0f, 0f, 0.01f);
        hit.raycastTarget = true;

        RectTransform list = HoloPanel.NewRect("Rows", viewport);
        list.anchorMin = new Vector2(0f, 1f);
        list.anchorMax = new Vector2(1f, 1f);
        list.pivot = new Vector2(0.5f, 1f);
        list.anchoredPosition = Vector2.zero;

        float y = 28f;
        y = Header(list, "PLAYER", y);
        y = Pair(list, y, "FULL HEAL", Heal, "FILL ENERGY", FillEnergy);
        godButton = null;
        y = Pair(list, y, "GOD MODE: OFF", () => TestingCheats.SetGod(!TestingCheats.God), "HEALTH TO 1", OneHealth, true, false);
        y = Pair(list, y, "SPEED NORMAL", () => TestingCheats.SetSpeed(1f), "SPEED FAST", () => TestingCheats.SetSpeed(2.5f));
        y = Pair(list, y, "JUMP NORMAL", () => TestingCheats.SetJump(1f), "JUMP HIGH", () => TestingCheats.SetJump(2.5f));
        y = Pair(list, y, "NOCLIP: OFF", () => TestingCheats.SetNoclip(!TestingCheats.Noclip), "DAMAGE NORMAL", () => TestingCheats.SetDamage(1f), false, true);

        y = Header(list, "COMBAT", y);
        y = Pair(list, y, "DAMAGE X5", () => TestingCheats.SetDamage(5f), "DAMAGE X20", () => TestingCheats.SetDamage(20f));
        y = Pair(list, y, "KILL ALL ENEMIES", KillAll, "SCORE +100", () => AddScore(100));
        y = Pair(list, y, "SCORE +1000", () => AddScore(1000), "SCORE TO CREDITS", ScoreToCredits);

        y = Header(list, "POWERUPS", y);
        y = Pair(list, y, "GIVE ALL POWERUPS", GivePowerups, "CLEAR HOTBAR", ClearPowerups);

        y = Header(list, "SHIP", y);
        y = Pair(list, y, "FILL FUEL", FillFuel, "SAFE FOR 10s", () => ShipCinematics.GrantInvulnerability(10f));
        y = Pair(list, y, "LAUNCH TO SURFACE", Launch, "FLY TO PLANET", FlyToPlanet);

        y = Header(list, "SCENES", y);
        y = Pair(list, y, "HUB", () => Go(MpConfig.StartScene), "PLANET", () => Go("Planet-1-RobotWorld"));
        y = Pair(list, y, "DUNGEON", () => Go("Dungeon"), "DEATH SCREEN", () => Go(MpConfig.DeathScene));
        y = Pair(list, y, "MAIN MENU", () => Go(MpConfig.MainMenuScene), "REBUILD DUNGEON", RebuildDungeon);

        y = Header(list, "RUN", y);
        y = Pair(list, y, "RESET TIMER", () => RunTimer.ResetRun(), "STOP TIMER", () => RunTimer.Stop());
        y = Pair(list, y, "SAVE SLOT 1", () => SaveSlot(1), "LOAD SLOT 1", () => LoadSlot(1));
        y = Pair(list, y, "LETHAL HIT", LethalHit, "START SPECTATE", Spectate);
        y = Pair(list, y, "STATION REVIVE", StationRevive, "PLAY CREDITS", PlayCredits);

        y = Header(list, "CREW  —  KILL OR REVIVE ANYONE", y);
        for (int i = 0; i < MpConfig.MaxPlayers; i++)
        {
            int slot = i;
            crewIds[slot] = -1;
            killButtons[slot] = Make(list, "KILL", -270f, y, () => KillCrew(slot), false);
            reviveButtons[slot] = Make(list, "REVIVE", 270f, y, () => ReviveCrew(slot), false);
            y += 62f;
        }

        list.sizeDelta = new Vector2(0f, y + 12f);

        ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = list;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 36f;

        status = MpUi.Text(content, "", 18f, HoloPanel.Bright, new Vector2(0f, -340f), new Vector2(1040f, 52f),
            TextAlignmentOptions.Center, true);
        MpUi.Button(content, "CLOSE", new Vector2(0f, -400f), new Vector2(280f, 52f), () => SetOpen(false), 28f);

        root.SetActive(false);
    }

    public void SetOpen(bool open)
    {
        if (root == null) return;
        root.SetActive(open);
        if (open) Tick();
    }

    public void Tick()
    {
        if (!IsOpen) return;
        if (godButton != null) MpUi.SetLabel(godButton, TestingCheats.God ? "GOD MODE: ON" : "GOD MODE: OFF");
        if (noclipButton != null) MpUi.SetLabel(noclipButton, TestingCheats.Noclip ? "NOCLIP: ON" : "NOCLIP: OFF");
        RefreshCrew();

        string scene = SceneManager.GetActiveScene().name;
        int enemies = 0;
        foreach (EnemyStats enemy in EnemyStats.ActiveEnemies)
            if (enemy != null && !enemy.IsDead) enemies++;

        WaveManager wave = UnityEngine.Object.FindAnyObjectByType<WaveManager>();
        string waveText = wave != null ? "   Wave " + wave.CurrentWave + " (" + wave.EnemiesRemaining + " left)" : "";
        string mode = MultiplayerSession.InGame ? "Multiplayer" : MultiplayerSession.IsActive ? "Lobby" : "Singleplayer";

        status.text = mode + "  ·  " + scene
            + "   HP " + PlayerStats.currentPlayerHealth + "/" + PlayerStats.maxPlayerHealth
            + "   Energy " + Mathf.CeilToInt(PlayerShooting.energy) + "/" + Mathf.CeilToInt(PlayerShooting.maxEnergy)
            + "   Score " + EnemyStats.currentScore
            + "   Time " + RunTimer.Format(RunTimer.Elapsed)
            + "\nSpeed x" + TestingCheats.Speed.ToString("0.#")
            + "   Jump x" + TestingCheats.Jump.ToString("0.#")
            + "   Damage x" + TestingCheats.Damage.ToString("0.#")
            + "   Enemies " + enemies
            + waveText
            + "   Fuel " + Mathf.CeilToInt(ShipState.Fuel)
            + CrewLine();
    }

    public void Note(string message)
    {
        if (status != null) status.text = message;
    }

    private string CrewLine()
    {
        if (!MultiplayerSession.IsActive || MultiplayerSession.Players.Count == 0) return "";
        string line = "\n";
        foreach (MpPlayer player in MultiplayerSession.Players)
        {
            string state = player.Dead ? "dead" : player.Downed ? "down" : "up";
            line += player.Name + " " + player.Score + " " + state + "    ";
        }
        return line;
    }

    private float Header(RectTransform list, string title, float y)
    {
        TextMeshProUGUI text = MpUi.Text(list, title, 22f, HoloPanel.Orange, Vector2.zero, new Vector2(1000f, 32f));
        PinTop(text.rectTransform, 0f, y, new Vector2(1000f, 32f));
        return y + 40f;
    }

    private float Pair(RectTransform list, float y, string left, Action onLeft, string right, Action onRight,
        bool leftIsGod = false, bool leftIsNoclip = false)
    {
        Button a = Make(list, left, -270f, y, onLeft, !leftIsGod && !leftIsNoclip);
        Make(list, right, 270f, y, onRight, true);
        if (leftIsGod) godButton = a;
        if (leftIsNoclip) noclipButton = a;
        return y + 62f;
    }

    private static Button Make(RectTransform list, string label, float x, float y, Action onClick, bool brackets)
    {
        Button button = MpUi.Button(list, label, Vector2.zero, new Vector2(500f, 50f), () =>
        {
            onClick?.Invoke();
        }, 24f, brackets);
        PinTop((RectTransform)button.transform, x, y, new Vector2(500f, 50f));
        return button;
    }

    private static void PinTop(RectTransform rect, float x, float yFromTop, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = new Vector2(x, -yFromTop);
    }

    private void Heal()
    {
        PlayerStats stats = UnityEngine.Object.FindAnyObjectByType<PlayerStats>();
        if (stats != null && stats.isDead) { Note("Player is already dead."); return; }
        PlayerStats.currentPlayerHealth = PlayerStats.maxPlayerHealth;
        Note("Health filled.");
    }

    private void FillEnergy()
    {
        PlayerShooting.energy = PlayerShooting.maxEnergy;
        Note("Energy filled.");
    }

    private void OneHealth()
    {
        TestingCheats.SetGod(false);
        PlayerStats.maxPlayerHealth = Mathf.Max(1, savedOrDefaultMax());
        PlayerStats.currentPlayerHealth = 1;
        Note("Health set to 1.");
    }

    private static int savedOrDefaultMax()
    {
        return PlayerStats.maxPlayerHealth > 1000 ? 100 : PlayerStats.maxPlayerHealth;
    }

    private void KillAll()
    {
        int n = 0;
        foreach (EnemyStats enemy in new List<EnemyStats>(EnemyStats.ActiveEnemies))
        {
            if (enemy == null || enemy.IsDead) continue;
            enemy.Kill();
            n++;
        }
        Note(n == 0 ? "No living enemies." : "Killed " + n + ".");
    }

    private void AddScore(int points)
    {
        if (MultiplayerSession.InGame && MultiplayerSession.Local != null)
            MultiplayerSession.PublishScore(MultiplayerSession.Local.Id, MultiplayerSession.Local.Score + points);
        else
            EnemyStats.currentScore += points;
        Note("Score +" + points + ".");
    }

    private void ScoreToCredits()
    {
        int goal = EndCreditsDirector.Instance != null ? EndCreditsDirector.Instance.ScoreToComplete : 10000;
        AddScore(Mathf.Max(0, goal - (MultiplayerSession.InGame && MultiplayerSession.Local != null
            ? MultiplayerSession.Local.Score
            : EnemyStats.currentScore)));
        Note("Score set to the credits mark (" + goal + ").");
    }

    private void GivePowerups()
    {
        var slots = new List<int>();
        foreach (PowerupType type in Enum.GetValues(typeof(PowerupType))) slots.Add((int)type);
        while (slots.Count < PowerupInventory.SlotCount) slots.Add(-1);
        PowerupInventory.LoadSlots(slots);
        Note("Hotbar filled. Press 1-6, then F to use one.");
    }

    private void ClearPowerups()
    {
        PowerupInventory.LoadSlots(new List<int>());
        Note("Hotbar cleared.");
    }

    private void FillFuel()
    {
        ShipState.FillTank();
        Note("Fuel tank filled.");
    }

    private void Launch()
    {
        LandLaunchScript launch = UnityEngine.Object.FindAnyObjectByType<LandLaunchScript>();
        if (launch == null) { Note("No launch console in this scene."); return; }
        SetOpen(false);
        launch.Press();
    }

    private void FlyToPlanet()
    {
        PlanetaryInjectionTransition ship = UnityEngine.Object.FindAnyObjectByType<PlanetaryInjectionTransition>();
        if (ship == null) { Note("No ship in this scene."); return; }
        PlanetOrbit target = null;
        foreach (PlanetOrbit planet in UnityEngine.Object.FindObjectsByType<PlanetOrbit>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (planet.CanLand) { target = planet; break; }
        if (target == null) { Note("No planet to fly to."); return; }
        if (!ship.CanTravelTo(target, out string reason)) { Note(reason); return; }
        SetOpen(false);
        ship.TravelTo(target);
    }

    private void Go(string scene)
    {
        SetOpen(false);
        LoadingScreen.Load(scene);
    }

    private void RebuildDungeon()
    {
        ProceduralDungeons.DungeonGenerator generator = UnityEngine.Object.FindAnyObjectByType<ProceduralDungeons.DungeonGenerator>();
        if (generator == null) { Note("No dungeon generator in this scene."); return; }
        generator.GenerateDungeon();
        Note("Dungeon rebuilt.");
    }

    private void SaveSlot(int slot)
    {
        if (!GameSaveSystem.Save(slot, out string error)) { Note(error); return; }
        Note("Saved slot " + slot + ".");
    }

    private void LoadSlot(int slot)
    {
        SetOpen(false);
        if (!GameSaveSystem.Load(slot, out string error)) Note(error);
    }

    private void LethalHit()
    {
        PlayerStats stats = UnityEngine.Object.FindAnyObjectByType<PlayerStats>();
        if (stats == null) { Note("No player."); return; }
        TestingCheats.SetGod(false);
        SetOpen(false);
        stats.takeDamage(999999);
    }

    private void Spectate()
    {
        PlayerStats stats = UnityEngine.Object.FindAnyObjectByType<PlayerStats>();
        if (stats == null) { Note("No player."); return; }
        if (!MpSpectate.TryBegin(stats)) { Note("Spectate needs a living teammate."); return; }
        SetOpen(false);
    }

    private void StationRevive()
    {
        MpSpectate.ReviveFromStation();
        Note("Station revive requested.");
    }

    private void RefreshCrew()
    {
        var crew = new List<MpPlayer>();
        if (MultiplayerSession.InGame)
        {
            foreach (MpPlayer player in MultiplayerSession.Players) crew.Add(player);
            crew.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        }

        for (int i = 0; i < crewIds.Length; i++)
        {
            bool filled = i < crew.Count;
            crewIds[i] = filled ? crew[i].Id : -1;
            string kill = "KILL";
            string revive = "REVIVE";
            if (!MultiplayerSession.InGame)
            {
                kill = "KILL  —  IN MISSION";
                revive = "REVIVE  —  IN MISSION";
            }
            else if (filled)
            {
                MpPlayer player = crew[i];
                string state = player.Dead ? "DEAD" : player.Downed ? "DOWN" : "UP";
                string you = player.Id == MultiplayerSession.LocalId ? "YOU" : player.Name;
                kill = "KILL  " + you + "  " + state;
                revive = "REVIVE  " + you;
            }
            else
            {
                kill = "KILL  —";
                revive = "REVIVE  —";
            }

            if (killButtons[i] != null)
            {
                MpUi.SetLabel(killButtons[i], kill);
                killButtons[i].interactable = filled;
            }
            if (reviveButtons[i] != null)
            {
                MpUi.SetLabel(reviveButtons[i], revive);
                reviveButtons[i].interactable = filled;
            }
        }
    }

    private void KillCrew(int slot)
    {
        if (slot < 0 || slot >= crewIds.Length || crewIds[slot] < 0) return;
        MpPlayer player = MultiplayerSession.Find(crewIds[slot]);
        if (player == null) { Note("That player left."); return; }
        if (!TestingOrders.Kill(player.Id)) { Note("Start the mission first."); return; }
        Note("Kill sent to " + player.Name + ".");
    }

    private void ReviveCrew(int slot)
    {
        if (slot < 0 || slot >= crewIds.Length || crewIds[slot] < 0) return;
        MpPlayer player = MultiplayerSession.Find(crewIds[slot]);
        if (player == null) { Note("That player left."); return; }
        if (!TestingOrders.Revive(player.Id)) { Note("Start the mission first."); return; }
        Note("Revive sent to " + player.Name + ".");
    }

    private void PlayCredits()
    {
        SetOpen(false);
        EndCreditsSequence.Play(EndCreditsDirector.Instance, true, 0f, EnemyStats.currentScore,
            MultiplayerSession.InGame, "Testing hub");
    }
}
