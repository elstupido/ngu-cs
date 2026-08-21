namespace Ngu;

/// <summary>
/// Everything the game will stop and mention: the fifty, in the order they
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
/// all but one are already answerable from what the save has always
/// stored, and the last is waiting on a toast that does not exist yet.</para>
/// </remarks>
internal sealed record Achievement
{
    /// <summary>Save key and Steam API name at once. Never changes.</summary>
    public required string Id { get; init; }

    /// <summary>The numeral on the icon, 1 to 50.</summary>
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
    /// Thirty of the fifty do. The rest are held to two rules: do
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
    //  The fifty. Add yours here and it appears in the gallery.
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
            Id = "ACH_LAKH", Number = 3,
            Name = "Lakh",
            Description = "A hundred thousand, and the first rung with a name of its own in South "
                        + "Asia rather than a comma.",
            Met = t => t.HighestDecades >= 5,
            Art = "ACH_LAKH",
        },

        new Achievement
        {
            Id = "ACH_MILLION", Number = 4,
            Name = "Seven Figures",
            Description = "A Million. The first number anyone brags about.",
            Met = t => t.HighestDecades >= 6,
            Art = "ACH_MILLION",
        },

        new Achievement
        {
            Id = "ACH_CRORE", Number = 5, Credit = true,
            Name = "Crore",
            Description = "Ten million. A hundred lakh, counted the way most of the world's "
                        + "arithmetic actually groups it.",
            Met = t => t.HighestDecades >= 7,
            Art = "ACH_CRORE",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_1", Number = 6,
            Name = "Back to One",
            Description = "You gave the number back and started again.",
            Met = t => t.Prestiges >= 1,
            Art = "ACH_PRESTIGE_1",
        },

        new Achievement
        {
            Id = "ACH_SKINS_5", Number = 7, Credit = true,
            Name = "Skinwalker",
            Description = "Five skins. Enough to have a favourite and be wrong about it.",
            Met = t => t.Skins >= 5,
            Art = "ACH_SKINS_5",
        },

        new Achievement
        {
            Id = "ACH_BILLION", Number = 8,
            Name = "Billion",
            Description = "Nine zeroes here. Twelve in most of Europe, and in Britain until 1974 - "
                        + "the same word, two numbers, and nobody is wrong.",
            Met = t => t.HighestDecades >= 9,
            Art = "ACH_BILLION",
        },

        new Achievement
        {
            Id = "ACH_TRILLION", Number = 9, Credit = true,
            Name = "Trillion",
            Description = "Twelve zeroes. Also, elsewhere, a billion.",
            Met = t => t.HighestDecades >= 12,
            Art = "ACH_TRILLION",
        },

        new Achievement
        {
            Id = "ACH_QUADRILLION", Number = 10,
            Name = "Quadrillion",
            Description = "Fifteen zeroes, and past every number a national debt has ever needed.",
            Met = t => t.HighestDecades >= 15,
            Art = "ACH_QUADRILLION",
        },

        new Achievement
        {
            Id = "ACH_QUINTILLION", Number = 11, Credit = true,
            Name = "Quintillion",
            Description = "Eighteen zeroes. Grains of sand on Earth, give or take an order of "
                        + "magnitude.",
            Met = t => t.HighestDecades >= 18,
            Art = "ACH_QUINTILLION",
        },

        new Achievement
        {
            Id = "ACH_SEXTILLION", Number = 12,
            Name = "Sextillion",
            Description = "Twenty-one zeroes, where the SI prefixes start running out of enthusiasm - "
                        + "zetta, and only one left after it.",
            Met = t => t.HighestDecades >= 21,
            Art = "ACH_SEXTILLION",
        },

        new Achievement
        {
            Id = "ACH_AVOGADRO", Number = 13, Credit = true,
            Name = "Avogadro",
            Description = "Six hundred and two sextillion, and exact by definition since 2019. There "
                        + "is no such thing as three of them.",
            Met = t => t.HighestDecades >= 23,
            Art = "ACH_AVOGADRO",
        },

        new Achievement
        {
            Id = "ACH_YOTTA", Number = 14,
            Name = "Yotta",
            Description = "Twenty-four zeroes, and for forty years the largest prefix the metric "
                        + "system had.",
            Met = t => t.HighestDecades >= 24,
            Art = "ACH_YOTTA",
        },

        new Achievement
        {
            Id = "ACH_RONNA", Number = 15, Credit = true,
            Name = "Ronna",
            Description = "Twenty-seven zeroes. A prefix younger than most of the people reading it - "
                        + "ronna was ratified in 2022.",
            Met = t => t.HighestDecades >= 27,
            Art = "ACH_RONNA",
        },

        new Achievement
        {
            Id = "ACH_QUETTA", Number = 16,
            Name = "Quetta",
            Description = "Thirty zeroes, and the end of the metric system. Past here the number is "
                        + "on its own.",
            Met = t => t.HighestDecades >= 30,
            Art = "ACH_QUETTA",
        },

        new Achievement
        {
            Id = "ACH_DECILLION", Number = 17, Credit = true,
            Name = "Decillion",
            Description = "Thirty-three zeroes, and the pace has not finished quickening.",
            Met = t => t.HighestDecades >= 33,
            Art = "ACH_DECILLION",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_3", Number = 18, Credit = true,
            Name = "Three Times",
            Description = "Three resets. Whatever this is, it is now a habit.",
            Met = t => t.Prestiges >= 3,
            Art = "ACH_PRESTIGE_3",
        },

        new Achievement
        {
            Id = "ACH_UNDECILLION", Number = 19,
            Name = "Undecillion",
            Description = "Thirty-six zeroes. The Latin has started doing the counting.",
            Met = t => t.HighestDecades >= 36,
            Art = "ACH_UNDECILLION",
        },

        new Achievement
        {
            Id = "ACH_SKINS_10", Number = 20,
            Name = "Counting with Style",
            Description = "Ten skins owned. The number has ten ways to look at you now.",
            Met = t => t.Skins >= 10,
            Art = "ACH_SKINS_10",
        },

        new Achievement
        {
            Id = "ACH_ANSWER", Number = 21, Credit = true,
            Name = "The Answer",
            Description = "Forty-two zeroes. The widget is shaped like this number for a reason it "
                        + "declines to explain.",
            Met = t => t.HighestDecades >= 42,
            Art = "ACH_ANSWER",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_5", Number = 22, Credit = true,
            Name = "Five Times Over",
            Description = "Five resets, and five climbs back.",
            Met = t => t.Prestiges >= 5,
            Art = "ACH_PRESTIGE_5",
        },

        new Achievement
        {
            Id = "ACH_OCTILLION_48", Number = 23,
            Name = "Quindecillion",
            Description = "Forty-eight zeroes, and nothing physical left to compare it to.",
            Met = t => t.HighestDecades >= 48,
            Art = "ACH_OCTILLION_48",
        },

        new Achievement
        {
            Id = "ACH_MILEAGE_100", Number = 24, Credit = true,
            Name = "Odometer",
            Description = "A hundred decades on the total that never resets - the one number here "
                        + "prestige cannot touch.",
            Met = t => t.TotalDecades >= 100,
            Art = "ACH_MILEAGE_100",
        },

        new Achievement
        {
            Id = "ACH_VIGINTILLION", Number = 25, Credit = true,
            Name = "The Sand Reckoner",
            Description = "Sixty-three zeroes. Archimedes counted the grains of sand that would fill "
                        + "the universe and got about here, in a letter to a king, without a numeral "
                        + "system that could hold it.",
            Met = t => t.HighestDecades >= 63,
            Art = "ACH_VIGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_SKINS_ALL", Number = 26,
            Name = "The Whole Wardrobe",
            Description = "Every skin in the game. Nothing left to unlock.",
            Met = t => t.SkinsTotal > 0 && t.Skins >= t.SkinsTotal,
            Art = "ACH_SKINS_ALL",
        },

        new Achievement
        {
            Id = "ACH_EDDINGTON", Number = 27, Credit = true,
            Name = "Eddington",
            Description = "Eighty zeroes: near enough the count of protons in the observable "
                        + "universe. Eddington claimed the exact figure. He was wrong, and it did not "
                        + "matter.",
            Met = t => t.HighestDecades >= 80,
            Art = "ACH_EDDINGTON",
        },

        new Achievement
        {
            Id = "ACH_TRIGINTILLION", Number = 28,
            Name = "Trigintillion",
            Description = "Ninety-three zeroes, and the names are now assembled rather than "
                        + "remembered.",
            Met = t => t.HighestDecades >= 93,
            Art = "ACH_TRIGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_GOOGOL", Number = 29, Credit = true,
            Name = "Googol",
            Description = "Ten to the hundredth, named by a mathematician's nine-year-old nephew. "
                        + "This system does not have a word for it; it reads as ten duotrigintillion.",
            Met = t => t.HighestDecades >= 100,
            Art = "ACH_GOOGOL",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_10", Number = 30, Credit = true,
            Name = "Ten Times Over",
            Description = "Ten resets, and ten climbs back.",
            Met = t => t.Prestiges >= 10,
            Art = "ACH_PRESTIGE_10",
        },

        new Achievement
        {
            Id = "ACH_SHANNON", Number = 31, Credit = true,
            Name = "Shannon",
            Description = "A hundred and twenty zeroes: Shannon's estimate of the legal games of "
                        + "chess. More than the atoms he was made of, by forty orders of magnitude.",
            Met = t => t.HighestDecades >= 120,
            Art = "ACH_SHANNON",
        },

        new Achievement
        {
            Id = "ACH_QUINQUAGINTILLION", Number = 32,
            Name = "Quinquagintillion",
            Description = "A hundred and fifty-three zeroes. Fifty groups of three, and the name says "
                        + "so in Latin.",
            Met = t => t.HighestDecades >= 153,
            Art = "ACH_QUINQUAGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_MILEAGE", Number = 33, Credit = true,
            Name = "Mileage",
            Description = "A thousand decades on the odometer that never resets.",
            Met = t => t.TotalDecades >= 1000,
            Art = "ACH_MILEAGE",
        },

        new Achievement
        {
            Id = "ACH_SEXAGINTILLION", Number = 34,
            Name = "Sexagintillion",
            Description = "A hundred and eighty-three zeroes, and the climb is faster here than it "
                        + "was at ten thousand.",
            Met = t => t.HighestDecades >= 183,
            Art = "ACH_SEXAGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_SKINS_25", Number = 35,
            Name = "Half Dressed",
            Description = "Twenty-five skins earned.",
            Met = t => t.Skins >= 25,
            Art = "ACH_SKINS_25",
        },

        new Achievement
        {
            Id = "ACH_SEPTUAGINTILLION", Number = 36, Credit = true,
            Name = "Septuagintillion",
            Description = "Two hundred and thirteen zeroes. Seventy rungs up the Latin ladder.",
            Met = t => t.HighestDecades >= 213,
            Art = "ACH_SEPTUAGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_OCTOGINTILLION", Number = 37,
            Name = "Octogintillion",
            Description = "Two hundred and forty-three zeroes, and still short of the ladder's last "
                        + "named rung.",
            Met = t => t.HighestDecades >= 243,
            Art = "ACH_OCTOGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_NONAGINTILLION", Number = 38, Credit = true,
            Name = "Nonagintillion",
            Description = "Two hundred and seventy-three zeroes. Ninety groups, and one rung left "
                        + "before the hundred.",
            Met = t => t.HighestDecades >= 273,
            Art = "ACH_NONAGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_CENTILLION", Number = 39, Credit = true,
            Name = "Centillion",
            Description = "Three hundred and three zeroes, at the fastest the game ever runs.",
            Met = t => t.HighestDecades >= 303,
            Art = "ACH_CENTILLION",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_25", Number = 40, Credit = true,
            Name = "Twenty-Five Times",
            Description = "Twenty-five resets. The odometer is the only thing here that remembers all "
                        + "of them.",
            Met = t => t.Prestiges >= 25,
            Art = "ACH_PRESTIGE_25",
        },

        new Achievement
        {
            Id = "ACH_BEYOND_CENT", Number = 41,
            Name = "Ahead of the Curve",
            Description = "Three hundred and sixty-six zeroes: past centillion, where English simply "
                        + "stops having words and starts building them.",
            Met = t => t.HighestDecades >= 366,
            Art = "ACH_BEYOND_CENT",
        },

        new Achievement
        {
            Id = "ACH_GROWTH_SPURT", Number = 42, Credit = true,
            Name = "Growth Spurt",
            Description = "Five hundred zeroes. Each one arrived faster than the last, which is the "
                        + "only promise this game ever made.",
            Met = t => t.HighestDecades >= 500,
            Art = "ACH_GROWTH_SPURT",
        },

        new Achievement
        {
            Id = "ACH_SKINS_40", Number = 43,
            Name = "Nearly Everything",
            Description = "Forty skins. The gallery scrolls now.",
            Met = t => t.Skins >= 40,
            Art = "ACH_SKINS_40",
        },

        new Achievement
        {
            Id = "ACH_UP_AND_AWAY", Number = 44, Credit = true,
            Name = "Up Up and Away",
            Description = "Seven hundred and fifty zeroes, and no sign of the top.",
            Met = t => t.HighestDecades >= 750,
            Art = "ACH_UP_AND_AWAY",
        },

        new Achievement
        {
            Id = "ACH_PLEASE_PRESTIGE", Number = 45, Credit = true,
            Name = "Ok, Seriously, You Win. Please Prestige",
            Description = "A thousand zeroes without giving the number back. You have made your "
                        + "point.",
            Met = t => t.HighestDecades >= 1000,
            Art = "ACH_PLEASE_PRESTIGE",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_50", Number = 46, Credit = true,
            Name = "Fifty Times Over",
            Description = "Fifty resets. Fifty climbs. The star has stopped being impressed.",
            Met = t => t.Prestiges >= 50,
            Art = "ACH_PRESTIGE_50",
        },

        new Achievement
        {
            Id = "ACH_LONG_HAUL", Number = 47, Credit = true,
            Name = "The Long Haul",
            Description = "Ten thousand decades on the odometer. Whatever else this is, it is a lot "
                        + "of it.",
            Met = t => t.TotalDecades >= 10000,
            Art = "ACH_LONG_HAUL",
        },

        new Achievement
        {
            Id = "ACH_LETTERS", Number = 48,
            Name = "Letters Are the New Numbers",
            Description = "Fifteen hundred zeroes, where the magnitude names are longer than the "
                        + "mantissa and read like a spell.",
            Met = t => t.HighestDecades >= 1500,
            Art = "ACH_LETTERS",
        },

        new Achievement
        {
            Id = "ACH_BIGGEST_BEST", Number = 49, Credit = true,
            Name = "Biggest Number Is Best Number",
            Description = "Two thousand zeroes. There is no argument left to have.",
            Met = t => t.HighestDecades >= 2000,
            Art = "ACH_BIGGEST_BEST",
        },

        new Achievement
        {
            Id = "ACH_MILLINILLION", Number = 50, Credit = true,
            Name = "Millinillion",
            Description = "Where the names begin composing themselves out of other names.",
            Met = t => t.HighestDecades >= 3003,
            Art = "ACH_MILLINILLION",
        },
    ];

    /// <summary>How many of them the tally has met.</summary>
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
