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
    /// ends a line. The command line puts one in front of the console's output and error streams and the log file.
    /// A write that ends in the first half of a surrogate pair keeps that half until the next write, so a pair split
    /// between two writes (char by char, or at a StringBuilder chunk edge) is checked as one code point.</summary>
    public sealed class Writer(TextWriter inner) : TextWriter
    {
        char? pending;

        public override Encoding Encoding => inner.Encoding;
        public override IFormatProvider FormatProvider => inner.FormatProvider;

        /// <summary>The held half (if any) in front of <paramref name="value"/>.</summary>
        string Take(string? value)
        {
            if (pending is not char high) return value ?? "";
            pending = null;
            return high + (value ?? "");
        }

        /// <summary><see cref="OneLine"/>, and the signs that an old console code page writes as a control byte are escaped
        /// too: 437, the usual one in the USA, turns a note (U+266A) into a carriage return.</summary>
        string Safe(string s)
        {
            s = OneLine(s);
            if (Encoding.CodePage is 65001 or 1200 || !s.Any(IsControlByte)) return s;
            return string.Concat(s.Select(c => IsControlByte(c) ? $"\\u{(int)c:x4}" : c.ToString()));
        }

        bool IsControlByte(char c) => c > 0x7F && !char.IsSurrogate(c) && Encoding.GetBytes([c]) is [< 0x20 or 0x7F];

        public override void Write(char value) => Write(value.ToString());
        public override void Write(string? value)
        {
            string s = Take(value);
            if (s.Length > 0 && char.IsHighSurrogate(s[^1])) { pending = s[^1]; s = s[..^1]; }
            if (s.Length > 0) inner.Write(Safe(s));
        }
        public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));
        public override void WriteLine() => inner.WriteLine(Safe(Take(null)));
        public override void WriteLine(string? value) => inner.WriteLine(Safe(Take(value)));
        public override void Flush() => inner.Flush();   // a held half stays held: the next write may complete it

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (pending != null) inner.Write(Safe(Take(null)));
                inner.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
