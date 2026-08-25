using System.IO;

namespace Ngu;

/// <summary>
/// A pack of paid content, and whether this player has it.
/// </summary>
/// <remarks>
/// <para><b>To add a pack, add one entry to <see cref="All"/> and put its id on
/// the skins that belong to it.</b> Nothing else needs touching — the gallery,
/// the art loading and the unlock rules all read from here. <see cref="All"/>
/// is empty until the first pack ships, which is the whole of its inert
/// state: with no packs defined, every rule below answers exactly what it
/// answered before this file existed.</para>
///
/// <para><b>Ownership is not stored in the save.</b> It is asked fresh every
/// launch, because it can be taken away — a refund, a family-sharing session
/// ending, a second machine that has not downloaded the DLC yet. A save that
/// remembered "owns the pack" would be a save that keeps content the player no
/// longer has, and there is no honest way to write that down once and trust
/// it later. See <see cref="Progression.IsUnlocked"/>, where a pack skin's
/// unlocked state <i>is</i> this answer and never the save's list.</para>
///
/// <para><b>Off Steam the files are the licence.</b> Steam answers
/// <c>BIsDlcInstalled</c> and that is the end of it, but the portable build has
/// no Steam to ask — it is a zip handed to somebody, not a sales channel — so
/// there the question becomes whether the pack's art is on disk. That is
/// self-enforcing in the way a licence check is not: a pack nobody shipped you
/// is a folder you do not have, and the one failure this avoids is the ugly
/// one, where entitlement says yes and the art says nothing and every skin in
/// the pack degrades to flat type.</para>
/// </remarks>
internal sealed record Pack
{
    /// <summary>
    /// The key. Names the art folder under <c>Assets/Packs</c>, and is what a
    /// <see cref="Palette.Pack"/> holds.
    /// </summary>
    /// <remarks>
    /// Short, lowercase and permanent. It is a path component and a lookup key,
    /// never anything a player reads, so it can stay stable while the pack's
    /// store name changes underneath it.
    /// </remarks>
    public required string Id { get; init; }

    /// <summary>What the pack is called where a player sees it named.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The DLC's own Steam app id. Every piece of downloadable content has one.
    /// </summary>
    /// <remarks>
    /// Created from the base game's page in Steamworks rather than bought as a
    /// new application — see DLC.md. Zero means "no app id yet", which resolves
    /// as unowned under Steam and leaves the on-disk rule to answer off it, so
    /// a pack can be built and looked at before the store entry exists.
    /// </remarks>
    public required uint AppId { get; init; }

    /// <summary>Every pack the game knows about.</summary>
    public static readonly IReadOnlyList<Pack> All =
    [
        // AppId 0 until the store entry exists. Under Steam that resolves as
        // unowned, so the tiles show shut; off Steam the on-disk rule answers
        // and the pack is playable — which is how it gets looked at before it
        // is for sale. Fill the id in from Steamworks and nothing else changes.
        new Pack
        {
            Id = "roe",
            Name = "flexi - alien fish pond",
            AppId = 0,
        },
        new Pack
        {
            Id = "fractal",
            Name = "flexi - fractal set",
            AppId = 0,
        },
        new Pack
        {
            Id = "cats",
            Name = "flexi - cat shops",
            AppId = 0,
        },
        new Pack
        {
            Id = "barbarian",
            Name = "flexi - barbarian steel",
            AppId = 0,
        },
    ];

    /// <summary>The pack with this id, or null — including for null.</summary>
    /// <remarks>
    /// Null in means null out on purpose: a <see cref="Palette.Pack"/> of null
    /// is base-game content, and that is the answer callers want without
    /// checking first.
    /// </remarks>
    public static Pack? ById(string? id) =>
        string.IsNullOrEmpty(id) ? null : All.FirstOrDefault(p => p.Id == id);

    /// <summary>Where this pack's digit art lives once it is installed.</summary>
    public string Root => Path.Combine(AppContext.BaseDirectory, "Assets", "Packs", Id);

    /// <summary>The pack's store page, or null before it has one.</summary>
    /// <remarks>
    /// <para>A web address opened in whatever the player's browser is, rather
    /// than <c>ActivateGameOverlayToStore</c>. Not a preference: the Steam
    /// overlay hooks whichever process initialised the API and that is now the
    /// shim, a windowless one -- see shim/README.md -- so asking Valve to open
    /// the page would ask a process with no window to show one.</para>
    ///
    /// <para>It is also the better answer regardless. A URL works with the
    /// overlay disabled, works for somebody who found the game outside Steam
    /// and wants to look at the pack, and needs nothing of Steamworks -- which
    /// means the one piece of the pack machinery a player actually clicks does
    /// not have to cross the licence boundary at all.</para>
    /// </remarks>
    public string? Store => AppId == 0
        ? null
        : $"https://store.steampowered.com/app/{AppId}/";

    // ------------------------------------------------------------------------
    //  Who owns what
    // ------------------------------------------------------------------------

    private static HashSet<string> _owned = [];

    /// <summary>
    /// Ask, once, which packs this player has. Wants calling after
    /// <see cref="Steam.Start"/> and before the first skin is worn.
    /// </summary>
    /// <remarks>
    /// Once rather than on every read, because the readers are a gallery loop
    /// and the save restore, and neither wants to cross into native code per
    /// tile. The cost of being stale is that a DLC bought while the widget is
    /// running does not appear until it is restarted, which is a fair trade for
    /// a widget that is expected to sit open for days — and
    /// <see cref="Resolve"/> is public so a purchase flow can say otherwise
    /// later.
    /// </remarks>
    public static void Resolve()
    {
        var owned = new HashSet<string>(StringComparer.Ordinal);

        // Settle rather than Running, and this is the whole of why this method
        // is worth reading. The shim is a process: Steam.Start spawns it and
        // returns long before it has said whether Steam came up, so asking
        // Running here would be asking before anybody could answer -- and every
        // pack would quietly fall through to the on-disk rule, which is meant
        // for a machine that has no Steam at all rather than one that has not
        // finished starting it.
        var steam = Steam.Settle();

        foreach (var pack in All)
        {
            if (steam ? Steam.OwnsDlc(pack.AppId) : Installed(pack))
            {
                owned.Add(pack.Id);
            }
        }

        _owned = owned;
    }

    /// <summary>Is the pack's art actually sitting there? The off-Steam rule.</summary>
    private static bool Installed(Pack pack)
    {
        try
        {
            return Directory.Exists(pack.Root)
                && Directory.EnumerateFileSystemEntries(pack.Root).Any();
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Does this player have the pack this id names? True for null, because
    /// null is the base game and everybody has that.
    /// </summary>
    public static bool Owned(string? id) =>
        string.IsNullOrEmpty(id) || _owned.Contains(id);

    /// <summary>Does this player have everything needed to wear this skin?</summary>
    public static bool Owned(Palette palette) => Owned(palette.Pack);
}
