using System.Numerics;
using Axiom.Core.People;
using Axiom.Sim;
using ImGuiNET;

/// <summary>Shows a talk: who speaks, what is said, and what can be asked with the number keys.</summary>
internal static class TalkPanel
{
    /// <summary>What a number key means in this talk.</summary>
    public static string? TopicFor(Conversation talk, int digit) => digit >= 1 && digit <= talk.With.Topics.Count ? talk.With.Topics[digit - 1] : null;

    /// <summary>What somebody says to everybody who listens.</summary>
    public static void Listen(PersonCard card, string line, float scale)
    {
        var size = ImGui.GetIO().DisplaySize;
        float width = MathF.Min(680 * scale, size.X * 0.85f);
        ImGui.SetNextWindowPos(new(size.X / 2, size.Y - 28 * scale), ImGuiCond.Always, new(0.5f, 1));
        ImGui.SetNextWindowSize(new(width, 0));
        ImGui.SetNextWindowBgAlpha(0.60f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(18, 12) * scale);
        ImGui.Begin("sermon", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings);
        ImGui.TextColored(new(0.96f, 0.72f, 0.38f, 1), $"{card.Name}, {card.Work}");
        ImGui.PushTextWrapPos(width - 18 * scale);
        ImGui.TextUnformatted(line);
        ImGui.PopTextWrapPos();
        ImGui.End();
        ImGui.PopStyleVar();
    }

    public static void Show(Conversation talk, float scale)
    {
        var size = ImGui.GetIO().DisplaySize;
        float width = MathF.Min(760 * scale, size.X * 0.9f);
        ImGui.SetNextWindowPos(new(size.X / 2, size.Y - 28 * scale), ImGuiCond.Always, new(0.5f, 1));
        ImGui.SetNextWindowSize(new(width, 0));
        ImGui.SetNextWindowBgAlpha(0.78f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(20, 16) * scale);
        ImGui.Begin("talk", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings);
        bool met = talk.Asked.Contains("name");
        var card = talk.With.Card;
        ImGui.TextColored(new(0.96f, 0.72f, 0.38f, 1), met ? $"{card.Name}, {card.Work}" : $"The {card.Work}");
        ImGui.Dummy(new(0, 3 * scale));
        ImGui.PushTextWrapPos(width - 20 * scale);
        ImGui.TextUnformatted(talk.Line);
        ImGui.PopTextWrapPos();
        ImGui.Dummy(new(0, 8 * scale));
        float used = 0;
        void Choice(string text, bool asked)
        {
            float wide = ImGui.CalcTextSize(text).X + 22 * scale;
            if (used > 0 && used + wide < width - 40 * scale) ImGui.SameLine(0, 22 * scale);
            else used = 0;
            used += wide;
            ImGui.TextColored(asked ? new(0.62f, 0.62f, 0.60f, 1) : new(0.85f, 0.92f, 1, 1), text);
        }
        if (talk.With.Act != Act.Sleep)
            foreach (var (topic, i) in talk.With.Topics.Take(9).Select((t, i) => (t, i))) Choice($"{i + 1} {topic}", talk.Asked.Contains(topic));
        Choice("E goodbye", false);
        ImGui.End();
        ImGui.PopStyleVar();
    }
}
