using System.Globalization;

namespace Ngu;

internal static class Check
{
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--fft")
        {
            return FftAgainstDirectTransform();
        }

        if (args.Length < 1)
        {
            Console.Error.WriteLine("usage: beatcheck <file.f64> [hop] [frame]   |   beatcheck --fft");
            return 1;
        }

        var hop = args.Length > 1 ? int.Parse(args[1]) : 512;
        var frame = args.Length > 2 ? int.Parse(args[2]) : 1024;

        var bytes = File.ReadAllBytes(args[0]);
        var samples = new double[bytes.Length / sizeof(double)];
        Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * sizeof(double));

        // Two stages driven separately, exactly as the C++ harness does it, so
        // the onset function and the tracker can be blamed independently.
        var onset = new Onset(hop, frame);
        var beat = new Beat(hop, frame);

        var output = new System.Text.StringBuilder();
        output.Append("hop,odf,cumulative,tempo,beat\n");

        var hops = samples.Length / hop;
        for (var i = 0; i < hops; i++)
        {
            var change = onset.Next(samples.AsSpan(i * hop, hop));
            var due = beat.Feed(change);

            output.Append(i.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(change.ToString("G17", CultureInfo.InvariantCulture)).Append(',')
                  .Append(beat.Score.ToString("G17", CultureInfo.InvariantCulture)).Append(',')
                  .Append(beat.Tempo.ToString("G17", CultureInfo.InvariantCulture)).Append(',')
                  .Append(due ? '1' : '0').Append('\n');
        }

        Console.Out.Write(output.ToString());
        return 0;
    }

    /// <summary>
    /// The radix-two transform against a direct one, which is the whole
    /// justification for having written it out by hand.
    /// </summary>
    private static int FftAgainstDirectTransform()
    {
        var bad = 0;

        foreach (var n in new[] { 8, 64, 1024 })
        {
            var rng = new Random(20260820);
            var re = new double[n];
            var im = new double[n];
            var re0 = new double[n];
            var im0 = new double[n];

            for (var i = 0; i < n; i++)
            {
                re[i] = re0[i] = rng.NextDouble() * 2 - 1;
                im[i] = im0[i] = rng.NextDouble() * 2 - 1;
            }

            var fft = new Fft(n);
            fft.Forward(re, im);

            var worst = 0.0;
            for (var k = 0; k < n; k++)
            {
                double sr = 0, si = 0;
                for (var t = 0; t < n; t++)
                {
                    var a = -2.0 * Math.PI * k * t / n;
                    var c = Math.Cos(a);
                    var s = Math.Sin(a);
                    sr += (re0[t] * c) - (im0[t] * s);
                    si += (re0[t] * s) + (im0[t] * c);
                }
                worst = Math.Max(worst, Math.Max(Math.Abs(sr - re[k]), Math.Abs(si - im[k])));
            }

            // Round trip: forward then unscaled inverse must give back n times
            // the input, which is the convention Beat's autocorrelation relies on.
            fft.Inverse(re, im);
            var trip = 0.0;
            for (var i = 0; i < n; i++)
            {
                trip = Math.Max(trip, Math.Max(
                    Math.Abs((re[i] / n) - re0[i]), Math.Abs((im[i] / n) - im0[i])));
            }

            var ok = worst < 1e-9 && trip < 1e-12;
            if (!ok)
            {
                bad++;
            }

            Console.WriteLine(
                $"n={n,5}  vs direct transform {worst:E2}   unscaled round trip {trip:E2}   {(ok ? "ok" : "FAIL")}");
        }

        return bad;
    }
}
