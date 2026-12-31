using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BattleTechArchipelago.Core;

/// <summary>Collects received items, so that the player sees one message instead of one for each item.</summary>
public sealed class News
{
    private const int MaxLines = 12;
    private readonly List<string> _lines = new();

    public bool IsEmpty => _lines.Count == 0;

    public void Add(ReceivedItem item, string note = null)
    {
        var line = item.Name;
        if (item.Starting)
        {
            line += " (starting item)";
        }
        else if (!string.IsNullOrEmpty(item.Sender))
        {
            line += " from " + item.Sender;
        }
        line = note == null ? line : line + ": " + note;
        // The game would replace or hide text in these brackets.
        _lines.Add(line.Replace('[', '(').Replace(']', ')').Replace('{', '(').Replace('}', ')')
            .Replace('<', '(').Replace('>', ')'));
    }

    public void Clear() => _lines.Clear();

    /// <summary>Returns the message and starts a new one.</summary>
    public string Take()
    {
        var text = new StringBuilder();
        foreach (var line in _lines.Take(_lines.Count > MaxLines ? MaxLines - 1 : MaxLines))
        {
            text.Append("- ").Append(line).Append('\n');
        }
        if (_lines.Count > MaxLines)
        {
            text.Append($"- and {_lines.Count - MaxLines + 1} more\n");
        }
        _lines.Clear();
        return text.ToString().TrimEnd('\n');
    }
}
