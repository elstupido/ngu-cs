using System.Windows;

namespace Ngu;

public partial class App : System.Windows.Application
{
    private const string WarningHeading = "Photosensitivity warning";

    /// <remarks>
    /// Written for this game rather than lifted from a console boilerplate:
    /// the second paragraph says what actually flashes here, and the last one
    /// says where to turn it off. A warning nobody can act on is decoration.
    /// </remarks>
    private const string WarningBody =
        "A small number of people can have a seizure when they see flashing "
        + "lights or repeating patterns, with no history of epilepsy needed.\n\n"
        + "ngu flashes: the visualisers react to whatever your speakers are "
        + "playing, and the number pulses on the beat.\n\n"
        + "Stop and see a doctor if you feel lightheaded, or get altered "
        + "vision, twitching, or confusion. Play in a lit room and sit back "
        + "from the screen.\n\n"
        + "Every visualiser, and the beat pulse, can be switched off from the "
        + "title bar.";

    /// <summary>Warning, then the studio card, then the number.</summary>
    /// <remarks>
    /// <para>Here rather than in <c>StartupUri</c> because the warning has to
    /// be answered before the widget exists, and StartupUri builds the widget
    /// first. The order is the whole point of it.</para>
    ///
    /// <para>The save is read once here and again in the widget's own restore.
    /// That is a second read of a few hundred bytes, against threading the
    /// whole save through a constructor that already loads it.</para>
    /// </remarks>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // While the dialog is up it is the only window in existence, and the
        // default shutdown mode would take the application down with it the
        // moment it closes. Held explicit until the widget is on screen.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var save = Saves.Load();

        if (save is not { Warned: true })
        {
            if (!Confirm.Ask(null, WarningHeading, WarningBody, "Continue", "Quit"))
            {
                Shutdown();
                return;
            }

            // Written here rather than left to the widget's first save, so that
            // answering it is remembered even if the machine goes down in
            // between. A warning that reappears after it has been read once
            // stops being a warning and becomes a door to push through.
            //
            // A save with nothing in it is the right thing to write for a
            // first-time player: every property has a default, and the widget
            // is about to overwrite it with the real state anyway.
            Saves.Write((save ?? new Save()) with { Warned = true });
        }

        var widget = new MainWindow();
        this.MainWindow = widget;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        widget.Show();
    }
}
