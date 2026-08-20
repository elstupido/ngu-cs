// Reference oracle for the C# port of BTrack.
//
// Reads raw float64 mono samples, drives the onset detection function and the
// beat tracker as separate stages -- which is exactly what processAudioFrame
// does internally -- and dumps both so the port can be diffed stage by stage
// rather than only on its final answer.

#include <cstdio>
#include <cstdlib>
#include <vector>
#include "BTrack.h"
#include "OnsetDetectionFunction.h"

int main (int argc, char** argv)
{
    if (argc < 2) { fprintf (stderr, "usage: harness <file.f64> [hop] [frame]\n"); return 1; }

    int hop   = argc > 2 ? atoi (argv[2]) : 512;
    int frame = argc > 3 ? atoi (argv[3]) : 1024;

    FILE* f = fopen (argv[1], "rb");
    if (!f) { fprintf (stderr, "cannot open %s\n", argv[1]); return 1; }
    fseek (f, 0, SEEK_END);
    long bytes = ftell (f);
    fseek (f, 0, SEEK_SET);

    std::vector<double> x (bytes / sizeof (double));
    if (fread (x.data(), sizeof (double), x.size(), f) != x.size()) { fclose (f); return 1; }
    fclose (f);

    OnsetDetectionFunction odf (hop, frame, ComplexSpectralDifferenceHWR, HanningWindow);
    BTrack b (hop, frame);

    printf ("hop,odf,cumulative,tempo,beat\n");

    size_t hops = x.size() / hop;
    for (size_t i = 0; i < hops; i++)
    {
        double sample = odf.calculateOnsetDetectionFunctionSample (&x[i * hop]);
        b.processOnsetDetectionFunctionSample (sample);

        printf ("%zu,%.17g,%.17g,%.17g,%d\n",
                i,
                sample,
                b.getLatestCumulativeScoreValue(),
                b.getCurrentTempoEstimate(),
                b.beatDueInCurrentFrame() ? 1 : 0);
    }

    return 0;
}
