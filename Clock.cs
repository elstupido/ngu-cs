using System.Globalization;

namespace Ngu;

/// <summary>
/// The current time, composed for the digit display.
/// </summary>
/// <remarks>
/// <para>Always decimal, whatever base the skin counts in. A clock is read
/// against every other clock in the player's life, and sixteen minutes past the
/// hour in hexadecimal is a puzzle rather than a time. Every art set carries
/// 0 to 9 whatever its radix, so the pictures still do the drawing.</para>
///
/// <para>Twelve or twenty-four hours follows Windows, read off the short time
/// pattern the way the taskbar's own clock is driven: a lowercase <c>h</c>
/// anywhere in the pattern is the twelve-hour clock. Twelve-hour time drops the
/// leading zero — "9:41", as a watch face would have it — and hands the half of
/// the day out separately, spelled out for the quiet row under the digits.
/// Twenty-four keeps the zero and needs no label.</para>
///
/// <para>The pattern is read once, at first use. Changing the system time
/// format mid-run waits for a relaunch to be noticed — a trade for not
/// re-parsing the pattern sixty times a second, made cheap by how rarely anyone
/// changes a format they look at all day.</para>
/// </remarks>
internal static class Clock
{
    private static readonly bool TwelveHour;

    static Clock()
    {
        var format = CultureInfo.CurrentCulture.DateTimeFormat;
        TwelveHour = Unquoted(format.ShortTimePattern).Contains('h');
    }

    /// <summary>
    /// The halves of the day, spelled out.
    /// </summary>
    /// <remarks>
    /// The words rather than the culture's own designator, which is only ever
    /// the abbreviation — .NET carries "AM" and "PM" and has nothing longer to
    /// offer. Capitals to sit in the magnitude row, which is where the number's
    /// own QUINTILLION goes and speaks the same way.
    ///
    /// Latin, and therefore not translated. The row is a label on a clock, not
    /// prose, and these are the words the abbreviation everyone already reads
    /// actually stands for.
    /// </remarks>
    private const string Morning = "ANTE MERIDIEM";
    private const string Evening = "POST MERIDIEM";

    /// <summary>
    /// The pattern with its quoted literals removed.
    /// </summary>
    /// <remarks>
    /// Needed because some twenty-four-hour locales spell the pattern with a
    /// literal aitch — French Canada writes <c>HH 'h' mm</c> — and reading that
    /// <c>h</c> as the twelve-hour specifier would hand exactly those users a
    /// clock that disagrees with their taskbar.
    /// </remarks>
    private static string Unquoted(string pattern)
    {
        var text = new System.Text.StringBuilder(pattern.Length);
        var quoted = false;
        foreach (var c in pattern)
        {
            if (c == '\'')
            {
                quoted = !quoted;
            }
            else if (!quoted)
            {
                text.Append(c);
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// The time as digits for the big row, and the label — which half of the day,
    /// or nothing — for the small one.
    /// </summary>
    public static (string Digits, string Label) Compose(DateTime now, bool seconds)
    {
        // Hours 1 to 12, never 0: midnight and noon are both twelve o'clock.
        var digits = TwelveHour
            ? $"{(now.Hour + 11) % 12 + 1}:{now.Minute:00}"
            : $"{now.Hour:00}:{now.Minute:00}";

        if (seconds)
        {
            digits += $":{now.Second:00}";
        }

        return (digits, TwelveHour ? now.Hour < 12 ? Morning : Evening : string.Empty);
    }
}
