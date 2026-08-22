using System.Numerics;

namespace Ngu;

/// <summary>
/// Prestige: what the player has unlocked, and what unlocking costs.
/// </summary>
/// <remarks>
/// <para>The game's one piece of long-term progression. Once the number reaches
/// the next rung of the <see cref="Ladder"/> the player may prestige: the
/// number goes back to 1 — one, not zero, because growth is <c>v += v / n</c>
/// and a zero would sit at zero forever — and they earn the right to unlock one
/// locked skin. The skins are the whole reward. Prestige grants no multiplier
/// and bends no curve; the pace of this game belongs to <see cref="Pacing"/>
/// and nothing else moves it.</para>
///
/// <para>The unlock is banked as a <see cref="Credits">credit</see> rather than
/// granted at the moment of prestige, so closing the picker without choosing —
/// or prestiging with every skin already owned — loses nothing. A credit with
/// nothing to spend it on simply waits for a skin that does not exist yet.</para>
/// </remarks>
internal sealed class Progression
{
    /// <summary>
    /// The prestige thresholds, in decades, by how many prestiges are already
    /// behind the player: a Million first, a hundred Billion second, and a
    /// Decillion for the third and every one after.
    /// </summary>
    /// <remarks>
    /// A ramp rather than a flat gate. On Normal the first unlock lands in
    /// about an hour, the second inside an afternoon, and only then does the
    /// game settle into the five-and-a-half-hour rhythm — a player meets the
    /// picker on day one instead of after a full working day of widget.
    /// </remarks>
    private static readonly int[] Ladder = [6, 11, 33];

    /// <summary>Decades in the next threshold — this player's current rung.</summary>
    public int ThresholdDecades => Ladder[Math.Min(Prestiges, Ladder.Length - 1)];

    /// <summary>
    /// Where the prestige option opens up next.
    /// </summary>
    /// <remarks>
    /// Held as a value rather than a bit-length estimate, so the option appears
    /// at exactly the number the star's menu names and not a sixth of a decade
    /// to either side of it.
    /// </remarks>
    public BigInteger Threshold => BigInteger.Pow(10, ThresholdDecades);

    /// <summary>
    /// The ladder's last rung, which every prestige from the third repeats.
    /// </summary>
    /// <remarks>
    /// Also the rung every save from before the ladder existed prestiged
    /// against, which is why the odometer's healing arithmetic wants it by
    /// name rather than asking for the current rung.
    /// </remarks>
    public static readonly BigInteger SteadyThreshold = BigInteger.Pow(10, Ladder[^1]);

    /// <summary>
    /// "Million", "100 Billion", "Decillion" — derived from the same rung the
    /// check uses, so the star's menu cannot drift from the arithmetic. The
    /// mantissa only appears when the rung is not a power of a thousand, since
    /// "1 Million" is not how anyone says Million.
    /// </summary>
    public string ThresholdName
    {
        get
        {
            var name = Naming.Tier(ThresholdDecades / 3);
            var over = ThresholdDecades % 3;
            return over == 0 ? name : $"{BigInteger.Pow(10, over)} {name}";
        }
    }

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
    private readonly HashSet<string> _earned;

    /// <summary>How many times the number has been put back to 1.</summary>
    public int Prestiges { get; private set; }

    /// <summary>Unlocks earned by prestiging and not yet spent.</summary>
    public int Credits { get; private set; }

    private Progression(
        HashSet<string> unlocked, HashSet<string> earned, int prestiges, int credits)
    {
        _unlocked = unlocked;
        _earned = earned;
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

        // No achievements in the save reads as "none earned yet", and the
        // reconcile pass then awards whatever this player has in fact already
        // done. That is also how an achievement added after launch reaches
        // someone who met its condition months ago.
        var earned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in save?.Earned ?? [])
        {
            if (!string.IsNullOrEmpty(id))
            {
                earned.Add(id);
            }
        }

        return new Progression(
            unlocked,
            earned,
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

    /// <summary>How many skins were gone and got, rather than handed over.</summary>
    /// <remarks>
    /// The starter set is nine, so a count of everything unlocked says nine
    /// before the player has done anything at all -- which is how
    /// <i>Skinwalker</i> used to fire on the first frame of a new game, for
    /// skins nobody chose. Measured against <see cref="Starters"/> rather than
    /// against a remembered number, so adding a starter moves this too.
    /// </remarks>
    public int EarnedSkins => _unlocked.Count(name => !Starters.Contains(name));

    /// <summary>Has this achievement been earned and paid for?</summary>
    public bool IsEarned(Achievement achievement) => _earned.Contains(achievement.Id);

    /// <summary>What the save should store. Sorted, so the file does not churn.</summary>
    public string[] EarnedIds => _earned.Order(StringComparer.Ordinal).ToArray();

    /// <summary>How many of the twelve are in hand.</summary>
    public int EarnedCount => _earned.Count;

    /// <summary>
    /// Record an achievement as earned, paying its credit if it carries one.
    /// False when it was already earned -- either way, nothing moved.
    /// </summary>
    /// <remarks>
    /// <para>The single grantor. An achievement's credit arrives exactly as a
    /// prestige's does, which is what makes the star light the same way, the
    /// picker open the same way, and an unspendable credit bank the same way.
    /// There is no second economy.</para>
    ///
    /// <para>Idempotent on purpose: the reconcile pass runs over the whole
    /// list on load and again on the stats tick, so this is called far more
    /// often than it does anything.</para>
    /// </remarks>
    public bool Award(Achievement achievement)
    {
        if (!_earned.Add(achievement.Id))
        {
            return false;
        }

        if (achievement.Credit)
        {
            Credits++;
        }

        // A skin that names this achievement arrives now, and arrives owned
        // rather than as another credit to spend -- it was never for sale.
        foreach (var palette in Palette.All)
        {
            if (palette.Award == achievement.Id)
            {
                _unlocked.Add(palette.Name);
            }
        }

        return true;
    }

    /// <summary>Has the number arrived at this player's next threshold?</summary>
    public bool Ready(BigInteger value) => value >= Threshold;

    /// <summary>Count the reset. The unlock it earns is banked as a credit.</summary>
    public void Prestige()
    {
        Prestiges++;
        Credits++;
    }

    /// <summary>
    /// Unlock everything at once. The development back door's half of the work —
    /// see the key chord in MainWindow — not a part of play.
    /// </summary>
    /// <remarks>
    /// Only ever grants: prestiges and banked credits are left exactly as they
    /// were, so a credit already earned still waits for whatever skin does not
    /// exist yet.
    /// </remarks>
    public void UnlockAll()
    {
        foreach (var palette in Palette.All)
        {
            _unlocked.Add(palette.Name);
        }
    }

    /// <summary>
    /// Spend a credit on <paramref name="palette"/>. False when there is no
    /// credit to spend or the skin is already owned — either way, nothing moved.
    /// </summary>
    public bool Unlock(Palette palette)
    {
        // Some skins are earned and not sold. A credit cannot open one, and
        // spending one here would take the credit and give nothing back.
        if (palette.Award is not null)
        {
            return false;
        }

        if (Credits <= 0 || !_unlocked.Add(palette.Name))
        {
            return false;
        }

        Credits--;
        return true;
    }
}
