using System.Text;

namespace One.Core.Detection;

/// <summary>
/// Minimal reader for Valve's KeyValues text format (libraryfolders.vdf, appmanifest_*.acf).
/// Every node is either a string or a nested object.
/// </summary>
public sealed class VdfNode
{
    public string? Value { get; }
    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    private VdfNode(string? value) => Value = value;

    public VdfNode? this[string key] => Children.TryGetValue(key, out var n) ? n : null;

    public static VdfNode Parse(string text)
    {
        var tokens = Tokenize(text).GetEnumerator();
        var root = new VdfNode(null);
        ReadObject(tokens, root, isRoot: true);
        return root;
    }

    private static void ReadObject(IEnumerator<string> tokens, VdfNode target, bool isRoot)
    {
        while (tokens.MoveNext())
        {
            var key = tokens.Current;
            if (key == "}")
            {
                if (isRoot) continue; // stray brace; be lenient
                return;
            }
            if (key == "{") continue; // malformed; skip
            if (!tokens.MoveNext()) return;
            var next = tokens.Current;
            if (next == "{")
            {
                var child = new VdfNode(null);
                ReadObject(tokens, child, isRoot: false);
                target.Children[key] = child;
            }
            else
            {
                target.Children[key] = new VdfNode(next);
            }
        }
    }

    // Quoted strings come back without quotes; braces come back as "{" / "}".
    // A quoted "{" is returned as-is, which is fine for the files we read.
    private static IEnumerable<string> Tokenize(string text)
    {
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c is '{' or '}') { i++; yield return c.ToString(); continue; }
            if (c == '"')
            {
                var sb = new StringBuilder();
                i++;
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length)
                    {
                        var e = text[i + 1];
                        sb.Append(e switch { 'n' => '\n', 't' => '\t', _ => e });
                        i += 2;
                        continue;
                    }
                    sb.Append(text[i++]);
                }
                i++; // closing quote
                yield return sb.ToString();
                continue;
            }
            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not '{' and not '}' and not '"') i++;
            yield return text[start..i];
        }
    }
}
