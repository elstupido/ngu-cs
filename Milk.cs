using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Ngu;

/// <summary>
/// MilkDrop, behind the number.
/// </summary>
/// <remarks>
/// <para><b>Why a browser.</b> MilkDrop's whole character is a feedback loop:
/// keep the last frame, warp it through a mesh, fade it, draw over it, keep
/// that. A WPF <see cref="System.Windows.Media.Effects.ShaderEffect"/> is a
/// single pass with no render target of its own, so the one thing MilkDrop is
/// made of is the one thing this app cannot do. A pond simulated on the CPU got
/// some of the way there and then stopped being worth tuning — the lesson being
/// that the answer was never a better hand-rolled effect, it was somebody
/// else's engine.</para>
///
/// <para><b>Butterchurn</b> is Jordan Berg's WebGL reimplementation of it, MIT
/// licensed, and it runs the real presets — per-frame and per-pixel equations,
/// custom waves and shapes, warp and composite shaders. A hundred of them ship
/// here in under a megabyte, which is nothing beside two hundred megabytes of
/// digit art. The alternative was libprojectM, which is the more faithful
/// engine and the wrong shape for this: OpenGL only, so reaching WPF means a
/// vendor interop extension into a D3D9 surface or a read-back stall every
/// frame, plus native binaries per architecture in the Steam depot and no .NET
/// binding to start from.</para>
///
/// <para><b>Nothing exists until it is asked for.</b> The control, the
/// environment and the browser process are all built in <see cref="Start"/> and
/// all destroyed in <see cref="Stop"/>. Turn the visualiser off and the whole
/// Chromium process tree goes with it; the widget is back to what it was.</para>
///
/// <para><b>The digits do not feed it.</b> They used to — the pond was seeded
/// from each glyph's own outline — and separating them is what let the
/// visualiser become somebody else's engine instead of ours. The number sits in
/// front, and the music drives what is behind it.</para>
/// </remarks>
internal sealed class Milk : IDisposable
{
    /// <summary>Samples handed over per frame. What Butterchurn's audio wants.</summary>
    /// <remarks>
    /// Its processor takes 1024 unsigned bytes per channel, mid grey for
    /// silence, which is the shape a Web Audio analyser hands out. Ours comes
    /// off WASAPI instead but arrives in the same clothes.
    /// </remarks>
    public const int Samples = 1024;

    /// <summary>
    /// A name for the folder the page is served from. Not a real host, and
    /// nothing resolves it: it exists so the page has an origin, because a
    /// page loaded from a file has no origin and WebGL and script loading both
    /// care about that.
    /// </summary>
    private const string Origin = "ngu.milk";

    private WebView2CompositionControl? _view;
    private CoreWebView2Environment? _shell;
    private Panel? _host;

    private readonly float[] _window = new float[Samples];
    private readonly byte[] _bytes = new byte[Samples];

    /// <summary>Is the page up and drawing?</summary>
    public bool Ready { get; private set; }

    /// <summary>Why it is not, if it is not.</summary>
    /// <remarks>
    /// The runtime can simply be absent — it ships with Windows 11 and is
    /// evergreen, but neither of those is a guarantee — and a visualiser that
    /// silently does nothing is the worst version of that. Whoever turned the
    /// mode on gets told.
    /// </remarks>
    public string? Trouble { get; private set; }

    /// <summary>Every preset the page found, in the order it will index them.</summary>
    /// <remarks>
    /// The page owns the list, because the page owns the preset packs — they are
    /// JavaScript modules and there is no reading them from here. It reports the
    /// names once, on the way up, and this is that report. Empty until then.
    /// </remarks>
    public IReadOnlyList<string> Names { get; private set; } = [];

    /// <summary>Which one is on, or -1 before the page has said.</summary>
    public int Wearing { get; private set; } = -1;

    /// <summary>Raised when the page reports a change, including the first one.</summary>
    public event EventHandler? Changed;

    /// <summary>Build the browser and start the visualiser inside it.</summary>
    /// <param name="into">The layer it should fill, behind the digits.</param>
    public async Task Start(Panel into)
    {
        if (_view is not null)
        {
            return;
        }

        _host = into;

        try
        {
            // Its own profile folder, beside the save. The default is next to
            // the executable, which on Steam is a directory the game should not
            // be writing to.
            var profile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ngu",
                "web");
            Directory.CreateDirectory(profile);

            // No first-run experience, no crash reporting home, and no
            // background updater running while the widget is open.
            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments = "--disable-features=msWebOOUI,msPdfOOUI",
            };

            _shell = await CoreWebView2Environment.CreateAsync(null, profile, options);

            // The composition control rather than the plain one, and this is
            // the difference between working and not: the ordinary WebView2 is
            // an HwndHost, and a windowed child always paints over WPF content
            // whatever the visual tree says. That would put the browser in
            // front of the number. This one composes into the tree properly, so
            // the digits stay where they belong.
            var view = new WebView2CompositionControl
            {
                DefaultBackgroundColor = System.Drawing.Color.Transparent,
                IsHitTestVisible = false,
            };

            into.Children.Insert(0, view);
            _view = view;

            await view.EnsureCoreWebView2Async(_shell);

            var core = view.CoreWebView2;
            var settings = core.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsSwipeNavigationEnabled = false;

            core.WebMessageReceived += Heard;

            // The assets are files on disk, served as if from a host. DenyCors
            // because the page fetches nothing: two scripts and itself.
            var assets = Path.Combine(AppContext.BaseDirectory, "Assets", "Milk");
            core.SetVirtualHostNameToFolderMapping(
                Origin, assets, CoreWebView2HostResourceAccessKind.DenyCors);

            core.Navigate($"https://{Origin}/milk.html");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Trouble = "The WebView2 runtime is not installed.";
            Stop();
        }
        catch (Exception bad)
        {
            Trouble = bad.Message;
            Stop();
        }
    }

    /// <summary>Take it all down, browser and all.</summary>
    public void Stop()
    {
        Ready = false;
        Names = [];
        Wearing = -1;

        if (_view is { } view)
        {
            if (view.CoreWebView2 is { } core)
            {
                core.WebMessageReceived -= Heard;
            }

            _host?.Children.Remove(view);

            // Disposing the control ends the browser process it owns. That is
            // the whole point of the mode being built on demand: with it gone
            // the widget is back to a few tens of megabytes.
            view.Dispose();
            _view = null;
        }

        _shell = null;
        _host = null;
    }

    /// <summary>Hand the page the newest window of what is playing.</summary>
    /// <remarks>
    /// <para>Base64 over the page's message channel, which for one window a
    /// frame is about eighty kilobytes a second — far below anything worth
    /// building a shared buffer for.</para>
    ///
    /// <para>Mid grey is silence, because that is the convention Butterchurn's
    /// audio inherited from a Web Audio analyser, and the whole point of
    /// arriving in the same clothes as one is that nothing downstream has to
    /// know where this came from.</para>
    /// </remarks>
    public void Feed(Listen ears)
    {
        if (!Ready || _view?.CoreWebView2 is not { } core)
        {
            return;
        }

        var got = ears.Newest(_window);
        if (got <= 0)
        {
            return;
        }

        for (var i = 0; i < Samples; i++)
        {
            var sample = i < got ? _window[i] : 0f;
            _bytes[i] = (byte)Math.Clamp((sample * 127f) + 128f, 0f, 255f);
        }

        core.PostWebMessageAsString(Convert.ToBase64String(_bytes));
    }

    /// <summary>Wear the preset at this index.</summary>
    /// <param name="index">A position in <see cref="Names"/>.</param>
    /// <param name="blend">Seconds to cross-fade over. Zero cuts.</param>
    public void Wear(int index, double blend = 2.0) =>
        Ask($$"""{"kind":"wear","index":{{index}},"blend":{{blend.ToString(Invariant)}}}""");

    /// <summary>Wear the next preset along.</summary>
    public void Next() => Ask("""{"kind":"next"}""");

    /// <summary>Wear one at random.</summary>
    public void Shuffle() => Ask("""{"kind":"random"}""");

    private static readonly System.Globalization.CultureInfo Invariant =
        System.Globalization.CultureInfo.InvariantCulture;

    private void Ask(string what)
    {
        if (Ready)
        {
            _view?.CoreWebView2?.PostWebMessageAsJson(what);
        }
    }

    private void Heard(object? sender, CoreWebView2WebMessageReceivedEventArgs said)
    {
        // Our own page, but still a browser: what comes back is read for what it
        // reports and never acted on as an instruction.
        try
        {
            using var note = System.Text.Json.JsonDocument.Parse(
                said.TryGetWebMessageAsString());
            var root = note.RootElement;

            if (!root.TryGetProperty("kind", out var kind))
            {
                return;
            }

            switch (kind.GetString())
            {
                case "ready":
                    if (root.TryGetProperty("names", out var names))
                    {
                        var found = new List<string>(names.GetArrayLength());
                        foreach (var name in names.EnumerateArray())
                        {
                            found.Add(name.GetString() ?? "?");
                        }
                        Names = found;
                    }
                    if (root.TryGetProperty("index", out var worn))
                    {
                        Wearing = worn.GetInt32();
                    }
                    Ready = true;
                    break;

                case "wearing":
                    if (root.TryGetProperty("index", out var at))
                    {
                        Wearing = at.GetInt32();
                    }
                    break;

                case "dead":
                    Ready = false;
                    Trouble = root.TryGetProperty("why", out var why)
                        ? why.GetString()
                        : "the visualiser stopped";
                    break;

                default:
                    return;
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // Not ours, or malformed. There is nothing to do about it and
            // nothing it can break.
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => Stop();
}
