// This file was written or refactored with the assistance of AI coding tools
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Snapshot of one multiplayer run, taken by the host when the whole crew is fully dead.
/// The death screen reads it. Solo runs never fill it, so the single-player death screen stays as it is.
/// </summary>
public static class MpRunReport
{
    public readonly struct Line
    {
        public readonly string Name;
        public readonly int Slot, Score, Downs, Revives;
        public Line(string name, int slot, int score, int downs, int revives)
        {
            Name = name ?? "";
            Slot = slot;
            Score = score;
            Downs = downs;
            Revives = revives;
        }
    }

    public static bool Active => lines.Count > 0;
    public static int TeamScore { get; private set; }
    public static float TimeAlive { get; private set; }
    public static IReadOnlyList<Line> Lines => lines;

    private static readonly List<Line> lines = new List<Line>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => Clear();

    /// <summary>Copy the live crew. departedScore is points from players who already left, still part of the team total.</summary>
    public static void Capture(IReadOnlyList<MpPlayer> players, int departedScore, float timeAlive)
    {
        lines.Clear();
        int team = departedScore;
        if (players != null)
        {
            foreach (MpPlayer p in players)
            {
                if (p == null) continue;
                team += p.Score;
                lines.Add(new Line(p.Name, p.Slot, p.Score, p.Downs, p.Revives));
            }
        }
        lines.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        TeamScore = team;
        TimeAlive = timeAlive;
    }

    public static byte[] ToMessage()
    {
        MpWriter w = new MpWriter(MpMsg.Wipe).Int(lines.Count).Int(TeamScore).Float(TimeAlive);
        foreach (Line line in lines)
            w.Int(line.Slot).Str(line.Name).Int(line.Score).Int(line.Downs).Int(line.Revives);
        return w.ToArray();
    }

    public static void Read(MpReader r)
    {
        int count = r.Int();
        TeamScore = r.Int();
        TimeAlive = r.Float();
        lines.Clear();
        for (int i = 0; i < count; i++)
        {
            int slot = r.Int();
            string name = r.Str();
            int score = r.Int();
            int downs = r.Int();
            int revives = r.Int();
            lines.Add(new Line(name, slot, score, downs, revives));
        }
    }

    /// <summary>Crew block for the death screen: name, score share, downs, revives.</summary>
    public static string Board()
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("<size=115%>CREW</size>\n");
        foreach (Line line in lines)
        {
            int pct = TeamScore > 0 ? Mathf.RoundToInt(100f * line.Score / TeamScore) : 0;
            string hex = ColorUtility.ToHtmlStringRGB(MpConfig.SlotColor(line.Slot));
            sb.Append("<color=#").Append(hex).Append('>').Append(line.Name).Append("</color>");
            sb.Append("   ").Append(line.Score.ToString("N0"));
            sb.Append("  <size=72%>").Append(pct).Append('%');
            sb.Append("   ·   ").Append(line.Downs).Append(line.Downs == 1 ? " down" : " downs");
            sb.Append("   ·   ").Append(line.Revives).Append(line.Revives == 1 ? " revive" : " revives");
            sb.Append("</size>\n");
        }
        sb.Append("<size=88%>TEAM  ").Append(TeamScore.ToString("N0")).Append("</size>");
        return sb.ToString();
    }

    public static void Clear()
    {
        lines.Clear();
        TeamScore = 0;
        TimeAlive = 0f;
    }
}
