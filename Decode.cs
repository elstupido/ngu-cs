using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ngu;

/// <summary>
/// Turns a packed art clip back into frames, using the H.264 decoder Windows
/// already ships.
/// </summary>
/// <remarks>
/// <para>A clip is colour stacked over alpha: the art's RGB in the top half of
/// each video frame and its alpha channel as greyscale in the bottom half,
/// because H.264 has no alpha of its own. <c>tools/BuildArt</c> writes that
/// layout; this is the only other code that knows about it.</para>
///
/// <para>Media Foundation rather than a bundled decoder, for the same reason
/// <see cref="Acrylic"/> and <see cref="Steam"/> are hand-rolled: the game has
/// no packages, and the OS already knows how to do this. The interop below is
/// long but not deep — a COM interface is its vtable, so every method ahead of
/// the ones actually called has to be declared to put them at the right slots.
/// The placeholders are never invoked; their position is their meaning.</para>
///
/// <para>Everything degrades to null, never throws past its own boundary. On an
/// N edition of Windows without the Media Feature Pack there is no H.264
/// decoder at all — the skin quietly falls back to type, which is the same
/// answer the game has always had for missing art.</para>
///
/// <para>Three things in here were learned the hard way, and each one costs a
/// sheared or washed-out picture if undone:</para>
/// <list type="bullet">
/// <item>The reader needs <b>advanced</b> video processing
/// (<c>MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING</c>) — the older
/// enable flag neither converts to RGB32 reliably nor hands out 2D
/// buffers.</item>
/// <item>The stride is the decoder's, not the media type's. The surface is
/// aligned to macroblocks — a 140-wide frame comes back 576 bytes per row where
/// the declared stride says 560 — and only <c>IMF2DBuffer.Lock2D</c> on the
/// sample's own buffer tells the truth. <c>ConvertToContiguousBuffer</c> hands
/// back a copy with no 2D interface at all.</item>
/// <item>Colour range is left alone on both sides. The clips are encoded
/// untagged and decoded untagged; setting <c>MF_MT_VIDEO_NOMINAL_RANGE</c> to
/// full made every measurement worse, because the converter already
/// compensates.</item>
/// </list>
/// </remarks>
internal static class Decode
{
    /// <summary>
    /// Every frame of a packed clip, unpacked to BGRA and frozen, or null if
    /// anything at all went wrong.
    /// </summary>
    public static List<BitmapSource>? Clip(string path)
    {
        if (!Start())
        {
            return null;
        }

        try
        {
            return Read(path, firstOnly: false);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Just the first frame, for previews — the digit at rest, which is where
    /// every clip starts.
    /// </summary>
    /// <remarks>
    /// <para><paramref name="maxWidth"/> is a ceiling, not a size. A clip is
    /// decoded at whatever it was authored at, and this only shrinks a frame
    /// that came back larger than the caller can use. Zero means "however big
    /// it is".</para>
    ///
    /// <para>It reads as a ceiling because the packed digit clips are already
    /// thumbnail-sized — a hundred to a hundred and forty across — and a
    /// preview asking for more than that used to get a <see
    /// cref="TransformedBitmap"/> enlarging it. That cost work and gave a
    /// softer picture than doing nothing, since the tile's own
    /// <c>Stretch</c> scales it to fit either way and filters better from the
    /// original than from an already-stretched copy.</para>
    /// </remarks>
    public static BitmapSource? FirstFrame(string path, int maxWidth)
    {
        if (!Start())
        {
            return null;
        }

        try
        {
            var frames = Read(path, firstOnly: true);
            if (frames is not [{ } frame, ..])
            {
                return null;
            }

            var scale = maxWidth / (double)frame.PixelWidth;
            if (maxWidth <= 0 || scale >= 1.0)
            {
                // Already frozen where it was created, so handing it straight
                // back is legal from any thread.
                return frame;
            }

            var scaled = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
            scaled.Freeze();
            return scaled;
        }
        catch
        {
            return null;
        }
    }

    // ------------------------------------------------------------------------

    private static List<BitmapSource>? Read(string path, bool firstOnly)
    {
        if (Mf.MFCreateAttributes(out var attributes, 1) < 0)
        {
            return null;
        }

        IMFSourceReader? reader = null;
        IMFMediaType? want = null;
        IMFMediaType? actual = null;
        try
        {
            var advanced = Mf.AdvancedVideoProcessing;
            attributes.SetUINT32(ref advanced, 1);

            if (Mf.MFCreateSourceReaderFromURL(path, attributes, out reader) < 0)
            {
                return null;
            }
            reader.SetStreamSelection(Mf.FirstVideoStream, true);

            // Ask for RGB32 and let the reader build whatever conversion chain
            // that takes. This is the whole of the colour handling.
            if (Mf.MFCreateMediaType(out want) < 0)
            {
                return null;
            }
            var major = Mf.MajorType;
            var video = Mf.TypeVideo;
            var subtype = Mf.Subtype;
            var rgb = Mf.Rgb32;
            want.SetGUID(ref major, ref video);
            want.SetGUID(ref subtype, ref rgb);
            if (reader.SetCurrentMediaType(Mf.FirstVideoStream, IntPtr.Zero, want) < 0)
            {
                return null;
            }

            if (reader.GetCurrentMediaType(Mf.FirstVideoStream, out actual) < 0)
            {
                return null;
            }
            var sizeKey = Mf.FrameSize;
            if (actual.GetUINT64(ref sizeKey, out var packed) < 0)
            {
                return null;
            }
            var width = (int)(packed >> 32);
            var height = (int)(packed & 0xFFFFFFFF);
            var half = height / 2;
            if (width <= 0 || half <= 0)
            {
                return null;
            }

            var stride = width * 4;
            var frames = new List<BitmapSource>();
            var bgra = new byte[stride * half];

            while (true)
            {
                if (reader.ReadSample(Mf.FirstVideoStream, 0, out _, out var flags,
                        out _, out var sample) < 0)
                {
                    return null;
                }
                if ((flags & Mf.EndOfStream) != 0 || sample is null)
                {
                    break;
                }

                var got = Unpack(sample, width, height, half, stride, bgra);
                Marshal.ReleaseComObject(sample);
                if (!got)
                {
                    return null;
                }

                var frame = BitmapSource.Create(
                    width, half, 96, 96, PixelFormats.Bgra32, null, bgra, stride);
                frame.Freeze();
                frames.Add(frame);

                if (firstOnly)
                {
                    break;
                }
            }

            return frames.Count > 0 ? frames : null;
        }
        finally
        {
            if (actual is not null) Marshal.ReleaseComObject(actual);
            if (want is not null) Marshal.ReleaseComObject(want);
            if (reader is not null) Marshal.ReleaseComObject(reader);
            Marshal.ReleaseComObject(attributes);
        }
    }

    /// <summary>
    /// One decoded sample into one BGRA frame: colour from the top half of the
    /// picture, alpha from the greyscale bottom half.
    /// </summary>
    private static bool Unpack(
        IMFSample sample, int width, int height, int half, int stride, byte[] bgra)
    {
        if (sample.GetBufferByIndex(0, out var buffer) < 0)
        {
            return false;
        }

        try
        {
            // The 2D view, for the real pitch — see the remarks up top.
            if (buffer is not IMF2DBuffer flat
                || flat.Lock2D(out var scan, out var pitch) < 0)
            {
                return false;
            }

            try
            {
                // scanline0 is the top row of the picture and pitch steps to
                // the next, negative when the surface is stored bottom-up, so
                // walking by pitch is picture order either way.
                unsafe
                {
                    var b = (byte*)scan;
                    for (var y = 0; y < half; y++)
                    {
                        var colour = b + (long)y * pitch;
                        var alpha = b + (long)(y + half) * pitch;
                        for (var x = 0; x < width; x++)
                        {
                            var s = x * 4;
                            var d = y * stride + s;
                            bgra[d + 0] = colour[s + 0];
                            bgra[d + 1] = colour[s + 1];
                            bgra[d + 2] = colour[s + 2];
                            bgra[d + 3] = alpha[s + 1];   // grey — any channel
                        }
                    }
                }
                return true;
            }
            finally
            {
                flat.Unlock2D();
            }
        }
        finally
        {
            Marshal.ReleaseComObject(buffer);
        }
    }

    // ------------------------------------------------------------------------

    private static int _started;

    /// <summary>
    /// Bring Media Foundation up once, the first time any clip is asked for.
    /// </summary>
    /// <remarks>
    /// Never shut down. The pairing rule says every MFStartup wants an
    /// MFShutdown, but decodes can be in flight on worker threads when the
    /// window closes, and a shutdown racing a reader is a crash on exit in
    /// exchange for releasing something the process's death releases anyway.
    /// </remarks>
    private static bool Start()
    {
        if (Volatile.Read(ref _started) == 1)
        {
            return true;
        }

        try
        {
            if (Mf.MFStartup(Mf.Version) < 0)
            {
                return false;
            }
            Interlocked.Exchange(ref _started, 1);
            return true;
        }
        catch
        {
            // mfplat.dll itself missing — an N edition without the Media
            // Feature Pack. Type it is.
            return false;
        }
    }
}

// ============================================================================
//  The Media Foundation surface this file needs, and none it does not.
// ============================================================================

internal static class Mf
{
    /// <summary>MF_SDK_VERSION high word, MF_API_VERSION low.</summary>
    public const uint Version = 0x00020070;

    public const uint FirstVideoStream = 0xFFFFFFFC;
    public const uint EndOfStream = 0x2;

    public static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    public static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    public static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    public static readonly Guid TypeVideo = new("73646976-0000-0010-8000-00aa00389b71");

    /// <summary>RGB32 — D3DFMT_X8R8G8B8, BGRX in memory.</summary>
    public static readonly Guid Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");

    /// <summary>
    /// MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING. The plain
    /// ENABLE_VIDEO_PROCESSING is not enough — see the remarks on
    /// <see cref="Decode"/>.
    /// </summary>
    public static readonly Guid AdvancedVideoProcessing =
        new("0f81da2c-b537-4672-a8b2-a681b17307a3");

    [DllImport("mfplat.dll")] public static extern int MFStartup(uint version, uint flags = 0);
    [DllImport("mfplat.dll")] public static extern int MFCreateAttributes(out IMFAttributes attributes, uint initial);
    [DllImport("mfplat.dll")] public static extern int MFCreateMediaType(out IMFMediaType type);

    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
    public static extern int MFCreateSourceReaderFromURL(
        string url, IMFAttributes? attributes, out IMFSourceReader reader);
}

[ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFAttributes
{
    void GetItem();
    void GetItemType();
    void CompareItem();
    void Compare();
    void GetUINT32();
    void GetUINT64();
    void GetDouble();
    void GetGUID();
    void GetStringLength();
    void GetString();
    void GetAllocatedString();
    void GetBlobSize();
    void GetBlob();
    void GetAllocatedBlob();
    void GetUnknown();
    void SetItem();
    void DeleteItem();
    void DeleteAllItems();
    [PreserveSig] int SetUINT32([In] ref Guid key, uint value);
    void SetUINT64();
    void SetDouble();
    void SetGUID();
    void SetString();
    void SetBlob();
    void SetUnknown();
    void LockStore();
    void UnlockStore();
    void GetCount();
    void GetItemByIndex();
    void CopyAllItems();
}

[ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFMediaType
{
    // IMFAttributes' thirty slots, then IMFMediaType's own.
    void GetItem();
    void GetItemType();
    void CompareItem();
    void Compare();
    void GetUINT32();
    [PreserveSig] int GetUINT64([In] ref Guid key, out ulong value);
    void GetDouble();
    void GetGUID();
    void GetStringLength();
    void GetString();
    void GetAllocatedString();
    void GetBlobSize();
    void GetBlob();
    void GetAllocatedBlob();
    void GetUnknown();
    void SetItem();
    void DeleteItem();
    void DeleteAllItems();
    [PreserveSig] int SetUINT32([In] ref Guid key, uint value);
    void SetUINT64();
    void SetDouble();
    [PreserveSig] int SetGUID([In] ref Guid key, [In] ref Guid value);
    void SetString();
    void SetBlob();
    void SetUnknown();
    void LockStore();
    void UnlockStore();
    void GetCount();
    void GetItemByIndex();
    void CopyAllItems();
    void GetMajorType();
    void IsCompressedFormat();
    void IsEqual();
    void GetRepresentation();
    void FreeRepresentation();
}

[ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFSourceReader
{
    void GetStreamSelection();
    [PreserveSig] int SetStreamSelection(uint stream, [MarshalAs(UnmanagedType.Bool)] bool selected);
    void GetNativeMediaType();
    [PreserveSig] int GetCurrentMediaType(uint stream, out IMFMediaType type);
    [PreserveSig] int SetCurrentMediaType(uint stream, IntPtr reserved, IMFMediaType type);
    void SetCurrentPosition();
    [PreserveSig] int ReadSample(uint stream, uint flags, out uint actualStream,
        out uint streamFlags, out long timestamp, out IMFSample? sample);
    void Flush();
    void GetServiceForStream();
    void GetPresentationAttribute();
}

[ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFSample
{
    // IMFAttributes' thirty slots, then IMFSample's own.
    void GetItem();
    void GetItemType();
    void CompareItem();
    void Compare();
    void GetUINT32();
    void GetUINT64();
    void GetDouble();
    void GetGUID();
    void GetStringLength();
    void GetString();
    void GetAllocatedString();
    void GetBlobSize();
    void GetBlob();
    void GetAllocatedBlob();
    void GetUnknown();
    void SetItem();
    void DeleteItem();
    void DeleteAllItems();
    void SetUINT32();
    void SetUINT64();
    void SetDouble();
    void SetGUID();
    void SetString();
    void SetBlob();
    void SetUnknown();
    void LockStore();
    void UnlockStore();
    void GetCount();
    void GetItemByIndex();
    void CopyAllItems();
    void GetSampleFlags();
    void SetSampleFlags();
    void GetSampleTime();
    void SetSampleTime();
    void GetSampleDuration();
    void SetSampleDuration();
    void GetBufferCount();
    [PreserveSig] int GetBufferByIndex(uint index, out IMFMediaBuffer buffer);
    void ConvertToContiguousBuffer();
    void AddBuffer();
    void RemoveBufferByIndex();
    void RemoveAllBuffers();
    void GetTotalLength();
    void CopyToBuffer();
}

[ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFMediaBuffer
{
    [PreserveSig] int Lock(out IntPtr buffer, out uint maxLength, out uint currentLength);
    [PreserveSig] int Unlock();
    [PreserveSig] int GetCurrentLength(out uint length);
    void SetCurrentLength();
    void GetMaxLength();
}

/// <summary>
/// The stride-aware view of a decoded frame. The one interface that reports the
/// surface's real pitch — see the remarks on <see cref="Decode"/>.
/// </summary>
[ComImport, Guid("7dc9d5f9-9ed9-44ec-9bbf-0600bb589fbb"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMF2DBuffer
{
    [PreserveSig] int Lock2D(out IntPtr scanline0, out int pitch);
    [PreserveSig] int Unlock2D();
    [PreserveSig] int GetScanline0AndPitch(out IntPtr scanline0, out int pitch);
    void IsContiguousFormat();
    void GetContiguousLength();
    void ContiguousCopyTo();
    void ContiguousCopyFrom();
}
