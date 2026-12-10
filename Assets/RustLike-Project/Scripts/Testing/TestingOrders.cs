// This file was written or refactored with the assistance of AI coding tools
using System;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Kill and revive orders for the testing hub. They ride the existing crew chat, and only a line
/// spoken by Tyler123 is obeyed, so the buttons work in the hub and in a fight without a new message type.
/// Every machine listens. Only the named player is affected.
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
        if (!TryRead(line, out string body)) return;
        if (body.StartsWith(KillPrefix, StringComparison.Ordinal) && int.TryParse(body.Substring(KillPrefix.Length), out int killId))
        {
            if (killId == MultiplayerSession.LocalId) ApplyKill();
        }
        else if (body.StartsWith(RevivePrefix, StringComparison.Ordinal) && int.TryParse(body.Substring(RevivePrefix.Length), out int reviveId))
        {
            if (reviveId == MultiplayerSession.LocalId) ApplyRevive(ReviverId());
        }
    }

    private static bool TryRead(string line, out string body)
    {
        body = null;
        if (string.IsNullOrEmpty(line)) return false;
        const string mark = "<noparse>";
        int at = line.IndexOf(mark, StringComparison.Ordinal);
        if (at < 0) return false;

        string speaker = Strip(line.Substring(0, at)).Trim();
        if (speaker.EndsWith(":")) speaker = speaker.Substring(0, speaker.Length - 1).Trim();
        if (!string.Equals(speaker, ModName, StringComparison.OrdinalIgnoreCase)) return false;

        body = line.Substring(at + mark.Length);
        const string end = "</noparse>";
        if (body.EndsWith(end, StringComparison.Ordinal)) body = body.Substring(0, body.Length - end.Length);
        body = body.Trim();
        return body.Length > 0;
    }

    private static void ApplyKill()
    {
        TestingCheats.SetGod(false);
        PlayerStats stats = UnityEngine.Object.FindAnyObjectByType<PlayerStats>();
        if (stats == null || stats.isDead) return;
        stats.takeDamage(999999);
    }

    private static void ApplyRevive(int reviverId)
    {
        PlayerStats stats = UnityEngine.Object.FindAnyObjectByType<PlayerStats>();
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
