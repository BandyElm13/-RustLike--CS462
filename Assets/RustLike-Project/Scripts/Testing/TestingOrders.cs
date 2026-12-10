// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Kill and revive orders for the testing hub. They ride crew chat plus the shared hurt message,
/// so a player on the ship and a player in a fight both go down. Every machine listens.
/// </summary>
public static class TestingOrders
{
    private const string ModName = "Tyler123";
    private const string KillPrefix = "testing-kill ";
    private const string RevivePrefix = "testing-revive ";

    public static void Listen()
    {
        MultiplayerSession.ChatLine -= OnChat;
        MultiplayerSession.ChatLine += OnChat;
    }

    public static void Stop() => MultiplayerSession.ChatLine -= OnChat;

    public static bool Kill(int playerId)
    {
        if (!MultiplayerSession.InGame) return false;
        if (playerId == MultiplayerSession.LocalId) ApplyKill();
        // Combat scenes already apply a hurt sent to that player. The hub has no enemy sync, so the
        // chat order below is what reaches everyone else, including players on the ship.
        MpPlayer target = MultiplayerSession.Find(playerId);
        string scene = target != null && !string.IsNullOrEmpty(target.Scene)
            ? target.Scene
            : SceneManager.GetActiveScene().name;
        MultiplayerSession.SendCombat(playerId, MultiplayerSession.CombatWriter(playerId).Int(5).Int(999999).Str(scene));
        MultiplayerSession.SendChat(KillPrefix + playerId);
        return true;
    }

    public static bool Revive(int playerId)
    {
        if (!MultiplayerSession.InGame) return false;
        // The real revive stands a downed teammate up in place. It is rejected for yourself and for
        // anyone the host does not yet see as down, so the chat order covers those.
        if (playerId != MultiplayerSession.LocalId) MultiplayerSession.SendRevive(playerId);
        if (playerId == MultiplayerSession.LocalId) ApplyRevive(ReviverId());
        MultiplayerSession.SendChat(RevivePrefix + playerId);
        return true;
    }

    private static void OnChat(string line)
    {
        if (!FromCrew(line)) return;
        if (TryId(line, KillPrefix, out int killId) && killId == MultiplayerSession.LocalId) ApplyKill();
        else if (TryId(line, RevivePrefix, out int reviveId) && reviveId == MultiplayerSession.LocalId) ApplyRevive(ReviverId());
    }

    // The host stamps the speaker's real name around the text. Accept Tyler123, and also whatever
    // name that player actually has in this lobby, so a kill is not dropped on the way.
    private static bool FromCrew(string line)
    {
        if (string.IsNullOrEmpty(line) || line.IndexOf("<noparse>", StringComparison.Ordinal) < 0) return false;
        const string mark = "<noparse>";
        int at = line.IndexOf(mark, StringComparison.Ordinal);
        string speaker = Strip(line.Substring(0, at)).Trim();
        if (speaker.EndsWith(":")) speaker = speaker.Substring(0, speaker.Length - 1).Trim();
        if (speaker.Length == 0) return false;
        if (string.Equals(speaker, ModName, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (MpPlayer player in MultiplayerSession.Players)
            if (string.Equals(player.Name, speaker, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool TryId(string line, string prefix, out int id)
    {
        id = -1;
        int at = line.IndexOf(prefix, StringComparison.Ordinal);
        if (at < 0) return false;
        int start = at + prefix.Length;
        int end = start;
        while (end < line.Length && char.IsDigit(line[end])) end++;
        if (end == start) return false;
        return int.TryParse(line.Substring(start, end - start), out id);
    }

    private static void ApplyKill()
    {
        TestingCheats.SetGod(false);
        PlayerStats stats = LocalBody();
        if (stats == null || stats.isDead || MpDowned.IsDown || MpSpectate.IsSpectating) return;

        // takeDamage does nothing during a ship cinematic or while paused, so those players never
        // went down. Drop them straight into the same downed / death path a fatal hit uses.
        stats.isDead = true;
        PlayerStats.currentPlayerHealth = 0;
        if (!MpDowned.TryGoDown(stats, () => { if (stats != null) stats.ShowDeathScreen(); }))
            stats.ShowDeathScreen();
    }

    private static PlayerStats LocalBody()
    {
        Transform player = ShipCinematics.FindPlayer();
        if (player != null)
        {
            PlayerStats onPlayer = player.GetComponent<PlayerStats>();
            if (onPlayer != null) return onPlayer;
        }
        PlayerStats[] all = UnityEngine.Object.FindObjectsByType<PlayerStats>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
            if (all[i] != null && all[i].CompareTag("Player")) return all[i];
        return null;
    }

    private static void ApplyRevive(int reviverId)
    {
        PlayerStats stats = LocalBody();
        if (MpDowned.IsDown && stats != null)
        {
            MpDowned downed = stats.GetComponent<MpDowned>();
            MethodInfo stand = typeof(MpDowned).GetMethod("OnRevive", BindingFlags.Instance | BindingFlags.NonPublic);
            if (downed != null && stand != null)
            {
                try
                {
                    stand.Invoke(downed, new object[] { reviverId });
                    return;
                }
                catch (Exception) { }
            }
        }

        bool dead = MpSpectate.IsSpectating || MpSpectate.WaitingForDeathScreen
            || SceneManager.GetActiveScene().name == MpConfig.DeathScene
            || (stats != null && stats.isDead);
        if (dead) MpSpectate.ReviveFromStation();
    }

    private static int ReviverId()
    {
        foreach (MpPlayer player in MultiplayerSession.Players)
            if (string.Equals(player.Name, ModName, StringComparison.OrdinalIgnoreCase)) return player.Id;
        return MultiplayerSession.LocalId;
    }

    private static string Strip(string text)
    {
        var plain = new StringBuilder(text.Length);
        bool tag = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '<') { tag = true; continue; }
            if (c == '>') { tag = false; continue; }
            if (!tag) plain.Append(c);
        }
        return plain.ToString();
    }
}
