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
        while (first < text.Length && !IsRaw(text[first])) first++;
        if (first == text.Length) return text;
        var sb = new StringBuilder(text.Length + 16).Append(text, 0, first);
        for (int i = first; i < text.Length; i++)
        {
            char ch = text[i];
            if (!IsRaw(ch)) sb.Append(ch);
            else if (ch == '\n') sb.Append("\\n");
            else if (ch == '\r') sb.Append("\\r");
            else if (ch == '\t') sb.Append("\\t");
            else sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    /// <summary>A control character, a format character (bidi marks, zero-width characters, U+FEFF) or a line or
    /// paragraph separator.</summary>
    public static bool IsRaw(char ch) =>
        CharUnicodeInfo.GetUnicodeCategory(ch) is UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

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
