using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ngu;

/// <summary>Everything that has to survive the widget being closed.</summary>
/// <remarks>
/// No <c>required</c> members and every property has a default, so a truncated
/// or hand-edited file loses only the fields it mangled. Losing a month of
/// progress because one line of JSON went bad is not a trade worth making for
/// stricter parsing.
/// </remarks>
internal sealed record Save
{
    /// <summary>Format of this file, so a later one can migrate rather than guess.</summary>
    /// <remarks>
    /// 2 added the prestige fields. A 1 still reads fine — the new fields come
    /// up empty, and <see cref="Progression.Restore"/> treats that as "from
    /// before prestige existed" without ever looking at this number.
    /// </remarks>
    public int Version { get; init; } = 2;

    /// <summary>
    /// The number, in decimal, and <b>shifted</b> — the raw internal value
    /// including the fractional bits below the ones column.
    /// </summary>
    /// <remarks>
    /// Storing what is on screen instead would throw the fraction away on every
    /// resume, and it would do it precisely where the increment is smallest — in
    /// the long tail, where a single tick is a vanishing part of the ones column
    /// and rounding it off could undo hours.
    /// </remarks>
    public string Scaled { get; init; } = "";

    public string Skin { get; init; } = "";

    /// <summary>
    /// Which difficulty is set. Absent from an older save, which falls back to
    /// Normal — the setting the existing number was already growing at.
    /// </summary>
    public string Difficulty { get; init; } = "";

    /// <summary>
    /// Which naming system the magnitudes read in. Absent from an older save,
    /// which falls back to the short scale — the only voice the game had.
    /// </summary>
    public string Notation { get; init; } = "";

    /// <summary>How many times the number has been reset at the prestige threshold.</summary>
    public int Prestiges { get; init; }

    /// <summary>Skin unlocks earned by prestiging and not yet spent.</summary>
    public int Credits { get; init; }

    /// <summary>
    /// Names of the skins this player owns, beyond the starters — though the
    /// starters are stored too, harmlessly. Absent from a save written before
    /// prestige existed, which <see cref="Progression.Restore"/> reads as "the
    /// starters, plus whatever skin the save was wearing".
    /// </summary>
    public string[] Unlocked { get; init; } = [];

    /// <summary>
    /// Ids of the achievements this player has earned, parallel to
    /// <see cref="Unlocked"/>.
    /// </summary>
    /// <remarks>
    /// <b>This is the authority.</b> Nothing else decides whether an
    /// achievement has been earned, whether its credit has been paid, or what
    /// a toast should say — Steam is told afterwards and is never asked. That
    /// matters because the DRM-free build ships without steam_api64.dll at
    /// all, and a design that let Steam own this would leave every such copy
    /// with no achievements and, since achievements pay credits, no rewards.
    ///
    /// Absent from a save written before achievements existed, which reads as
    /// "none earned yet" — and the reconcile pass then awards whatever the
    /// player has in fact already done, on their next run.
    /// </remarks>
    public string[] Earned { get; init; } = [];

    /// <summary>
    /// The most decades the number has ever reached, across every prestige.
    /// </summary>
    /// <remarks>
    /// Kept in the save rather than recomputed because it is the one thing the
    /// number itself no longer says: prestige puts the value back to 1, and a
    /// stat named "highest" must not follow it down.
    /// </remarks>
    public int HighestDecades { get; init; }

    /// <summary>
    /// The odometer: the number that never resets. Shifted and in decimal,
    /// exactly like <see cref="Scaled"/>.
    /// </summary>
    /// <remarks>
    /// Born at the first prestige with the number's full value, and fed exactly
    /// the increments the number earns from then on — so it reads as everything
    /// ever climbed, and a prestige takes nothing off it. "0" until then: a
    /// player who never prestiges never has one. Missing from a save that
    /// prestiged before the odometer existed, which heals to the least it could
    /// honestly read — the number as it stands plus one threshold per prestige.
    /// </remarks>
    public string Odometer { get; init; } = "";

    /// <summary>Whether the widget was left showing the clock.</summary>
    /// <remarks>
    /// Same reasoning as the position below: a widget that reopens as a number
    /// when it was left as a clock has not really picked up where it left off.
    /// Absent from an older save, which reads as false — the number, which is
    /// the only thing an older save could have been showing.
    /// </remarks>
    public bool Clock { get; init; }

    /// <summary>
    /// What the window was left made of — a <see cref="Ngu.Glass"/> name.
    /// </summary>
    /// <remarks>
    /// Absent from an older save, and an unparseable name reads the same way:
    /// whatever the field is initialised to. That default is the shipped look,
    /// so a save from before the window could be changed opens the way it
    /// always did.
    /// </remarks>
    public string Glass { get; init; } = "";

    /// <summary>Whether the widget was left showing the audio scope.</summary>
    /// <remarks>
    /// As with the clock above, and mutually exclusive with it. Absent from an
    /// older save, which reads as false.
    /// </remarks>
    public bool Scope { get; init; }

    /// <summary>
    /// Whether the widget was left surging the skin on the beat.
    /// </summary>
    /// <remarks>
    /// The stop on the chrome squiggle's ring after the two scope styles:
    /// listening, but leaving the number alone. Mutually exclusive with
    /// <see cref="Scope"/>, since the ring is in one position at a time.
    /// </remarks>
    public bool Surge { get; init; }

    /// <summary>
    /// Whether the widget was left running the powder simulation.
    /// </summary>
    /// <remarks>
    /// Its own switch rather than a stop on the squiggle's ring, because the
    /// powder hears nothing and the ring is about what the widget listens to.
    /// Mutually exclusive with <see cref="Surge"/> all the same: both draw
    /// behind the number, and only one of them can.
    /// </remarks>
    public bool Powder { get; init; }

    /// <summary>Whether the photosensitivity warning has been read.</summary>
    /// <remarks>
    /// Absent from an older save, which reads as false, so somebody who has
    /// been here since before the warning existed is shown it once -- the same
    /// as somebody arriving for the first time.
    /// </remarks>
    public bool Warned { get; init; }

    /// <summary>
    /// What the scope draws the wave with — a <c>Marks</c> name.
    /// </summary>
    /// <remarks>
    /// The name rather than the number, like the skin and the difficulty
    /// above: a save is meant to be readable, and reordering an enum should
    /// not silently change what somebody's widget looks like. Unparseable or
    /// absent falls back to the digits — which is also how a save naming one
    /// of the two styles that were tried and dropped lands somewhere sane.
    /// </remarks>
    public string Marks { get; init; } = "";

    // The widget's resting place. A desktop widget that reopens somewhere else
    // has not really picked up where it left off.
    public double Left { get; init; } = double.NaN;
    public double Top { get; init; } = double.NaN;
    public double Width { get; init; }
    public double Height { get; init; }
}

/// <summary>Reading and writing the save file.</summary>
internal static class Saves
{
    /// <summary>
    /// <c>%APPDATA%\ngu\save.json</c> — roaming, per user, and nowhere near the
    /// install directory, which on Steam is not reliably writable.
    /// </summary>
    /// <remarks>
    /// <c>NGU_SAVE</c> points it somewhere else. That exists because testing
    /// this needs a real save file to write to, and without an override the only
    /// file to hand is the player's — which is how a month of someone's actual
    /// number got overwritten by a fixture five times in one afternoon. Anything
    /// that exercises saving sets this first.
    /// </remarks>
    public static string Path { get; } =
        Environment.GetEnvironmentVariable("NGU_SAVE") is { Length: > 0 } elsewhere
            ? elsewhere
            : System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ngu",
                "save.json");

    /// <summary>The saved game, or null if there is not a usable one.</summary>
    /// <remarks>
    /// Any failure returns null and the game starts fresh. A widget that refuses
    /// to open because of a bad save is worse than one that lost its number.
    /// </remarks>
    public static Save? Load()
    {
        try
        {
            return File.Exists(Path)
                ? JsonSerializer.Deserialize(File.ReadAllText(Path), SaveContext.Default.Save)
                : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Write the save, atomically.</summary>
    /// <remarks>
    /// Straight to the real path would mean that a crash, a power cut or a kill
    /// partway through leaves a half-written file — and since this runs every few
    /// seconds, the window for that is always open. Writing beside it and then
    /// moving over the top makes the swap atomic on the volume, so the file on
    /// disk is always either the previous save or the new one, never a torn mix.
    /// </remarks>
    public static void Write(Save save)
    {
        try
        {
            var folder = System.IO.Path.GetDirectoryName(Path)!;
            Directory.CreateDirectory(folder);

            var temporary = Path + ".new";
            File.WriteAllText(temporary, JsonSerializer.Serialize(save, SaveContext.Default.Save));
            File.Move(temporary, Path, overwrite: true);
        }
        catch
        {
            // A failed save is not worth taking the game down for. The next one
            // is a few seconds away and will most likely succeed.
        }
    }
}

/// <summary>
/// Source-generated serialisation, so this keeps working if the game is ever
/// published trimmed or ahead-of-time — reflection-based JSON is exactly what
/// breaks first under both.
/// </summary>
/// <remarks>
/// <c>AllowNamedFloatingPointLiterals</c> because the position defaults to NaN,
/// which plain JSON has no way to write. Without it a NaN coordinate makes the
/// whole write throw — and since the write swallows its errors so a failed save
/// cannot take the game down, that would lose the number silently, which is the
/// worst possible way to lose it.
/// </remarks>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(Save))]
internal partial class SaveContext : JsonSerializerContext;
