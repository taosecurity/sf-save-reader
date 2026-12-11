using System.Globalization;
using System.Text;

namespace SfsReader;

/// <summary>Text from a save or a plugin (the player name, plugin and master names, record names) is printed on one
/// line with its control characters, line breaks, bidi marks and zero-width characters written as escapes, so a
/// crafted name can't fake a line or change the terminal.</summary>
public static class SafeText
{
    /// <summary>The text with every character of the Unicode categories Cc, Cf, Zl and Zp escaped (\n, \r, \t, else
    /// \u followed by 4 hex digits). Text without such characters is returned as it is.</summary>
    public static string OneLine(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        int first = 0;
        while (first < text.Length && !IsRaw(text, first, out int w)) first += w;
        if (first >= text.Length) return text;
        var sb = new StringBuilder(text.Length + 16).Append(text, 0, first);
        for (int i = first; i < text.Length;)
        {
            if (!IsRaw(text, i, out int width)) { sb.Append(text, i, width); i += width; continue; }
            int cp = char.ConvertToUtf32(text, i);   // a surrogate pair is one code point; i is at a valid pair here
            if (cp == '\n') sb.Append("\\n");
            else if (cp == '\r') sb.Append("\\r");
            else if (cp == '\t') sb.Append("\\t");
            else if (cp <= 0xFFFF) sb.Append("\\u").Append(cp.ToString("x4", CultureInfo.InvariantCulture));
            else sb.Append("\\U").Append(cp.ToString("x8", CultureInfo.InvariantCulture));
            i += width;
        }
        return sb.ToString();
    }

    /// <summary>A control character, a format character (bidi marks, zero-width characters, U+FEFF) or a line or
    /// paragraph separator.</summary>
    public static bool IsRaw(char ch) => IsRawCategory(CharUnicodeInfo.GetUnicodeCategory(ch));

    static bool IsRawCategory(UnicodeCategory c) =>
        c is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    /// <summary>Whether the code point at <paramref name="i"/> is one to escape; <paramref name="width"/> is its length
    /// in chars (2 for a surrogate pair, such as the tag characters U+E0001..U+E007F; 1 for anything else, a lone
    /// surrogate included).</summary>
    static bool IsRaw(string s, int i, out int width)
    {
        width = char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? 2 : 1;
        return IsRawCategory(width == 2 ? CharUnicodeInfo.GetUnicodeCategory(s, i) : CharUnicodeInfo.GetUnicodeCategory(s[i]));
    }

    /// <summary>A writer that escapes everything written to it with <see cref="OneLine"/>; only its own WriteLine
    /// ends a line. The command line puts one in front of the console's output and error streams and the log file.</summary>
    public sealed class Writer(TextWriter inner) : TextWriter
    {
        public override Encoding Encoding => inner.Encoding;
        public override IFormatProvider FormatProvider => inner.FormatProvider;
        public override void Write(char value)
        {
            if (IsRaw(value)) inner.Write(OneLine(value.ToString()));
            else inner.Write(value);
        }
        public override void Write(string? value) => inner.Write(OneLine(value));
        public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));
        public override void WriteLine() => inner.WriteLine();
        public override void WriteLine(string? value) => inner.WriteLine(OneLine(value));
        public override void Flush() => inner.Flush();

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
