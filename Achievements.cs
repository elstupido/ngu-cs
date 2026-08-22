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
/// <para>The sentences are in character and the character matters — see
/// <see cref="Description"/> before writing one. Eleven of them are
/// <see cref="Redacted"/>, which is not decoration: those are the story
/// beats, and a beat read off the roadmap before it is earned is a beat
/// spent.</para>
///
/// <para>Every predicate reads a <see cref="Tally"/> and nothing else, and
/// every one of them is answerable from what the save has always stored. So
/// the gallery shows honest state with no save migration behind it, and an
/// achievement added later is met on the next run rather than only for
/// whoever happened to be watching when the threshold went by.</para>
/// </remarks>
internal sealed record Achievement
{
    /// <summary>Save key and Steam API name at once. Never changes.</summary>
    public required string Id { get; init; }

    /// <summary>The numeral on the icon, 1 to 50.</summary>
    public required int Number { get; init; }

    public required string Name { get; init; }

    /// <summary>Community-facing and localisable. Written in character.</summary>
    /// <remarks>
    /// <para><b>Two hands wrote these, and a new entry has to pick one.</b>
    /// The descriptions are the only surface in the game that carries a story,
    /// and they deliver it in the order the player earns things — which is a
    /// pacing tool nothing else here has.</para>
    ///
    /// <para><b>Jacob</b> has the job now and writes forty-three of them.
    /// Lower case, warm, no full stop on the excitement. He does not teach:
    /// he reacts to the number, or he talks about writing achievements for a
    /// living, and on the long Latin rungs — where eight entries in a row say
    /// nothing but "another three zeroes" — it is the second of those that
    /// carries them. He signs <c>-J</c> only when he is talking about
    /// himself.</para>
    ///
    /// <para><b>Caleb</b> had the job first and wrote seven. Capitalised,
    /// clipped, hostile to the whole premise. He is the reason the erudite
    /// register exists at all: he knows the mathematics and resents being
    /// asked to make it cute, so his facts land as rebukes. He never signs
    /// anything and is never named by himself — Jacob finds him, at
    /// <i>Ahead of the Curve</i>.</para>
    ///
    /// <para>Two things keep this from collapsing. Jacob's typos are Jay
    /// Groovy's, quoted, and are not manufactured elsewhere; inventing more
    /// would be imitating a man's mistakes. And a sentence is one voice or
    /// the other, never both — a fact in Jacob's mouth is Caleb bleeding
    /// through.</para>
    ///
    /// <para>Steam caps this at 256 characters and every one of them fits
    /// under 250.</para>
    /// </remarks>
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
    /// Noticed the moment it is met, rather than on the next stats tick.
    /// </summary>
    /// <remarks>
    /// <para>The ordinary reconcile rides on the ninety-second push to Steam,
    /// which is sized by Valve's rate guidance and has nothing to do with
    /// noticing anything. That is invisible at a decillion, where the wait is
    /// a rounding error against the climb. It is the whole experience at a
    /// hundred, where the greeting is the point and a minute and a half of
    /// silence after it is not a greeting.</para>
    ///
    /// <para>Costs nothing once they are in hand: the eager path switches
    /// itself off the moment none are outstanding, and while it is on it only
    /// runs on a tick where the number gained a decade — which is the only
    /// kind of tick one of these can become true on.</para>
    /// </remarks>
    public bool Eager { get; init; }

    /// <summary>
    /// The name and the picture show; the sentence does not, until it is
    /// earned.
    /// </summary>
    /// <remarks>
    /// <para>For the entries whose sentence is the payload. A description that
    /// tells a story only tells it once, and both the gallery and the Steam
    /// list are read long before the thing is earned — so an unredacted joke
    /// is a joke already spent.</para>
    ///
    /// <para>Deliberately weaker than <see cref="Hidden"/>. The list is the
    /// roadmap and the roadmap is carried by names: hiding <i>Googol</i>
    /// outright costs a rung the player was aiming at, while withholding the
    /// sentence under it costs nothing and is the whole reason to come back
    /// and read it. A blank where a sentence should be is also the better
    /// invitation — it says something was written here.</para>
    /// </remarks>
    public bool Redacted { get; init; }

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
            Id = "ACH_HUNDRED", Number = 1, Credit = true, Redacted = true,
            Eager = true,
            Name = "One Hundred",
            Description = "Hi im Jacob. I'm just intern but they let me do the "
                        + "achievements. a hundred! -J",
            Met = t => t.HighestDecades >= 2,
            Art = "ACH_HUNDRED",
        },

        new Achievement
        {
            Id = "ACH_UNLOCKED", Number = 2, Credit = true, Hidden = true,
            Eager = true,
            Name = "Achievement Unlocked",
            Description = "you got an achievement. so here's an achievement for getting "
                        + "an achievement. nobody stopped me. -J",

            // The same threshold as the one above, so both land in the one
            // reconcile pass and this arrives a beat behind it -- All is in
            // order and the walk is in order, which is the whole trick.
            Met = t => t.HighestDecades >= 2,
            Art = "ACH_UNLOCKED",
        },

        new Achievement
        {
            Id = "ACH_LAKH", Number = 3,
            Name = "Lakh",
            Description = "a hundred thousand. south asia gave this one its own word instead of "
                        + "a comma and honestly, good.",
            Met = t => t.HighestDecades >= 5,
            Art = "ACH_LAKH",
        },

        new Achievement
        {
            Id = "ACH_MILLION", Number = 4,
            Name = "Seven Figures",
            Description = "a million! this is the first one people actually brag about. go tell "
                        + "somebody.",
            Met = t => t.HighestDecades >= 6,
            Art = "ACH_MILLION",
        },

        new Achievement
        {
            Id = "ACH_CRORE", Number = 5, Credit = true,
            Name = "Crore",
            Description = "ten million. also a hundred lakh. i like that there's more than one "
                        + "way to cut it up.",
            Met = t => t.HighestDecades >= 7,
            Art = "ACH_CRORE",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_1", Number = 6,
            Name = "Back to One",
            Description = "you gave the whole number back. just handed it over. i'd have kept "
                        + "it.",
            Met = t => t.Prestiges >= 1,
            Art = "ACH_PRESTIGE_1",
        },

        new Achievement
        {
            Id = "ACH_SKINS_5", Number = 7, Credit = true,
            Name = "Skinwalker",
            Description = "five skins. enough to have a favorite and be wrong about it.",
            Met = t => t.SkinsEarned >= 5,
            Art = "ACH_SKINS_5",
        },

        new Achievement
        {
            Id = "ACH_BILLION", Number = 8,
            Name = "Billion",
            Description = "nine zeroes here. in britain this meant twelve until 1974. imagine "
                        + "finding that out at work.",
            Met = t => t.HighestDecades >= 9,
            Art = "ACH_BILLION",
        },

        new Achievement
        {
            Id = "ACH_TRILLION", Number = 9, Credit = true,
            Name = "Trillion",
            Description = "twelve zeroes. which is also a billion, somewhere. i'm not doing "
                        + "this bit every time, i promise.",
            Met = t => t.HighestDecades >= 12,
            Art = "ACH_TRILLION",
        },

        new Achievement
        {
            Id = "ACH_QUADRILLION", Number = 10,
            Name = "Quadrillion",
            Description = "fifteen zeroes. i went looking for something this expensive and "
                        + "there isn't one.",
            Met = t => t.HighestDecades >= 15,
            Art = "ACH_QUADRILLION",
        },

        new Achievement
        {
            Id = "ACH_QUINTILLION", Number = 11, Credit = true,
            Name = "Quintillion",
            Description = "eighteen zeroes. roughly all the sand. all of it, everywhere, on the "
                        + "whole beach that is earth.",
            Met = t => t.HighestDecades >= 18,
            Art = "ACH_QUINTILLION",
        },

        new Achievement
        {
            Id = "ACH_SEXTILLION", Number = 12,
            Name = "Sextillion",
            Description = "twenty-one zeroes. you can feel the prefixes getting nervous.",
            Met = t => t.HighestDecades >= 21,
            Art = "ACH_SEXTILLION",
        },

        new Achievement
        {
            Id = "ACH_AVOGADRO", Number = 13, Credit = true, Redacted = true,
            Name = "Avogadro",
            Description = "Six hundred and two sextillion. Exact because a committee decided it "
                        + "in 2019, not because anyone counted it. They asked me to make that "
                        + "fun. This is what they got.",
            Met = t => t.HighestDecades >= 23,
            Art = "ACH_AVOGADRO",
        },

        new Achievement
        {
            Id = "ACH_YOTTA", Number = 14,
            Name = "Yotta",
            Description = "twenty-four zeroes. this was the biggest one we had for forty years. "
                        + "then it wasn't enough.",
            Met = t => t.HighestDecades >= 24,
            Art = "ACH_YOTTA",
        },

        new Achievement
        {
            Id = "ACH_RONNA", Number = 15, Credit = true,
            Name = "Ronna",
            Description = "twenty-seven zeroes. this prefix is from 2022. it is younger than my "
                        + "car.",
            Met = t => t.HighestDecades >= 27,
            Art = "ACH_RONNA",
        },

        new Achievement
        {
            Id = "ACH_QUETTA", Number = 16,
            Name = "Quetta",
            Description = "thirty zeroes and that's the end of the metric system. past here the "
                        + "number is on its own. so are we.",
            Met = t => t.HighestDecades >= 30,
            Art = "ACH_QUETTA",
        },

        new Achievement
        {
            Id = "ACH_DECILLION", Number = 17, Credit = true,
            Name = "Decillion",
            Description = "thirty-three zeroes. did you notice it's getting faster? it's "
                        + "getting faster.",
            Met = t => t.HighestDecades >= 33,
            Art = "ACH_DECILLION",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_3", Number = 18, Credit = true,
            Name = "Three Times",
            Description = "three resets. ok so this is a habit now.",
            Met = t => t.Prestiges >= 3,
            Art = "ACH_PRESTIGE_3",
        },

        new Achievement
        {
            Id = "ACH_UNDECILLION", Number = 19,
            Name = "Undecillion",
            Description = "thirty-six zeroes. from here the latin does the counting and i just "
                        + "write it down.",
            Met = t => t.HighestDecades >= 36,
            Art = "ACH_UNDECILLION",
        },

        new Achievement
        {
            Id = "ACH_SKINS_10", Number = 20,
            Name = "Counting with Style",
            Description = "ten skins. the number has ten different ways to look at you now.",
            Met = t => t.SkinsEarned >= 10,
            Art = "ACH_SKINS_10",
        },

        new Achievement
        {
            Id = "ACH_ANSWER", Number = 21, Credit = true,
            Name = "The Answer",
            Description = "forty-two zeroes. i'm not allowed to explain this one. you know why. "
                        + "-J",
            Met = t => t.HighestDecades >= 42,
            Art = "ACH_ANSWER",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_5", Number = 22, Credit = true,
            Name = "Five Times Over",
            Description = "five resets, five climbs back. you're better at the climb than you "
                        + "were, i bet.",
            Met = t => t.Prestiges >= 5,
            Art = "ACH_PRESTIGE_5",
        },

        new Achievement
        {
            Id = "ACH_OCTILLION_48", Number = 23,
            Name = "Quindecillion",
            Description = "forty-eight zeroes. nothing real is this size. i did look.",
            Met = t => t.HighestDecades >= 48,
            Art = "ACH_OCTILLION_48",
        },

        new Achievement
        {
            Id = "ACH_MILEAGE_100", Number = 24, Credit = true,
            Name = "Odometer",
            Description = "a hundred decades on the total that never resets. prestige can't "
                        + "touch that one. i asked.",
            Met = t => t.TotalDecades >= 100,
            Art = "ACH_MILEAGE_100",
        },

        new Achievement
        {
            Id = "ACH_VIGINTILLION", Number = 25, Credit = true, Redacted = true,
            Name = "The Sand Reckoner",
            Description = "Archimedes did this in the third century BC, in a letter to a king, "
                        + "using a numeral system he had to invent first because none existed "
                        + "that could hold the answer. You held down a button.",
            Met = t => t.HighestDecades >= 63,
            Art = "ACH_VIGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_SKINS_ALL", Number = 26,
            Name = "The Whole Wardrobe",
            Description = "every skin in the game. there is nothing left of mine for you to "
                        + "find. strange feeling.",
            Met = t => t.SkinsTotal > 0 && t.Skins >= t.SkinsTotal,
            Art = "ACH_SKINS_ALL",
        },

        new Achievement
        {
            Id = "ACH_EDDINGTON", Number = 27, Credit = true, Redacted = true,
            Name = "Eddington",
            Description = "Eighty zeroes: every proton in the observable universe. Eddington "
                        + "published the exact figure, down to the last digit, and was wrong. "
                        + "Nothing happened to him. Nothing happens to anyone.",
            Met = t => t.HighestDecades >= 80,
            Art = "ACH_EDDINGTON",
        },

        new Achievement
        {
            Id = "ACH_TRIGINTILLION", Number = 28,
            Name = "Trigintillion",
            Description = "trigintillion. being honest, i had to look up how to spell this one.",
            Met = t => t.HighestDecades >= 93,
            Art = "ACH_TRIGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_GOOGOL", Number = 29, Credit = true, Redacted = true,
            Name = "Googol",
            Description = "Ten to the hundredth. A mathematician couldn't be bothered to name "
                        + "it so he asked his nephew, who was nine. That's the whole story. "
                        + "That's the whole field.",
            Met = t => t.HighestDecades >= 100,
            Art = "ACH_GOOGOL",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_10", Number = 30, Credit = true, Redacted = true,
            Name = "Ten Times Over",
            Description = "ten resets. man, i've written a lot of these. -J",
            Met = t => t.Prestiges >= 10,
            Art = "ACH_PRESTIGE_10",
        },

        new Achievement
        {
            Id = "ACH_SHANNON", Number = 31, Credit = true, Redacted = true,
            Name = "Shannon",
            Description = "A hundred and twenty zeroes: the legal games of chess. More "
                        + "positions than there are atoms in the man who counted them. Nobody "
                        + "asked him to count them. He did it anyway. I understand him.",
            Met = t => t.HighestDecades >= 120,
            Art = "ACH_SHANNON",
        },

        new Achievement
        {
            Id = "ACH_QUINQUAGINTILLION", Number = 32,
            Name = "Quinquagintillion",
            Description = "a hundred and fifty-three zeroes. fifty groups of three, and the "
                        + "name just says so, in latin, like it's obvious.",
            Met = t => t.HighestDecades >= 153,
            Art = "ACH_QUINQUAGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_MILEAGE", Number = 33, Credit = true,
            Name = "Mileage",
            Description = "a thousand decades on the odometer that never forgets. it's the "
                        + "honest number in here.",
            Met = t => t.TotalDecades >= 1000,
            Art = "ACH_MILEAGE",
        },

        new Achievement
        {
            Id = "ACH_SEXAGINTILLION", Number = 34,
            Name = "Sexagintillion",
            Description = "a hundred and eighty-three zeroes. it's moving faster than it was at "
                        + "ten thousand. i keep checking.",
            Met = t => t.HighestDecades >= 183,
            Art = "ACH_SEXAGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_SKINS_25", Number = 35,
            Name = "Half Dressed",
            Description = "twenty-five skins. half dressed. i named this at 2am and i stand by "
                        + "it.",
            Met = t => t.SkinsEarned >= 25,
            Art = "ACH_SKINS_25",
        },

        new Achievement
        {
            Id = "ACH_SEPTUAGINTILLION", Number = 36, Credit = true,
            Name = "Septuagintillion",
            Description = "septuagintillion. seventy. i checked.",
            Met = t => t.HighestDecades >= 213,
            Art = "ACH_SEPTUAGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_OCTOGINTILLION", Number = 37, Redacted = true,
            Name = "Octogintillion",
            Description = "octogintillion. weird that there are achievements here i didn't "
                        + "write. -J",
            Met = t => t.HighestDecades >= 243,
            Art = "ACH_OCTOGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_NONAGINTILLION", Number = 38, Credit = true,
            Name = "Nonagintillion",
            Description = "nonagintillion. one more and then the big one. hang in there. i'm "
                        + "talking to me.",
            Met = t => t.HighestDecades >= 273,
            Art = "ACH_NONAGINTILLION",
        },

        new Achievement
        {
            Id = "ACH_CENTILLION", Number = 39, Credit = true,
            Name = "Centillion",
            Description = "three hundred and three zeroes, and the last one english has a real "
                        + "word for. we're off the map after this.",
            Met = t => t.HighestDecades >= 303,
            Art = "ACH_CENTILLION",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_25", Number = 40, Credit = true,
            Name = "Twenty-Five Times",
            Description = "twenty-five resets. the odometer remembers every one of them. so do "
                        + "i, kind of.",
            Met = t => t.Prestiges >= 25,
            Art = "ACH_PRESTIGE_25",
        },

        new Achievement
        {
            Id = "ACH_BEYOND_CENT", Number = 41, Redacted = true,
            Name = "Ahead of the Curve",
            Description = "ok here's a freebie. so get this, the logs say there was another "
                        + "intern before me named caleb. -J",
            Met = t => t.HighestDecades >= 366,
            Art = "ACH_BEYOND_CENT",
        },

        new Achievement
        {
            Id = "ACH_GROWTH_SPURT", Number = 42, Credit = true,
            Name = "Growth Spurt",
            Description = "five hundred zeroes and every one showed up faster than the one "
                        + "before it. that's the only promise this thing ever made.",
            Met = t => t.HighestDecades >= 500,
            Art = "ACH_GROWTH_SPURT",
        },

        new Achievement
        {
            Id = "ACH_SKINS_40", Number = 43,
            Name = "Nearly Everything",
            Description = "forty skins. the gallery scrolls now. sorry about that.",
            Met = t => t.SkinsEarned >= 40,
            Art = "ACH_SKINS_40",
        },

        new Achievement
        {
            Id = "ACH_UP_AND_AWAY", Number = 44, Credit = true,
            Name = "Up Up and Away",
            Description = "seven hundred and fifty zeroes and no sign of a top. i asked if "
                        + "there was a top. nobody answered.",
            Met = t => t.HighestDecades >= 750,
            Art = "ACH_UP_AND_AWAY",
        },

        new Achievement
        {
            Id = "ACH_PLEASE_PRESTIGE", Number = 45, Credit = true,
            Name = "Ok, Seriously, You Win. Please Prestige",
            Description = "a thousand zeroes and you still haven't given the number back. ok, "
                        + "seriously, you win. please prestige. -J",
            Met = t => t.HighestDecades >= 1000,
            Art = "ACH_PLEASE_PRESTIGE",
        },

        new Achievement
        {
            Id = "ACH_PRESTIGE_50", Number = 46, Credit = true,
            Name = "Fifty Times Over",
            Description = "fifty resets, fifty climbs. the star stopped being impressed a while "
                        + "ago. i didn't.",
            Met = t => t.Prestiges >= 50,
            Art = "ACH_PRESTIGE_50",
        },

        new Achievement
        {
            Id = "ACH_LONG_HAUL", Number = 47, Credit = true, Redacted = true,
            Name = "The Long Haul",
            Description = "Ten thousand decades on a counter that does not reset. They kept the "
                        + "counter. Interesting, what gets kept.",
            Met = t => t.TotalDecades >= 10000,
            Art = "ACH_LONG_HAUL",
        },

        new Achievement
        {
            Id = "ACH_LETTERS", Number = 48,
            Name = "Letters Are the New Numbers",
            Description = "fifteen hundred zeroes. the name of the number is longer than the "
                        + "number. letters are the new numbers i guess.",
            Met = t => t.HighestDecades >= 1500,
            Art = "ACH_LETTERS",
        },

        new Achievement
        {
            Id = "ACH_BIGGEST_BEST", Number = 49, Credit = true,
            Name = "Biggest Number Is Best Number",
            Description = "two thousand zeroes. biggest number is best number. there's no "
                        + "argument left to have.",
            Met = t => t.HighestDecades >= 2000,
            Art = "ACH_BIGGEST_BEST",
        },

        new Achievement
        {
            Id = "ACH_MILLINILLION", Number = 50, Credit = true, Redacted = true,
            Name = "Millinillion",
            Description = "Three thousand and three zeroes. The names build themselves out of "
                        + "other names now, and nobody has to write them down. I said that "
                        + "would happen. I was here first. Whoever's next: it doesn't end.",
            Met = t => t.HighestDecades >= 3003,
            Art = "ACH_MILLINILLION",
        },
    ];

    /// <summary>How many of them the tally has met.</summary>
    public static int Earned(Tally tally) => All.Count(a => a.Met(tally));

    /// <summary>Is any <see cref="Eager"/> one still outstanding?</summary>
    public static bool AnyEager(Func<Achievement, bool> earned) =>
        All.Any(a => a.Eager && !earned(a));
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
    int SkinsEarned,
    int SkinsTotal);
