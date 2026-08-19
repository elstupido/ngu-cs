using System.Numerics;

namespace Ngu;

/// <summary>
/// Prestige: what the player has unlocked, and what unlocking costs.
/// </summary>
/// <remarks>
/// <para>The game's one piece of long-term progression. Once the number reaches
/// <see cref="Threshold"/> the player may prestige: the number goes back to 1 —
/// one, not zero, because growth is <c>v += v / n</c> and a zero would sit at
/// zero forever — and they earn the right to unlock one locked skin. The skins
/// are the whole reward. Prestige grants no multiplier and bends no curve; the
/// pace of this game belongs to <see cref="Pacing"/> and nothing else moves it.</para>
///
/// <para>The unlock is banked as a <see cref="Credits">credit</see> rather than
/// granted at the moment of prestige, so closing the picker without choosing —
/// or prestiging with every skin already owned — loses nothing. A credit with
/// nothing to spend it on simply waits for a skin that does not exist yet.</para>
/// </remarks>
internal sealed class Progression
{
    /// <summary>Decades in the threshold: a Decillion is 10^33.</summary>
    public const int ThresholdDecades = 33;

    /// <summary>
    /// Where the prestige option opens up.
    /// </summary>
    /// <remarks>
    /// About five and a half hours of Normal on the current curve — an afternoon
    /// per skin, and the full set a few weeks of the widget being left to run.
    /// Held as a value rather than a bit-length estimate, so the option appears
    /// at exactly the number the menu names and not a sixth of a decade to
    /// either side of it.
    /// </remarks>
    public static readonly BigInteger Threshold = BigInteger.Pow(10, ThresholdDecades);

    /// <summary>"Decillion" — derived from the same constant the check uses,
    /// so the menu cannot drift from the arithmetic.</summary>
    public static string ThresholdName => Naming.Tier(ThresholdDecades / 3);

    /// <summary>
    /// What a fresh game starts with: every type skin, and five of the art sets
    /// to lead with. Everything else is earned.
    /// </summary>
    /// <remarks>
    /// Cactus is not optional here — it is <see cref="Palette.Default"/> and the
    /// fallback for any skin name a save gets wrong, so locking it would mean
    /// falling back to something the player cannot wear.
    /// </remarks>
    private static readonly string[] Starters =
    [
        "Cactus", "Ember", "Kitten", "Disco", "Cosmos",
        "Dark", "Light", "Basic", "Festive",
    ];

    private readonly HashSet<string> _unlocked;

    /// <summary>How many times the number has been put back to 1.</summary>
    public int Prestiges { get; private set; }

    /// <summary>Unlocks earned by prestiging and not yet spent.</summary>
    public int Credits { get; private set; }

    private Progression(HashSet<string> unlocked, int prestiges, int credits)
    {
        _unlocked = unlocked;
        Prestiges = prestiges;
        Credits = credits;
    }

    /// <summary>
    /// The progression a save describes — or a fresh one, when there is no save.
    /// </summary>
    /// <remarks>
    /// The starter set is unioned in rather than trusted to be present, and the
    /// skin currently in use is kept whatever the list says. Between them those
    /// two rules are the entire migration story: a save from before prestige
    /// existed carries no list at all, and comes out owning the starters plus
    /// whatever it was already wearing — nobody loads into a widget that has
    /// locked them out of their own choice.
    /// </remarks>
    public static Progression Restore(Save? save, string? currentSkin)
    {
        var unlocked = new HashSet<string>(Starters, StringComparer.Ordinal);

        foreach (var name in save?.Unlocked ?? [])
        {
            if (!string.IsNullOrEmpty(name))
            {
                unlocked.Add(name);
            }
        }

        if (!string.IsNullOrEmpty(currentSkin))
        {
            unlocked.Add(currentSkin);
        }

        return new Progression(
            unlocked,
            Math.Max(0, save?.Prestiges ?? 0),
            Math.Max(0, save?.Credits ?? 0));
    }

    public bool IsUnlocked(Palette palette) => _unlocked.Contains(palette.Name);

    /// <summary>The skins still to be earned, in menu order.</summary>
    public IReadOnlyList<Palette> Locked =>
        Palette.All.Where(p => !_unlocked.Contains(p.Name)).ToArray();

    /// <summary>
    /// The unlocked names as the save stores them. Sorted, so two saves of the
    /// same state are the same bytes rather than whatever order the set fell in.
    /// </summary>
    public string[] UnlockedNames => _unlocked.Order(StringComparer.Ordinal).ToArray();

    /// <summary>Has the number arrived at the threshold?</summary>
    public static bool Ready(BigInteger value) => value >= Threshold;

    /// <summary>Count the reset. The unlock it earns is banked as a credit.</summary>
    public void Prestige()
    {
        Prestiges++;
        Credits++;
    }

    /// <summary>
    /// Spend a credit on <paramref name="palette"/>. False when there is no
    /// credit to spend or the skin is already owned — either way, nothing moved.
    /// </summary>
    public bool Unlock(Palette palette)
    {
        if (Credits <= 0 || !_unlocked.Add(palette.Name))
        {
            return false;
        }

        Credits--;
        return true;
    }
}
