// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The testing hub: god mode, score, kill and revive, and a full hotbar.
/// Same hologram style as the pause menu. Closing it returns to the scene underneath.
/// </summary>
public class TestingHub
{
    private GameObject root;
    private TextMeshProUGUI status;
    private Button godButton;
    private readonly Button[] killButtons = new Button[MpConfig.MaxPlayers];
    private readonly Button[] reviveButtons = new Button[MpConfig.MaxPlayers];
    private readonly Button[] scoreButtons = new Button[MpConfig.MaxPlayers];
    private readonly int[] crewIds = new int[MpConfig.MaxPlayers];

    public bool IsOpen => root != null && root.activeSelf;

    public void Build(Transform canvas)
    {
        root = HoloPanel.NewRect("TestingHub", canvas).gameObject;
        HoloPanel.Stretch((RectTransform)root.transform, 0f);

        MpUi.Blocker(root.transform, 0.72f);
        HoloPanel panel = MpUi.Panel(root.transform, "TestingHubPanel", Vector2.zero, new Vector2(980f, 860f));
        Transform content = panel.Content;

        MpUi.Text(content, "TESTING HUB", 46f, HoloPanel.Orange, new Vector2(0f, 360f), new Vector2(900f, 56f));
        MpUi.Text(content, "F8 CLOSES", 20f, HoloPanel.Bright, new Vector2(0f, 310f), new Vector2(900f, 28f));

        godButton = MpUi.Button(content, "GOD MODE: OFF", new Vector2(0f, 240f), new Vector2(860f, 54f),
            () => TestingCheats.SetGod(!TestingCheats.God), 26f, false);
        MpUi.Button(content, "SCORE +100", new Vector2(-220f, 170f), new Vector2(400f, 54f), () => AddScore(100), 26f);
        MpUi.Button(content, "SCORE +1000", new Vector2(220f, 170f), new Vector2(400f, 54f), () => AddScore(1000), 26f);
        MpUi.Button(content, "GIVE ALL ITEMS", new Vector2(0f, 100f), new Vector2(860f, 54f), GiveItems, 26f);

        MpUi.Text(content, "CREW", 22f, HoloPanel.Orange, new Vector2(0f, 40f), new Vector2(860f, 32f));
        for (int i = 0; i < MpConfig.MaxPlayers; i++)
        {
            int slot = i;
            float y = -20f - i * 68f;
            crewIds[slot] = -1;
            killButtons[slot] = MpUi.Button(content, "KILL", new Vector2(-290f, y), new Vector2(280f, 54f), () => KillCrew(slot), 22f, false);
            reviveButtons[slot] = MpUi.Button(content, "REVIVE", new Vector2(0f, y), new Vector2(280f, 54f), () => ReviveCrew(slot), 22f, false);
            scoreButtons[slot] = MpUi.Button(content, "SCORE", new Vector2(290f, y), new Vector2(280f, 54f), () => ScoreCrew(slot), 22f, false);
        }

        status = MpUi.Text(content, "", 18f, HoloPanel.Bright, new Vector2(0f, -330f), new Vector2(900f, 52f),
            TextAlignmentOptions.Center, true);
        MpUi.Button(content, "CLOSE", new Vector2(0f, -385f), new Vector2(280f, 52f), () => SetOpen(false), 28f);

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
        RefreshCrew();

        string mode = MultiplayerSession.InGame ? "Multiplayer" : MultiplayerSession.IsActive ? "Lobby" : "Singleplayer";
        status.text = mode + "   Score " + EnemyStats.currentScore + CrewLine();
    }

    private void Note(string message)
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

    private void AddScore(int points) => GivePoints(MultiplayerSession.LocalId, points);

    private void GivePoints(int playerId, int points)
    {
        if (points <= 0) return;
        if (MultiplayerSession.InGame)
        {
            MpPlayer player = playerId == MultiplayerSession.LocalId ? MultiplayerSession.Local : MultiplayerSession.Find(playerId);
            if (player == null) { Note("That player left."); return; }
            MultiplayerSession.PublishScore(player.Id, player.Score + points);
            Note(player.Name + "  +" + points + ".");
            return;
        }
        EnemyStats.currentScore += points;
        Note("Score +" + points + ".");
    }

    private void GiveItems()
    {
        var slots = new List<int>();
        foreach (PowerupType type in Enum.GetValues(typeof(PowerupType))) slots.Add((int)type);
        while (slots.Count < PowerupInventory.SlotCount) slots.Add(-1);
        PowerupInventory.LoadSlots(slots);
        Note("Hotbar filled. Press 1-6, then F to use one.");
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
            string score = "SCORE +100";
            if (!MultiplayerSession.InGame)
            {
                kill = "KILL  —";
                revive = "REVIVE  —";
                score = "SCORE  —";
            }
            else if (filled)
            {
                MpPlayer player = crew[i];
                string state = player.Dead ? "DEAD" : player.Downed ? "DOWN" : "UP";
                string who = player.Id == MultiplayerSession.LocalId ? "YOU" : player.Name;
                kill = "KILL  " + who + "  " + state;
                revive = "REVIVE  " + who;
                score = "SCORE  " + who;
            }

            SetCrew(killButtons[i], kill, filled);
            SetCrew(reviveButtons[i], revive, filled);
            SetCrew(scoreButtons[i], score, filled);
        }
    }

    private static void SetCrew(Button button, string label, bool on)
    {
        if (button == null) return;
        MpUi.SetLabel(button, label);
        button.interactable = on;
    }

    private void KillCrew(int slot)
    {
        MpPlayer player = CrewPlayer(slot);
        if (player == null) return;
        if (!TestingOrders.Kill(player.Id)) { Note("Start the mission first."); return; }
        Note("Kill sent to " + player.Name + ".");
    }

    private void ReviveCrew(int slot)
    {
        MpPlayer player = CrewPlayer(slot);
        if (player == null) return;
        if (!TestingOrders.Revive(player.Id)) { Note("Start the mission first."); return; }
        Note("Revive sent to " + player.Name + ".");
    }

    private void ScoreCrew(int slot)
    {
        MpPlayer player = CrewPlayer(slot);
        if (player == null) return;
        GivePoints(player.Id, 100);
    }

    private MpPlayer CrewPlayer(int slot)
    {
        if (slot < 0 || slot >= crewIds.Length || crewIds[slot] < 0) return null;
        MpPlayer player = MultiplayerSession.Find(crewIds[slot]);
        if (player == null) Note("That player left.");
        return player;
    }
}
