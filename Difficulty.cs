namespace Ngu;

/// <summary>
/// How hard the game is, which is to say how long it takes.
/// </summary>
/// <remarks>
/// <para>The names are borrowed from shooters, and the joke is that they mean
/// nothing here. There is no threat to survive and no skill to apply — the number
/// goes up on its own whatever this says. All the setting does is multiply the
/// pace, so the only thing a harder difficulty asks of the player is patience.
/// Nightmare is four months of waiting instead of one.</para>
///
/// <para>Harder is <i>slower</i>, which is the right way round even though it
/// reads backwards at first: in a game about a number going up, the number going
/// up more slowly is the obstacle.</para>
///
/// <para>Normal is 1.0 by definition — the curve in <see cref="Pacing"/> is tuned
/// against it, and the milestones quoted there are Normal's. The others are that
/// curve stretched or compressed whole, so the shape of the game never changes,
/// only how long it lasts.</para>
/// </remarks>
public sealed record Difficulty
{
    public required string Name { get; init; }

    /// <summary>Multiplies the pace. Above one is faster, below one is slower.</summary>
    public required double Speed { get; init; }

    /// <summary>Shown beside the name in the menu, so the joke is legible.</summary>
    public required string Note { get; init; }

    /// <summary>
    /// The notes are what <c>tools\Tune</c> measures, not guesses — it runs each
    /// setting to the end and prints the days. Retune the curve and re-run it,
    /// because these will be wrong afterwards.
    /// </summary>
    public static readonly IReadOnlyList<Difficulty> All =
    [
        new Difficulty { Name = "Easy",      Speed = 2.00, Note = "under three weeks" },
        new Difficulty { Name = "Normal",    Speed = 1.00, Note = "about a month" },
        new Difficulty { Name = "Hard",      Speed = 0.50, Note = "a couple of months" },
        new Difficulty { Name = "Nightmare", Speed = 0.25, Note = "the best part of five months" },
    ];

    /// <summary>Normal, and the one the pace curve is written against.</summary>
    public static Difficulty Default => All[1];

    public static Difficulty ByName(string name) =>
        All.FirstOrDefault(d => d.Name == name) ?? Default;
}
