using System.Numerics;
using Ngu;

namespace Ngu.NamingTour;

/// <summary>
/// A guided tour of every naming system the display speaks, printed straight
/// off <see cref="Naming.Summarise"/>. For reviewing what the magnitude row
/// will actually say — the rungs of each ladder, the seams where a finite
/// ladder hands over to Conway–Wechsler, and the googol outranking them all.
/// Run with <c>dotnet run --project tools\NamingTour</c>.
/// </summary>
internal static class Program
{
    private static void Main()
    {
        Section("THE GOOGOL WINDOW — named beats generated (short scale shown)");
        Console.WriteLine("  The wound this started with: 10^100 used to read as ten");
        Console.WriteLine("  duotrigintillion. Watch the ladder hand over and take back:");
        Console.WriteLine();
        foreach (var (value, note) in new (BigInteger, string)[]
        {
            (Pow(99), "the tier before"),
            (Pow(99) * 5, ""),
            (Pow(100), "the crossing"),
            (Pow(100) * 42, ""),
            (Pow(102), "third googol decade"),
            (Pow(102) * 9, "a hair before the edge"),
            (Pow(103), "the ladder takes back over, mid-tier"),
            (Pow(104), ""),
        })
        {
            Row(value, Notation.Short, note);
        }

        Section("LONG SCALE — the continent's ladder, -illiards interleaved");
        Console.WriteLine("  Billion is 10^12 here, exactly as recorded in the registry's");
        Console.WriteLine("  most famous conflict. Unbounded, like the short scale.");
        Console.WriteLine();
        foreach (var (value, note) in new (BigInteger, string)[]
        {
            (Pow(6), "same in both scales"),
            (Pow(9), "short scale calls this billion"),
            (Pow(12), "THE conflict: billion = 10^12"),
            (Pow(15), ""),
            (Pow(18), "short scale calls this quintillion"),
            (Pow(21), ""),
            (Pow(100), "the googol outranks every system"),
            (Pow(303), "short-scale centillion reads differently here"),
            (Pow(600), "the long-scale centillion"),
        })
        {
            Row(value, Notation.Long, note);
        }

        Section("INDIAN — lakh and crore, two decades a rung");
        Console.WriteLine("  The ladder of the subcontinent, mahashankh its last word,");
        Console.WriteLine("  and Conway-Wechsler waiting at 10^21 without a seam.");
        Console.WriteLine();
        foreach (var (value, note) in new (BigInteger, string)[]
        {
            (12345, ""),
            (Pow(5), "1,00,000 — the lakh"),
            (Pow(6) * 5, "5 million, as India says it"),
            (Pow(7), "the crore"),
            (Pow(9), "arab, where short scale says billion"),
            (Pow(11), ""),
            (Pow(13), ""),
            (Pow(15), ""),
            (Pow(17), ""),
            (Pow(19), "the top of the ladder"),
            (Pow(21), "the seam: the generator takes over exactly"),
            (Pow(100), "googol, in every tongue"),
        })
        {
            Row(value, Notation.Indian, note);
        }

        Section("MYRIAD — the East Asian ladder, four decades a rung");
        Console.WriteLine("  Japanese readings, man to muryoutaisuu — the Buddhist");
        Console.WriteLine("  'immeasurable large number' at 10^68. No word below 10^4,");
        Console.WriteLine("  so the digits stay raw where the system stays silent.");
        Console.WriteLine();
        foreach (var (value, note) in new (BigInteger, string)[]
        {
            (5000, "raw: the system has no word yet"),
            (Pow(4), "man, the myriad itself"),
            (Pow(8), "oku — a hundred million is one word"),
            (Pow(12) * 12 / 10, "Japan's 1.2 trillion"),
            (Pow(16), "kei"),
            (Pow(20), ""),
            (Pow(11) * 5, "the mantissa runs to 9999 here"),
            (Pow(52), "gougasha: the sands of the Ganges"),
            (Pow(56), "asougi, from asamkhyeya — 'innumerable'"),
            (Pow(60), "nayuta"),
            (Pow(64), "fukashigi — 'unthinkable'"),
            (Pow(68), "muryoutaisuu, the ladder's summit"),
            (Pow(72), "the seam: the generator, mid-stride"),
        })
        {
            Row(value, Notation.Myriad, note);
        }

        Section("SI PREFIXES — kilo to quetta, the 2022 additions included");
        Console.WriteLine("  Science's ladder ends at 10^30; a decillion is waiting.");
        Console.WriteLine();
        foreach (var (value, note) in new (BigInteger, string)[]
        {
            (Pow(3), ""),
            (Pow(6), ""),
            (Pow(9), ""),
            (Pow(12), ""),
            (Pow(18), ""),
            (Pow(24), "yotta, the old ceiling"),
            (Pow(27), "ronna, added 2022"),
            (Pow(30), "quetta, the last prefix there is"),
            (Pow(32) * 9, "the top of the last rung"),
            (Pow(33), "the seam: SI runs out, the generator does not"),
        })
        {
            Row(value, Notation.Si, note);
        }

        Section("ONE NUMBER, FIVE TONGUES — the same value across every system");
        foreach (var (value, note) in new (BigInteger, string)[]
        {
            (Pow(9), "the billion quarrel, live"),
            (Pow(12), ""),
            (Pow(19), ""),
            (Pow(30), ""),
            (Pow(68), ""),
            (Pow(100), "and the googol, which every system yields to"),
        })
        {
            Console.WriteLine($"  10^{Exponent(value),-4} {note}");
            foreach (var notation in Enum.GetValues<Notation>())
            {
                var (m, magnitude) = Naming.Summarise(value, 4, 10, notation);
                Console.WriteLine($"      {notation,-7} {(m + " " + magnitude).Trim()}");
            }
            Console.WriteLine();
        }

        Console.WriteLine("  In the game: the 10ˣ icon in the title bar. The display re-reads on the");
        Console.WriteLine("  next frame; the number itself never changes, only its tongue.");
    }

    private static BigInteger Pow(int exponent) => BigInteger.Pow(10, exponent);

    private static int Exponent(BigInteger value) => (int)Math.Round(BigInteger.Log10(value));

    private static void Row(BigInteger value, Notation notation, string note)
    {
        var (mantissa, magnitude) = Naming.Summarise(value, 4, 10, notation);
        var reading = (mantissa + " " + magnitude).Trim();
        var at = $"10^{BigInteger.Log10(value):0.##}";
        Console.WriteLine($"  {at,-9} {reading,-28} {(note.Length > 0 ? "· " + note : "")}");
    }

    private static void Section(string title)
    {
        Console.WriteLine();
        Console.WriteLine(new string('─', 68));
        Console.WriteLine($"  {title}");
        Console.WriteLine(new string('─', 68));
        Console.WriteLine();
    }
}
