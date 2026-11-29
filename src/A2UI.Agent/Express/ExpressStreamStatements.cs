using System.Text.RegularExpressions;

namespace A2UI.Agent;

/// <summary>Finds statement boundaries and provisionally closes an eligible trailing string.</summary>
internal static class ExpressStreamStatements
{
    private static readonly Regex CallName = new(@"([A-Za-z_][A-Za-z0-9_]*)\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex Keyword = new(@"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*[rR]?$", RegexOptions.CultureInvariant);
    private static readonly Regex DataPath = new(@"^\s*\$[A-Za-z0-9_/]*?([A-Za-z_][A-Za-z0-9_]*)\s*=\s*[rR]?$", RegexOptions.CultureInvariant);

    internal static (string Complete, string? Healed) Inspect(string text, ExpressCompiler compiler, HashSet<string> keys)
    {
        var frames = new Stack<Frame>();
        var boundary = 0;
        var meaningful = -1;
        var lineComment = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var tail = text.AsSpan(i);
            if (lineComment && c is not ('\r' or '\n'))
                continue;
            lineComment = false;
            if (c == '#' || tail.StartsWith("//", StringComparison.Ordinal) || tail.StartsWith("--", StringComparison.Ordinal))
            {
                lineComment = true;
                continue;
            }
            if (tail.StartsWith("/*", StringComparison.Ordinal))
            {
                var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (end < 0)
                    break;
                i = end + 1;
                continue;
            }
            if (c == '"')
            {
                var delimiter = tail.StartsWith("\"\"\"", StringComparison.Ordinal) ? "\"\"\"" : "\"";
                var raw = ExpressBlockLexer.IsRawString(text, i);
                var bodyStart = i + delimiter.Length;
                var close = FindEnd(text, bodyStart, delimiter, raw);
                if (close < 0)
                {
                    var body = text.AsSpan(bodyStart);
                    var healed = body.Length != 0 && keys.Count != 0
                        ? Heal(text, boundary, i, body, delimiter, raw, frames, compiler, keys)
                        : null;
                    return (text[..boundary], healed);
                }
                i = close + delimiter.Length - 1;
                meaningful = i;
                continue;
            }
            if (c is '(' or '[' or '{')
            {
                var name = c == '(' ? CallName.Match(text[boundary..i]).Groups[1].Value : null;
                frames.Push(new(c switch { '(' => ')', '[' => ']', _ => '}' }, name, i + 1));
            }
            else if (c is ')' or ']' or '}')
            {
                // Leave mismatched delimiters for the compiler to diagnose at the next boundary.
                if (frames.Count != 0)
                    frames.Pop();
            }
            else if (c == ',' && frames.TryPeek(out var frame))
            {
                frame.Position++;
                frame.ArgumentStart = i + 1;
            }
            else if (frames.Count == 0 && (c == ';' || c is '\r' or '\n' &&
                (meaningful < boundary || text[meaningful] != '=')))
            {
                boundary = i + 1;
            }
            if (!char.IsWhiteSpace(c))
                meaningful = i;
        }
        return (text[..boundary], null);
    }

    private static int FindEnd(string text, int start, string delimiter, bool raw)
    {
        for (var i = start; i < text.Length; i++)
        {
            if (!raw && text[i] == '\\')
            {
                i++;
                continue;
            }
            if (text.AsSpan(i).StartsWith(delimiter, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    private static string? Heal(string text, int boundary, int quote, ReadOnlySpan<char> body, string delimiter,
        bool raw, Stack<Frame> frames, ExpressCompiler compiler, HashSet<string> keys)
    {
        if ((!raw && EndsInEscape(body)) ||
            body.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            body.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            body.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return null;

        string? key;
        if (frames.TryPeek(out var frame))
        {
            if (frame.Name is not { Length: > 0 })
                return null;
            var argument = text[frame.ArgumentStart..quote];
            var keyword = Keyword.Match(argument);
            key = keyword.Success ? keyword.Groups[1].Value :
                argument.Trim() is "" or "r" or "R" ? compiler.ComponentProperty(frame.Name, frame.Position) : null;
        }
        else
        {
            var assignment = DataPath.Match(text[boundary..quote]);
            key = assignment.Success ? assignment.Groups[1].Value : null;
        }
        if (key is null || !keys.Contains(key))
            return null;
        return text + delimiter + string.Concat(frames.Select(frame => frame.Close));
    }

    private static bool EndsInEscape(ReadOnlySpan<char> body)
    {
        var index = body.Length;
        while (index > 0 && body[index - 1] == '\\')
            index--;
        return (body.Length - index) % 2 != 0;
    }

    private sealed class Frame(char close, string? name, int argumentStart)
    {
        internal char Close { get; } = close;
        internal string? Name { get; } = name;
        internal int Position { get; set; }
        internal int ArgumentStart { get; set; } = argumentStart;
    }
}
