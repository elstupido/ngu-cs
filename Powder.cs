using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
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
/// <para><b>No window, no interface.</b> Upstream is an SDL2 application whose
/// <c>main</c> owns a window and an event loop, and that is exactly the part
/// not wanted here. <c>ngupowder.dll</c> is a C ABI over the simulation and
/// renderer alone — no SDL, no GUI, no scripting engine, no network — so what
/// arrives is a framebuffer and nothing else. There is no menu bar to hide and
/// no toolbar to crop off. See <c>native/powder/README.md</c> for how it is
/// built and what the licence asks of us in return.</para>
///
/// <para><b>The simulation runs on its own thread.</b> A heavy scenario costs
/// upwards of ten milliseconds a frame, which is most of a frame budget spent
/// on the wallpaper, so it never touches the dispatcher. The thread steps and
/// draws into a buffer; the interface picks up whichever buffer was finished
/// last. If the simulation cannot keep up it simply produces fewer frames, and
/// the number in front is never made to wait for it.</para>
///
/// <para><b>Resize costs nothing, by construction.</b> The simulation is a
/// fixed 612×384 — upstream's <c>CELLS</c> is a compile-time constant and no
/// build option moves it — so the bitmap is allocated once and never again.
/// Resizing the widget changes only how that bitmap is stretched, which is a
/// transform on the compositor and not a reallocation, a re-decode or a
/// restart. Dragging a corner does not disturb the simulation at all: the
/// scenario carries on, at the same speed, while the frame it is drawn into
/// changes shape around it. That is the whole reason the picture is a
/// <see cref="WriteableBitmap"/> behind an <see cref="Image"/> rather than
/// anything cleverer.</para>
///
/// <para><b>Nothing exists until it is asked for</b>, as with
/// <see cref="Milk"/>: the thread, the bitmap and the native instance are all
/// built in <see cref="Start"/> and all destroyed in <see cref="Stop"/>.</para>
/// </remarks>
internal sealed class Powder : IDisposable
{
    private const string Library = "ngupowder.dll";

    // Frames a second the simulation is asked for. Sixty is what The Powder
    // Toy itself targets, and above it the extra frames are not visible.
    private const int Rate = 60;

    /// <summary>
    /// Teach the runtime where the native library actually lives.
    /// </summary>
    /// <remarks>
    /// <para><see cref="DllImportAttribute"/> searches the folder the
    /// executable is in and then the system paths, and the library is in
    /// neither: it sits in <c>Assets\Powder</c> beside the scenarios it plays
    /// and the attribution that has to travel with them. Without this the
    /// import fails with the library sitting right there, which reads as a
    /// broken installation rather than a lookup that was never told where to
    /// look.</para>
    ///
    /// <para>Keeping it filed with its own things rather than loose in the
    /// game root is the point. A GPL library, its scenarios, its manifest and
    /// its licence are one delivery, and a build that drops any of them should
    /// be obviously wrong rather than quietly incomplete.</para>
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

    [DllImport(Library)] private static extern IntPtr ngu_powder_new();
    [DllImport(Library)] private static extern void ngu_powder_free(IntPtr self);
    [DllImport(Library)] private static extern void ngu_powder_size(out int width, out int height);
    [DllImport(Library)] private static extern int ngu_powder_load(IntPtr self, byte[] data, int length);
    [DllImport(Library)] private static extern void ngu_powder_step(IntPtr self);
    [DllImport(Library)] private static extern void ngu_powder_render(IntPtr self, uint[] pixels);
    [DllImport(Library)] private static extern int ngu_powder_parts(IntPtr self);

    /// <summary>One scenario: a save, and the person it belongs to.</summary>
    /// <remarks>
    /// <para><b>The author is carried everywhere and shown in one place.</b>
    /// These saves are not ours and are not GPL — they are somebody's work,
    /// taken from the save browser at powdertoy.co.uk, and the licence on the
    /// engine says nothing about them. So the name travels with the file from
    /// the manifest into <see cref="Credits"/>, which is where it is read.</para>
    ///
    /// <para>It is deliberately <b>not</b> in <see cref="Label"/>. This is a
    /// game about a number, and the powder is the thing the number stands in
    /// front of; a username set over the artwork is a caption on a painting
    /// nobody asked for. Crediting somebody properly and captioning the
    /// wallpaper with their handle are different acts, and only the first one
    /// is owed. The full chain still ships in
    /// <c>Assets\Powder\ATTRIBUTION.md</c>, unsummarised.</para>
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

    // Two buffers and a swap. The simulation thread draws into one while the
    // interface reads the other, and the only thing done under the lock is
    // exchanging the two references — never a copy, so neither side is made to
    // wait on the other's frame.
    private uint[] _drawing = [];
    private uint[] _finished = [];
    private readonly Lock _swap = new();
    private bool _fresh;

    /// <summary>Which scenario to load next, set from the interface thread.</summary>
    private int _wanted = -1;

    /// <summary>Is it up and drawing?</summary>
    public bool Ready { get; private set; }

    /// <summary>Why it is not, if it is not.</summary>
    /// <remarks>
    /// The library can simply be absent — a portable build assembled by hand,
    /// a depot that did not take the native file — and a visualiser that
    /// silently does nothing is the worst version of that. Whoever turned the
    /// mode on gets told, exactly as they would for a missing browser runtime.
    /// </remarks>
    public string? Trouble { get; private set; }

    /// <summary>Every scenario found, in the order the picker indexes them.</summary>
    public IReadOnlyList<Scene> Scenes => _scenes;

    /// <summary>Which one is on, or -1 before one has been chosen.</summary>
    public int Wearing { get; private set; } = -1;

    /// <summary>Raised when the scenario changes, including the first one.</summary>
    public event EventHandler? Changed;

    /// <summary>Build the simulation and start it inside the given layer.</summary>
    /// <param name="into">The layer it should fill, behind the digits.</param>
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

            // Asked rather than assumed: the dimensions belong to upstream's
            // build, and a constant repeated here would be a constant that can
            // silently stop being true.
            ngu_powder_size(out _width, out _height);

            _native = ngu_powder_new();
            if (_native == IntPtr.Zero)
            {
                Trouble = "The powder simulation could not be created.";
                return false;
            }

            _drawing = new uint[_width * _height];
            _finished = new uint[_width * _height];

            _canvas = new WriteableBitmap(_width, _height, 96, 96, PixelFormats.Bgra32, null);
            _image = new Image
            {
                Source = _canvas,
                // The simulation is a fixed size and the widget is not, so the
                // picture is stretched to cover whatever shape it is given and
                // cropped rather than letterboxed or squashed. Wallpaper
                // behaviour: it always fills, and it never distorts.
                Stretch = Stretch.UniformToFill,
                IsHitTestVisible = false,
            };
            // Upscaled two-ish times from 612 across. Linear rather than
            // nearest, because the sand is a texture here and not the subject
            // — the number is the subject — and hard pixel edges behind it
            // read as noise.
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);

            into.Children.Insert(0, _image);

            Wear(0);

            _running = true;
            _thread = new Thread(Loop)
            {
                IsBackground = true,
                Name = "ngu powder",
                // Below the interface on purpose. Wallpaper never wins a
                // fight with the thing it is behind.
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

    /// <summary>Take it all down, thread and native instance and all.</summary>
    public void Stop()
    {
        Ready = false;
        CompositionTarget.Rendering -= Present;

        _running = false;
        // Joined rather than abandoned: the thread is inside native code that
        // owns the simulation, and freeing that out from underneath it is how
        // a tidy shutdown becomes a crash on the way out.
        _thread?.Join(TimeSpan.FromSeconds(2));
        _thread = null;

        if (_native != IntPtr.Zero)
        {
            ngu_powder_free(_native);
            _native = IntPtr.Zero;
        }

        if (_image is not null)
        {
            _host?.Children.Remove(_image);
            _image = null;
        }

        _canvas = null;
        _drawing = [];
        _finished = [];
        _host = null;
        Wearing = -1;
    }

    /// <summary>Load the scenario at this index.</summary>
    /// <param name="index">A position in <see cref="Scenes"/>.</param>
    /// <remarks>
    /// Handed to the simulation thread as a request rather than acted on here,
    /// because loading a save clears and repopulates the whole simulation and
    /// that must not happen underneath a step already in progress.
    /// </remarks>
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

    /// <summary>The simulation thread: load when asked, otherwise step and draw.</summary>
    private void Loop()
    {
        var tick = System.Diagnostics.Stopwatch.StartNew();
        var next = TimeSpan.Zero;
        var frame = TimeSpan.FromSeconds(1.0 / Rate);
        var loaded = -1;

        while (_running)
        {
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

            // Paced against a running clock rather than by sleeping a fixed
            // amount, so a scenario that takes eleven milliseconds to step and
            // one that takes two both arrive at sixty a second. A simulation
            // too heavy to keep up falls behind honestly instead of queueing.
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
            // A save that will not read leaves whatever was on before. There
            // is nothing useful to say about it from the wallpaper.
        }
    }

    /// <summary>Put the newest finished frame on screen.</summary>
    /// <remarks>
    /// On the compositor's own tick rather than a timer, so the copy lands in
    /// step with the frame WPF is about to draw. Nothing happens at all unless
    /// the simulation has finished something new, which is what keeps a
    /// scenario stepping at eleven milliseconds from costing the interface
    /// anything at sixty.
    /// </remarks>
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

            _canvas.WritePixels(
                new Int32Rect(0, 0, _width, _height), _finished, _width * 4, 0);
            _fresh = false;
        }
    }

    public void Dispose() => Stop();
}
