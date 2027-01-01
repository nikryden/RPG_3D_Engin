using System.Globalization;
using System.Text.RegularExpressions;

namespace Axiom.Core.People;

/// <summary>From an hour of the day on, somebody does something at a place of the world. On the way there a thing can be carried.</summary>
public sealed record Duty(float Hour, Act Act, string Place, string? With = null);

/// <summary>An answer to a topic. It may only be given during some hours.</summary>
public sealed record Answer(string Topic, string Text, float From = 0, float To = 24)
{
    /// <summary>From 22 to 5 goes past midnight.</summary>
    public bool Fits(float hour) => During(hour, From, To);
    internal static bool During(float hour, float from, float to) => from <= to ? hour >= from && hour < to : hour >= from || hour < to;
}

/// <summary>A mood, which may only last some hours of the day.</summary>
public sealed record Feeling(Mood Mood, float From = 0, float To = 24);

/// <summary>Who somebody is: the day, and what there is to talk about. Read from a .person file; see docs/person-format.md.</summary>
public sealed partial record PersonCard(string Name, string Work, IReadOnlyList<Duty> Day, IReadOnlyList<Answer> Answers, IReadOnlyList<Feeling> Moods)
{
    /// <summary>These can always be asked, if there is an answer.</summary>
    public static readonly string[] Always = ["name", "work"];
    public const string Hello = "hello", Asleep = "asleep", Goodbye = "goodbye";

    /// <summary>What to do at an hour. Before the first duty of the day, the last one of yesterday goes on.</summary>
    public Duty? DutyAt(float hour) => Day.Count == 0 ? null : Day.LastOrDefault(d => d.Hour <= hour) ?? Day[^1];

    /// <summary>The first mood that fits the hour, else calm.</summary>
    public Mood MoodAt(float hour) => Moods.FirstOrDefault(m => Answer.During(hour, m.From, m.To))?.Mood ?? Mood.Calm;

    /// <summary>The first answer that fits the hour.</summary>
    public string? AnswerTo(string topic, float hour) => Answers.FirstOrDefault(a => a.Topic == topic && a.Fits(hour))?.Text;

    /// <summary>Words in [brackets] can be asked about next.</summary>
    public static IEnumerable<string> TopicsIn(string text) => Brackets().Matches(text).Select(m => m.Groups[1].Value.ToLowerInvariant());
    public static string Plain(string text) => Brackets().Replace(text, "$1");

    [GeneratedRegex(@"\[([^\[\]]+)\]")] private static partial Regex Brackets();

    public static PersonCard Load(string path) => Read(File.ReadAllText(path));

    public static PersonCard Read(string text)
    {
        string name = "", work = "";
        var day = new List<Duty>();
        var answers = new List<Answer>();
        var moods = new List<Feeling>();
        int number = 0;
        foreach (string raw in text.Split('\n'))
        {
            number++;
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            string[] w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            try
            {
                switch (w[0])
                {
                    case "person": name = line[7..].Trim(); break;
                    case "work": work = line[5..].Trim(); break;
                    case "mood":
                        if (!Enum.TryParse<Mood>(w[1], true, out var mood) || char.IsDigit(w[1][0])) throw new FormatException($"there is no mood '{w[1]}'");
                        var span = w.Length > 2 ? w[2].Split('-') : ["0", "24"];
                        moods.Add(new(mood, Hour(span[0]), Hour(span[1])));
                        break;
                    case "at":
                        if (!Enum.TryParse<Act>(w[2], true, out var act) || char.IsDigit(w[2][0])) throw new FormatException($"nobody can '{w[2]}'");
                        if (w.Length > 4 && w[4] != "with") throw new FormatException($"unknown word '{w[4]}'");
                        day.Add(new(Hour(w[1]), act, w[3], w.Length > 4 ? w[5] : null));
                        break;
                    case "say":
                        int colon = line.IndexOf(": ", StringComparison.Ordinal);
                        if (colon < 0) throw new FormatException("a colon and a space must come before the text");
                        var head = line[4..colon].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        bool timed = head.Length > 1 && char.IsDigit(head[^1][0]);
                        var hours = timed ? head[^1].Split('-') : ["0", "24"];
                        answers.Add(new(string.Join(' ', timed ? head[..^1] : head).ToLowerInvariant(), line[(colon + 2)..].Trim(), Hour(hours[0]), Hour(hours[1])));
                        break;
                    default: throw new FormatException($"unknown word '{w[0]}'");
                }
            }
            catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentOutOfRangeException)
            {
                throw new InvalidDataException($"line {number}: {(e is FormatException ? e.Message : "a value is missing")}");
            }
        }
        if (name == "") throw new InvalidDataException("the line 'person NAME' is missing");
        // Every topic that is mentioned needs an answer, or the talk ends in nothing.
        foreach (string topic in answers.SelectMany(a => TopicsIn(a.Text)).Distinct())
            if (!answers.Any(a => a.Topic == topic)) throw new InvalidDataException($"there is no 'say {topic}:'");
        return new(name, work, [.. day.OrderBy(d => d.Hour)], answers, moods);
    }

    private static float Hour(string s)
    {
        var parts = s.Split(':');
        float hour = float.Parse(parts[0], CultureInfo.InvariantCulture) + (parts.Length > 1 ? float.Parse(parts[1], CultureInfo.InvariantCulture) / 60 : 0);
        return hour is >= 0 and <= 24 ? hour : throw new FormatException($"'{s}' is not a time of the day");
    }
}
