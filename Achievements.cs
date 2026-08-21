namespace Ngu;

/// <summary>
/// Everything the game will stop and mention: the twelve, in the order they
/// are met.
/// </summary>
/// <remarks>
/// <para><b>To add an achievement, add one entry to <see cref="All"/>.</b> The
/// gallery, the counting and the art loading all read from that array — the
/// shape <see cref="Palette.All"/> and <see cref="Difficulty.All"/> already
/// establish.</para>
///
/// <para>The numbering is fixed and load-bearing: it is the numeral on the
/// Steam icon, and the order is roughly the order they are met, which makes
/// the icon set read as a ramp. Ids are both the save key and the Steam API
/// name, so there is no mapping table to keep in step, and Steam API names are
/// immutable in practice — these are the names forever.</para>
///
/// <para>Every predicate reads a <see cref="Tally"/> and nothing else. That is
/// what lets the gallery show honest state today without a save migration:
/// eleven of the twelve are already answerable from what the save has always
/// stored, and the twelfth is waiting on a toast that does not exist yet.</para>
/// </remarks>
internal sealed record Achievement
{
    /// <summary>Save key and Steam API name at once. Never changes.</summary>
    public required string Id { get; init; }

    /// <summary>The numeral on the icon, 1 to 12.</summary>
    public required int Number { get; init; }

    public required string Name { get; init; }

    /// <summary>Community-facing and localisable. Dry, specific, never congratulatory.</summary>
    public required string Description { get; init; }

    /// <summary>Has this been met? Reads the tally and nothing else.</summary>
    public required Func<Tally, bool> Met { get; init; }

    /// <summary>
    /// Does earning this pay a prestige credit — one skin's worth?
    /// </summary>
    /// <remarks>
    /// Eight of the twelve do. The four that do not are held to two rules: do
    /// not pay twice for one action (<i>Back to One</i> fires on the prestige
    /// that already paid, and <i>Seven Figures</i> lands on the first rung of
    /// the prestige ladder), and do not pay skins for collecting skins.
    /// </remarks>
    public bool Credit { get; init; }

    /// <summary>Kept off the board until it is earned.</summary>
    public bool Hidden { get; init; }

    /// <summary>
    /// Folder-free art stem under <c>Assets/Achievements</c>, or null to draw
    /// the numeral as type.
    /// </summary>
    /// <remarks>
    /// A missing picture degrades to the numeral, one entry at a time, exactly
    /// as a half-finished digit set degrades to type. So the art can be
    /// dropped in one achievement at a time and nothing waits on the rest.
    /// </remarks>
    public string? Art { get; init; }

    // ========================================================================
    //  The twelve. Add yours here and it appears in the gallery.
    // ========================================================================

    public static readonly IReadOnlyList<Achievement> All =
    [
        new Achievement
        {
            Id = "ACH_TEN_THOUSAND", Number = 1, Credit = true,
            Name = "Ten Thousand",
            Description = "The number reached ten thousand. It seemed worth mentioning.",
            Met = t => t.HighestDecades >= 4,
            Art = "ACH_TEN_THOUSAND",
        },

        // The only one that cannot be answered from the save as it stands: it
        // needs a toast to click, and there is no toast yet. It reads unearned
        // until there is, which is honest rather than broken.
        new Achievement
        {
            Id = "ACH_CLICKED", Number = 2, Credit = true, Hidden = true,
            Name = "Achievement Unlocked",
            Description = "You clicked an achievement. This is also an achievement.",
            Met = t => t.Clicked,
            Art = "ACH_CLICKED",
        },

        new Achievement
        {
            Id = "ACH_MILLION", Number = 3,
            Name = "Seven Figures",
            Description = "A Million. The first number anyone brags about.",
            Met = t => t.HighestDecades >= 6,
            Art = "ACH_MILLION",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_1", Number = 4,
            Name = "Back to One",
            Description = "You gave the number back and started again.",
            Met = t => t.Prestiges >= 1,
            Art = "ACH_PRESTIGE_1",
        },

        new Achievement
        {
            Id = "ACH_DECILLION", Number = 5, Credit = true,
            Name = "Decillion",
            Description = "Thirty-three zeroes, and the pace has not finished quickening.",
            Met = t => t.HighestDecades >= 33,
            Art = "ACH_DECILLION",
        },

        new Achievement
        {
            Id = "ACH_GOOGOL", Number = 6, Credit = true,
            Name = "Googol",
            Description = "Ten to the hundredth, named by a mathematician's nine-year-old "
                        + "nephew. This system does not have a word for it; it reads as ten "
                        + "duotrigintillion.",
            Met = t => t.HighestDecades >= 100,
            Art = "ACH_GOOGOL",
        },

        new Achievement
        {
            Id = "ACH_CENTILLION", Number = 7, Credit = true,
            Name = "Centillion",
            Description = "Three hundred and three zeroes, at the fastest the game ever runs.",
            Met = t => t.HighestDecades >= 303,
            Art = "ACH_CENTILLION",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_10", Number = 8, Credit = true,
            Name = "Ten Times Over",
            Description = "Ten resets, and ten climbs back.",
            Met = t => t.Prestiges >= 10,
            Art = "ACH_PRESTIGE_10",
        },

        new Achievement
        {
            Id = "ACH_MILEAGE", Number = 9, Credit = true,
            Name = "Mileage",
            Description = "A thousand decades on the odometer that never resets.",
            Met = t => t.TotalDecades >= 1000,
            Art = "ACH_MILEAGE",
        },

        new Achievement
        {
            Id = "ACH_SKINS_25", Number = 10,
            Name = "Half Dressed",
            Description = "Twenty-five skins earned.",
            Met = t => t.Skins >= 25,
            Art = "ACH_SKINS_25",
        },

        new Achievement
        {
            Id = "ACH_MILLINILLION", Number = 11, Credit = true,
            Name = "Millinillion",
            Description = "Where the names begin composing themselves out of other names.",
            Met = t => t.HighestDecades >= 3003,
            Art = "ACH_MILLINILLION",
        },

        // Measured against the roster live rather than a fixed number, because
        // the roster grows most weeks and a frozen threshold would quietly
        // stop meaning "all".
        new Achievement
        {
            Id = "ACH_SKINS_ALL", Number = 12,
            Name = "The Whole Wardrobe",
            Description = "Every skin in the game. Nothing left to unlock.",
            Met = t => t.SkinsTotal > 0 && t.Skins >= t.SkinsTotal,
            Art = "ACH_SKINS_ALL",
        },
    ];

    /// <summary>How many of the twelve the tally has met.</summary>
    public static int Earned(Tally tally) => All.Count(a => a.Met(tally));
}

/// <summary>
/// The numbers every predicate is allowed to read. One struct, so a predicate
/// cannot quietly reach for game state that is not the player's progress.
/// </summary>
/// <remarks>
/// <see cref="HighestDecades"/> is the high-water mark of <i>the number</i> and
/// prestige puts the number back to 1, so the deep magnitudes are a genuine
/// strategic choice: prestige for skins, or hold for a Googol. Do not
/// "fix" that by measuring those against the odometer — it would collapse the
/// two paths into one and delete the only real decision the game contains.
/// </remarks>
internal readonly record struct Tally(
    int HighestDecades,
    int Prestiges,
    int TotalDecades,
    int Skins,
    int SkinsTotal,
    bool Clicked);
