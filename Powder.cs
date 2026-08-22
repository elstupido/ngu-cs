using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ngu;

/// <summary>
/// The Powder Toy, behind the number.
/// </summary>
/// <remarks>
/// <para><b>Why the real thing.</b> A falling-sand simulation is easy to write
/// badly and very hard to write well: The Powder Toy has two hundred elements,
/// an air and pressure field, ambient heat, Newtonian gravity and eighteen
/// years of people arguing about how tungsten should behave. None of that is
/// worth reimplementing, and it is GPL-3, and so is this game. Linking it is
/// what that licence is for.</para>
///
/// <para><b>Two modes, one library — and only one of them is wired up.</b> As
/// wallpaper it runs upstream's simulation and renderer with no interface at
/// all: there is no menu bar to hide because none was built. That is the mode
/// that ships.</para>
///
/// <para>The other is <see cref="Control"/>, which stands up upstream's own
/// <c>ui::Engine</c> and <c>GameController</c> — still with no SDL — and puts
/// the genuine Powder Toy on screen, element menu and tools and all two hundred
/// elements, not a WPF impression of them. It works, and nothing calls it:
/// leaving the mode did not reliably let go of the mouse, and a mode you can
/// enter and not cleanly leave is not one to ship. It is kept whole rather than
/// deleted because the hard part is done and the fault is small. See
/// <c>native/powder/README.md</c>, and the note in <c>BuildMenus</c> for the
/// two lines that put it back.</para>
///
/// <para><b>The simulation runs on its own thread</b> in both modes. A heavy
/// scenario costs upwards of ten milliseconds a frame, which is most of a frame
/// budget spent on the wallpaper, so it never touches the dispatcher. The
/// thread steps and draws into a buffer; the interface picks up whichever
/// buffer was finished last.</para>
///
/// <para><b>Resize costs nothing, by construction.</b> The Powder Toy is a
/// fixed size — 612×384 simulating, 629×424 with its interface around it, both
/// compile-time constants upstream — so it always believes it is running at its
/// own resolution and the bitmap is allocated once per mode. Resizing the
/// widget changes only how that bitmap is stretched, which is a transform on
/// the compositor rather than a reallocation. Dragging a corner does not
/// disturb the simulation at all.</para>
///
/// <para><b>Right-click is never the powder's.</b> It opens ngu's menu, which
/// is the only way to stop controlling — so a mode you can enter has a door out
/// that cannot be swallowed by whatever tool happens to be selected. The
/// interface's own right-click, which erases, is remapped onto
/// <see cref="EraseChord"/>. That costs upstream nothing: it is a decision
/// about which events to forward, not a change to how they are handled.</para>
/// </remarks>
internal sealed class Powder : IDisposable
{
    private const string Library = "ngupowder.dll";

    /// <summary>Frames a second the simulation is asked for.</summary>
    private const int Rate = 60;

    /// <summary>What stands in for the interface's own right-click.</summary>
    /// <remarks>
    /// Alt rather than Ctrl or Shift, because The Powder Toy already means
    /// something by both of those while drawing — Ctrl+drag is a rectangle,
    /// Shift+drag is a straight line — and stealing either would break a tool
    /// to save a button. Alt+click means nothing to it.
    /// </remarks>
    public const ModifierKeys EraseChord = ModifierKeys.Alt;

    [DllImport(Library)] private static extern IntPtr ngu_powder_new();
    [DllImport(Library)] private static extern void ngu_powder_free(IntPtr self);
    [DllImport(Library)] private static extern void ngu_powder_size(out int width, out int height);
    [DllImport(Library)] private static extern int ngu_powder_load(IntPtr self, byte[] data, int length);
    [DllImport(Library)] private static extern void ngu_powder_step(IntPtr self);
    [DllImport(Library)] private static extern void ngu_powder_render(IntPtr self, uint[] pixels);
    [DllImport(Library)] private static extern int ngu_powder_parts(IntPtr self);

    [DllImport(Library, CharSet = CharSet.Ansi)]
    private static extern int ngu_powder_data_dir(string path);
    [DllImport(Library)] private static extern int ngu_powder_control(IntPtr self, int on);
    [DllImport(Library)] private static extern void ngu_powder_view(IntPtr self, out int width, out int height);
    [DllImport(Library)] private static extern void ngu_powder_mouse_move(IntPtr self, int x, int y);
    [DllImport(Library)] private static extern void ngu_powder_mouse_down(IntPtr self, int x, int y, int button);
    [DllImport(Library)] private static extern void ngu_powder_mouse_up(IntPtr self, int x, int y, int button);
    [DllImport(Library)] private static extern void ngu_powder_wheel(IntPtr self, int x, int y, int delta);
    [DllImport(Library)] private static extern void ngu_powder_modifiers(IntPtr self, int shift, int ctrl, int alt);
    [DllImport(Library)] private static extern void ngu_powder_key(
        IntPtr self, int key, int scan, int down, int shift, int ctrl, int alt);
    [DllImport(Library, CharSet = CharSet.Ansi)]
    private static extern void ngu_powder_text(IntPtr self, string utf8);

    /// <summary>
    /// Teach the runtime where the native library lives, and give it somewhere
    /// to write.
    /// </summary>
    /// <remarks>
    /// <para><see cref="DllImportAttribute"/> searches beside the executable and
    /// then the system paths, and the library is in neither: it sits in
    /// <c>Assets\Powder</c> with the scenarios it plays and the attribution that
    /// has to travel with them. Without the resolver the import fails with the
    /// library sitting right there.</para>
    ///
    /// <para>And the interface keeps preferences, stamps and autosaves, which
    /// it writes relative to the working directory — for a game launched from
    /// Steam, the install directory. So it is pointed at the same place the
    /// save lives before it is asked for anything.</para>
    /// </remarks>
    static Powder()
    {
        NativeLibrary.SetDllImportResolver(typeof(Powder).Assembly, (name, assembly, search) =>
        {
            if (name != Library)
            {
                return IntPtr.Zero;
            }

            var beside = Path.Combine(AppContext.BaseDirectory, "Assets", "Powder", Library);
            return NativeLibrary.TryLoad(beside, out var handle) ? handle : IntPtr.Zero;
        });
    }

    /// <summary>One scenario: a save, and the person it belongs to.</summary>
    /// <remarks>
    /// <para><b>The author is carried everywhere and shown in one place.</b>
    /// These saves are not ours and are not GPL — they are somebody's work,
    /// taken from the save browser at powdertoy.co.uk. So the name travels with
    /// the file from the manifest into <see cref="Credits"/>, which is where it
    /// is read.</para>
    ///
    /// <para>It is deliberately <b>not</b> in <see cref="Label"/>. This is a
    /// game about a number, and the powder is what the number stands in front
    /// of; a username set over the artwork is a caption on a painting nobody
    /// asked for. Crediting somebody and captioning the wallpaper with their
    /// handle are different acts, and only the first one is owed.</para>
    /// </remarks>
    internal sealed record Scene(string Title, string Author, string File, string Url)
    {
        /// <summary>How the picker lists it. The title, and nothing else.</summary>
        public string Label => Title;
    }

    private readonly List<Scene> _scenes = [];
    private IntPtr _native;
    private Thread? _thread;
    private volatile bool _running;
    private Panel? _host;
    private Image? _image;
    private WriteableBitmap? _canvas;

    private int _width;
    private int _height;

    private uint[] _drawing = [];
    private uint[] _finished = [];
    private readonly Lock _swap = new();
    private bool _fresh;

    private int _wanted = -1;

    /// <summary>Non-zero when the simulation thread should change mode.</summary>
    /// <remarks>
    /// Standing the interface up creates and destroys native objects that the
    /// simulation thread is inside of, so like a scenario change it is left as
    /// a request for that thread to carry out between frames rather than done
    /// from under it.
    /// </remarks>
    private int _wantControl;
    private volatile bool _controlling;

    /// <summary>Is it up and drawing?</summary>
    public bool Ready { get; private set; }

    /// <summary>Why it is not, if it is not.</summary>
    public string? Trouble { get; private set; }

    /// <summary>Every scenario found, in the order the picker indexes them.</summary>
    public IReadOnlyList<Scene> Scenes => _scenes;

    /// <summary>Which one is on, or -1 before one has been chosen.</summary>
    public int Wearing { get; private set; } = -1;

    /// <summary>Is the player holding the brush?</summary>
    public bool Controlling => _controlling;

    /// <summary>Raised when the scenario or the mode changes.</summary>
    public event EventHandler? Changed;

    /// <summary>Build the simulation and start it inside the given layer.</summary>
    public bool Start(Panel into)
    {
        if (_native != IntPtr.Zero)
        {
            return true;
        }

        _host = into;

        try
        {
            ReadManifest();
            if (_scenes.Count == 0)
            {
                Trouble = "No powder scenarios are installed.";
                return false;
            }

            // Somewhere to write, before anything is asked of it. Beside the
            // save, which is the same place the visualiser's browser profile
            // goes and for the same reason.
            var data = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ngu",
                "powder");
            Directory.CreateDirectory(data);
            ngu_powder_data_dir(data);

            ngu_powder_size(out _width, out _height);

            _native = ngu_powder_new();
            if (_native == IntPtr.Zero)
            {
                Trouble = "The powder simulation could not be created.";
                return false;
            }

            _image = new Image { IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);

            // The picture handles its own mouse rather than the window
            // forwarding events into it. That way WPF's own routing decides
            // what belongs to the powder and what belongs to the widget, and
            // the title bar icons keep working without anybody special-casing
            // them. It is only hit-testable while being controlled, so as
            // wallpaper none of this is reachable at all.
            // Every one of these begins by checking the mode rather than
            // trusting hit testing to have been turned off. Hit testing is a
            // hint that can be outlived — by a capture, by an event already in
            // flight — and the cost of asking is a boolean.
            _image.MouseMove += (_, e) =>
            {
                if (!_controlling)
                {
                    Loose();
                    return;
                }
                Moved(e.GetPosition(_image));
            };
            _image.MouseDown += (_, e) =>
            {
                if (!_controlling)
                {
                    Loose();
                    return;
                }
                if (Pressed(e.GetPosition(_image), e.ChangedButton))
                {
                    // Captured so that a stroke started on the picture finishes
                    // on it even if the mouse leaves — which is most strokes,
                    // because the picture is the whole widget. Released the
                    // moment the button comes up, and again if the mode ends
                    // while it is still down.
                    _image.CaptureMouse();
                    e.Handled = true;
                }
            };
            _image.MouseUp += (_, e) =>
            {
                if (Released(e.GetPosition(_image), e.ChangedButton))
                {
                    _image.ReleaseMouseCapture();
                    e.Handled = true;
                }
            };
            _image.MouseWheel += (_, e) =>
            {
                if (Wheeled(e.GetPosition(_image), e.Delta))
                {
                    e.Handled = true;
                }
            };
            Frame(_width, _height);
            into.Children.Insert(0, _image);

            Wear(0);

            _running = true;
            _thread = new Thread(Loop)
            {
                IsBackground = true,
                Name = "ngu powder",
                Priority = ThreadPriority.BelowNormal,
            };
            _thread.Start();

            CompositionTarget.Rendering += Present;
            Ready = true;
            return true;
        }
        catch (DllNotFoundException)
        {
            Trouble = "ngupowder.dll is missing from the installation.";
            Stop();
            return false;
        }
        catch (BadImageFormatException)
        {
            Trouble = "ngupowder.dll is the wrong architecture for this build.";
            Stop();
            return false;
        }
        catch (Exception bad)
        {
            Trouble = bad.Message;
            Stop();
            return false;
        }
    }

    /// <summary>Size the bitmap for a mode, and point the image at it.</summary>
    /// <remarks>
    /// Called once per mode rather than once per resize, which is the whole
    /// performance story: The Powder Toy is a fixed size and always believes it
    /// is running at its own resolution, so the only thing a resize changes is
    /// the transform that stretches this bitmap to fill the widget.
    /// </remarks>
    private void Frame(int width, int height)
    {
        _width = width;
        _height = height;
        _drawing = new uint[width * height];
        _finished = new uint[width * height];
        _canvas = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);

        if (_image is not null)
        {
            _image.Source = _canvas;
            _image.IsHitTestVisible = _controlling;

            // Capture outlives hit testing. An element that holds the mouse
            // keeps receiving it however untouchable it has been made, so
            // handing the powder back while a stroke was in progress would
            // leave the picture quietly eating every click after it — the
            // widget would stop dragging and nothing would say why.
            if (!_controlling && _image.IsMouseCaptured)
            {
                _image.ReleaseMouseCapture();
            }

            // Covering as wallpaper, fitting while being used. Cropping the
            // wallpaper is right — it should fill the widget and never
            // distort — and cropping the interface is not, because the element
            // menu lives down the right-hand edge and the tool bar along the
            // bottom, and either could be the part that goes missing.
            _image.Stretch = _controlling ? Stretch.Uniform : Stretch.UniformToFill;
        }
    }

    /// <summary>Let go of the mouse, if we are somehow still holding it.</summary>
    /// <remarks>
    /// A captured element goes on receiving the mouse however untouchable it
    /// has been made, so a stroke still in progress when the powder is handed
    /// back would leave the picture eating every click after it — the widget
    /// would stop dragging and nothing on screen would say why. Cheap to ask,
    /// so it is asked from every path that could be the one holding it.
    /// </remarks>
    private void Loose()
    {
        if (_image is { IsMouseCaptured: true })
        {
            _image.ReleaseMouseCapture();
        }
    }

    /// <summary>Take it all down, thread and native instance and all.</summary>
    public void Stop()
    {
        Ready = false;
        CompositionTarget.Rendering -= Present;

        _running = false;
        _thread?.Join(TimeSpan.FromSeconds(2));
        _thread = null;

        if (_native != IntPtr.Zero)
        {
            ngu_powder_free(_native);
            _native = IntPtr.Zero;
        }

        if (_image is not null)
        {
            if (_image.IsMouseCaptured)
            {
                _image.ReleaseMouseCapture();
            }
            _host?.Children.Remove(_image);
            _image = null;
        }

        _canvas = null;
        _drawing = [];
        _finished = [];
        _host = null;
        _controlling = false;
        Wearing = -1;
    }

    /// <summary>Hand the powder to the player, or take it back.</summary>
    public void Control(bool on)
    {
        if (!Ready || on == _controlling)
        {
            return;
        }

        Volatile.Write(ref _wantControl, on ? 1 : -1);
    }

    /// <summary>Load the scenario at this index.</summary>
    public void Wear(int index)
    {
        if (index < 0 || index >= _scenes.Count)
        {
            return;
        }

        Volatile.Write(ref _wanted, index);
        Wearing = index;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Wear the next scenario along.</summary>
    public void Next() => Wear(_scenes.Count == 0 ? -1 : (Wearing + 1) % _scenes.Count);

    /// <summary>Wear one at random.</summary>
    public void Shuffle()
    {
        if (_scenes.Count > 1)
        {
            int pick;
            do
            {
                pick = Random.Shared.Next(_scenes.Count);
            }
            while (pick == Wearing);
            Wear(pick);
        }
    }

    /// <summary>The scenario list, and who each one belongs to.</summary>
    private void ReadManifest()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Assets", "Powder");
        var manifest = Path.Combine(folder, "scenarios.json");
        if (!File.Exists(manifest))
        {
            return;
        }

        using var note = JsonDocument.Parse(File.ReadAllText(manifest));
        if (!note.RootElement.TryGetProperty("scenarios", out var listed))
        {
            return;
        }

        foreach (var entry in listed.EnumerateArray())
        {
            var file = entry.TryGetProperty("file", out var f) ? f.GetString() : null;
            if (file is null)
            {
                continue;
            }

            var path = Path.Combine(folder, "scenarios", file);
            if (!File.Exists(path))
            {
                continue;
            }

            _scenes.Add(new Scene(
                entry.TryGetProperty("title", out var t) ? t.GetString() ?? "?" : "?",
                entry.TryGetProperty("author", out var a) ? a.GetString() ?? "?" : "?",
                path,
                entry.TryGetProperty("url", out var u) ? u.GetString() ?? "" : ""));
        }
    }

    /// <summary>The simulation thread: switch mode or scenario when asked, otherwise step and draw.</summary>
    private void Loop()
    {
        var tick = System.Diagnostics.Stopwatch.StartNew();
        var next = TimeSpan.Zero;
        var frame = TimeSpan.FromSeconds(1.0 / Rate);
        var loaded = -1;

        while (_running)
        {
            var switching = Interlocked.Exchange(ref _wantControl, 0);
            if (switching != 0)
            {
                Switch(switching > 0);
            }

            var wanted = Volatile.Read(ref _wanted);
            if (wanted != loaded)
            {
                loaded = wanted;
                Fill(wanted);
            }

            if (loaded >= 0)
            {
                ngu_powder_step(_native);
                ngu_powder_render(_native, _drawing);

                lock (_swap)
                {
                    (_drawing, _finished) = (_finished, _drawing);
                    _fresh = true;
                }
            }

            next += frame;
            var wait = next - tick.Elapsed;
            if (wait > TimeSpan.Zero)
            {
                Thread.Sleep(wait);
            }
            else if (wait < -frame)
            {
                next = tick.Elapsed;
            }
        }

        // Give the interface back before the thread that owns it goes away.
        if (_controlling)
        {
            ngu_powder_control(_native, 0);
            _controlling = false;
        }
    }

    /// <summary>Stand the interface up or down, on the simulation thread.</summary>
    private void Switch(bool on)
    {
        if (ngu_powder_control(_native, on ? 1 : 0) == 0)
        {
            return;
        }

        _controlling = on;

        var width = _width;
        var height = _height;
        if (on)
        {
            ngu_powder_view(_native, out width, out height);
        }
        else
        {
            ngu_powder_size(out width, out height);
        }

        // The bitmap belongs to the interface thread, so it is rebuilt there
        // and the buffers swapped over here — but the frame is drawn on the
        // next Present either way, so there is no window in which the old
        // bitmap is shown at the new size.
        _host?.Dispatcher.Invoke(() =>
        {
            Frame(width, height);
        });

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Read a save off disk and hand it to the simulation.</summary>
    private void Fill(int index)
    {
        if (index < 0 || index >= _scenes.Count)
        {
            return;
        }

        try
        {
            var bytes = File.ReadAllBytes(_scenes[index].File);
            ngu_powder_load(_native, bytes, bytes.Length);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Put the newest finished frame on screen.</summary>
    private void Present(object? sender, EventArgs e)
    {
        if (_canvas is null)
        {
            return;
        }

        lock (_swap)
        {
            if (!_fresh)
            {
                return;
            }

            // A mode change rebuilds both, but the thread may have finished a
            // frame at the old size in between. Dropping it costs one frame
            // and beats writing 629 pixels of row into a 612 pixel one.
            if (_finished.Length != _width * _height)
            {
                _fresh = false;
                return;
            }

            _canvas.WritePixels(
                new Int32Rect(0, 0, _width, _height), _finished, _width * 4, 0);
            _fresh = false;
        }
    }

    // ---------------------------------------------------------------------
    // Input. The host hands these window coordinates; they are turned into the
    // interface's own before being forwarded, because the picture is drawn at
    // The Powder Toy's native size and stretched to fit.
    // ---------------------------------------------------------------------

    /// <summary>Where in the interface a point in the widget falls, or null if outside it.</summary>
    /// <remarks>
    /// Undoes exactly what <see cref="Stretch.Uniform"/> did: the picture is
    /// scaled by the smaller of the two ratios and centred, so the letterbox
    /// has to come off before the scale does. Outside the picture is null
    /// rather than clamped — a click on the letterbox is a click on nothing,
    /// and clamping it would draw a line at the edge of the simulation that
    /// nobody asked for.
    /// </remarks>
    public bool Where(Point at, out int x, out int y)
    {
        x = 0;
        y = 0;
        if (_image is null || _width <= 0 || _height <= 0)
        {
            return false;
        }

        var box = _image.RenderSize;
        if (box.Width <= 0 || box.Height <= 0)
        {
            return false;
        }

        var scale = _controlling
            ? Math.Min(box.Width / _width, box.Height / _height)
            : Math.Max(box.Width / _width, box.Height / _height);

        var shownWidth = _width * scale;
        var shownHeight = _height * scale;
        var left = (box.Width - shownWidth) / 2;
        var top = (box.Height - shownHeight) / 2;

        var px = (at.X - left) / scale;
        var py = (at.Y - top) / scale;
        if (px < 0 || py < 0 || px >= _width || py >= _height)
        {
            return false;
        }

        x = (int)px;
        y = (int)py;
        return true;
    }

    /// <summary>The interface's own numbering: 1 left, 2 middle, 3 right.</summary>
    private static int Which(MouseButton button) => button switch
    {
        MouseButton.Left => 1,
        MouseButton.Middle => 2,
        MouseButton.Right => 3,
        _ => 0,
    };

    /// <summary>Report which modifiers are held, optionally hiding one.</summary>
    /// <param name="without">
    /// A modifier to report as not held. This exists for exactly one case and
    /// it matters: the interface treats <b>Alt+click as "sample the particle"</b>
    /// — it says so in its own help text — so forwarding the erase chord with
    /// Alt still set would make it sample rather than erase, which is the
    /// opposite of the button being replaced. The chord is ngu's, not the
    /// interface's, so the interface is shown the plain right-click it expects
    /// and never learns a modifier was involved.
    /// </param>
    private void Mods(ModifierKeys without = ModifierKeys.None)
    {
        var keys = Keyboard.Modifiers & ~without;
        ngu_powder_modifiers(_native,
            keys.HasFlag(ModifierKeys.Shift) ? 1 : 0,
            keys.HasFlag(ModifierKeys.Control) ? 1 : 0,
            keys.HasFlag(ModifierKeys.Alt) ? 1 : 0);
    }

    /// <summary>The mouse moved over the picture.</summary>
    public void Moved(Point at)
    {
        if (_controlling && Where(at, out var x, out var y))
        {
            Mods();
            ngu_powder_mouse_move(_native, x, y);
        }
    }

    /// <summary>A button went down. Returns false if it was not ours to take.</summary>
    /// <remarks>
    /// A plain right-click is never taken: it belongs to ngu's menu, which is
    /// the way out of control mode. <see cref="EraseChord"/> plus right is what
    /// reaches the interface as its own right-click.
    /// </remarks>
    public bool Pressed(Point at, MouseButton button)
    {
        if (!_controlling || !Where(at, out var x, out var y))
        {
            return false;
        }

        if (button == MouseButton.Right && !Keyboard.Modifiers.HasFlag(EraseChord))
        {
            return false;
        }

        Mods(button == MouseButton.Right ? EraseChord : ModifierKeys.None);
        ngu_powder_mouse_down(_native, x, y, Which(button));
        return true;
    }

    /// <summary>A button came up.</summary>
    public bool Released(Point at, MouseButton button)
    {
        if (!_controlling || !Where(at, out var x, out var y))
        {
            return false;
        }

        if (button == MouseButton.Right && !Keyboard.Modifiers.HasFlag(EraseChord))
        {
            return false;
        }

        Mods(button == MouseButton.Right ? EraseChord : ModifierKeys.None);
        ngu_powder_mouse_up(_native, x, y, Which(button));
        return true;
    }

    /// <summary>The wheel turned. This is the brush size, mostly.</summary>
    public bool Wheeled(Point at, int delta)
    {
        if (!_controlling || !Where(at, out var x, out var y))
        {
            return false;
        }

        Mods();
        ngu_powder_wheel(_native, x, y, Math.Sign(delta));
        return true;
    }

    /// <summary>A key went down or came up.</summary>
    public bool Typed(Key key, bool down)
    {
        if (!_controlling)
        {
            return false;
        }

        var (code, scan) = Keys.Translate(key);
        if (code == 0)
        {
            return false;
        }

        var keys = Keyboard.Modifiers;
        ngu_powder_key(_native, code, scan, down ? 1 : 0,
            keys.HasFlag(ModifierKeys.Shift) ? 1 : 0,
            keys.HasFlag(ModifierKeys.Control) ? 1 : 0,
            keys.HasFlag(ModifierKeys.Alt) ? 1 : 0);
        return true;
    }

    /// <summary>Text was typed, as the layout produced it.</summary>
    public bool Wrote(string text)
    {
        if (!_controlling || string.IsNullOrEmpty(text))
        {
            return false;
        }

        // Control characters arrive here as well as through Typed, and the
        // interface wants them once, as keys.
        if (text.Length == 1 && char.IsControl(text[0]))
        {
            return false;
        }

        ngu_powder_text(_native, text);
        return true;
    }

    /// <summary>WPF's idea of a key, in the numbers The Powder Toy expects.</summary>
    /// <remarks>
    /// <para>The interface was written against SDL and compares against SDL's
    /// keycodes and scancodes, so somebody has to translate. SDL's scheme is
    /// two-part and worth knowing before reading the table: a key that types a
    /// character has that character's ASCII value as its keycode — <c>'a'</c>
    /// is 97, space is 32, escape is 27 — while every other key takes its
    /// scancode with <see cref="Special"/> set. Scancodes are physical
    /// positions and are their own sequence entirely.</para>
    ///
    /// <para>Only the keys the interface actually binds are here, which is most
    /// of the alphabet: <c>H</c> hides the HUD, <c>D</c> debugs, <c>Z</c> zooms,
    /// <c>S</c> stamps, <c>L</c> loads one, <c>F</c> steps a frame, the digits
    /// pick view modes and space pauses. Anything unlisted returns zero and is
    /// simply not forwarded — better than inventing a keycode and having it
    /// mean something.</para>
    /// </remarks>
    private static class Keys
    {
        /// <summary>SDL's flag for a keycode that is a scancode rather than a character.</summary>
        private const int Special = 1 << 30;

        public static (int Code, int Scan) Translate(Key key)
        {
            // Letters. SDL keycodes are the lowercase character; scancodes run
            // A=4 through Z=29 in alphabetical order.
            if (key >= Key.A && key <= Key.Z)
            {
                var i = key - Key.A;
                return ('a' + i, 4 + i);
            }

            // The number row. Scancodes are 1..9 then 0, which is the order on
            // the keyboard rather than the order of the digits.
            if (key >= Key.D1 && key <= Key.D9)
            {
                var i = key - Key.D1;
                return ('1' + i, 30 + i);
            }
            if (key == Key.D0)
            {
                return ('0', 39);
            }

            if (key >= Key.F1 && key <= Key.F12)
            {
                var i = key - Key.F1;
                return (Special | (58 + i), 58 + i);
            }

            return key switch
            {
                Key.Space => (' ', 44),
                Key.Return => ('\r', 40),
                Key.Escape => (27, 41),
                Key.Back => ('\b', 42),
                Key.Tab => ('\t', 43),
                Key.Delete => (127, 76),

                Key.OemMinus => ('-', 45),
                Key.OemPlus => ('=', 46),
                Key.OemOpenBrackets => ('[', 47),
                Key.OemCloseBrackets => (']', 48),
                Key.OemBackslash or Key.OemPipe => ('\\', 49),
                Key.OemSemicolon => (';', 51),
                Key.OemQuotes => ('\'', 52),
                Key.OemTilde => ('`', 53),
                Key.OemComma => (',', 54),
                Key.OemPeriod => ('.', 55),
                Key.OemQuestion => ('/', 56),

                Key.Insert => (Special | 73, 73),
                Key.Home => (Special | 74, 74),
                Key.PageUp => (Special | 75, 75),
                Key.End => (Special | 77, 77),
                Key.PageDown => (Special | 78, 78),
                Key.Right => (Special | 79, 79),
                Key.Left => (Special | 80, 80),
                Key.Down => (Special | 81, 81),
                Key.Up => (Special | 82, 82),

                // The modifiers are forwarded as keys as well as being reported
                // through ngu_powder_modifiers, because the interface watches
                // for them being pressed and released as events of their own —
                // holding Ctrl changes what the brush is about to do, and it
                // has to see that happen rather than only be told afterwards.
                Key.LeftCtrl => (Special | 224, 224),
                Key.LeftShift => (Special | 225, 225),
                Key.LeftAlt => (Special | 226, 226),
                Key.RightCtrl => (Special | 228, 228),
                Key.RightShift => (Special | 229, 229),
                Key.RightAlt => (Special | 230, 230),

                _ => (0, 0),
            };
        }
    }

    public void Dispose() => Stop();
}
