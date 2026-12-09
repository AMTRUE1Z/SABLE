using System.Numerics;
using SableSetup.Models;

namespace SableSetup.Services;

static class ComputeBenchmark
{
    public static Task<BenchmarkResult> RunAsync(TimeSpan cpuBudget, TimeSpan memoryBudget, CancellationToken cancellationToken) =>
        Task.Run(() => Run(cpuBudget, memoryBudget, cancellationToken), cancellationToken);

    public static BenchmarkResult Run(TimeSpan cpuBudget, TimeSpan memoryBudget, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        double gflops = MeasureGflops(cpuBudget, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        double gbps = MeasureMemory(memoryBudget, cancellationToken);
        return new BenchmarkResult(gflops, gbps);
    }

    static double MeasureGflops(TimeSpan budget, CancellationToken cancellationToken)
    {
        const int n = 128;
        var a = new float[n * n];
        var b = new float[n * n];
        var c = new float[n * n];
        var random = new Random(1);
        for (int i = 0; i < a.Length; i++)
        {
            a[i] = (float)random.NextDouble();
            b[i] = (float)random.NextDouble();
        }

        Multiply(a, b, c, n);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long flops = 0;
        while (clock.Elapsed < budget)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Multiply(a, b, c, n);
            flops += 2L * n * n * n;
        }

        GC.KeepAlive(c);
        return flops / clock.Elapsed.TotalSeconds / 1e9;
    }

    static void Multiply(float[] a, float[] b, float[] c, int n)
    {
        Parallel.For(0, n, row =>
        {
            for (int col = 0; col < n; col++)
            {
                float sum = 0;
                int aBase = row * n;
                for (int k = 0; k < n; k++)
                    sum += a[aBase + k] * b[k * n + col];
                c[aBase + col] = sum;
            }
        });
    }

    static double MeasureMemory(TimeSpan budget, CancellationToken cancellationToken)
    {
        const int bytes = 48 * 1024 * 1024;
        int length = bytes / sizeof(float);
        var x = new float[length];
        var y = new float[length];
        var z = new float[length];
        Array.Fill(x, 1.25f);
        Array.Fill(y, 0.75f);
        Triad(x, y, z);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        long moved = 0;
        while (clock.Elapsed < budget)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Triad(x, y, z);
            moved += 3L * bytes;
        }

        GC.KeepAlive(z);
        return moved / clock.Elapsed.TotalSeconds / 1e9;
    }

    static void Triad(float[] x, float[] y, float[] z)
    {
        int width = Vector<float>.Count;
        var scale = Vector<float>.One;
        int i = 0;
        for (; i <= x.Length - width; i += width)
        {
            var a = new Vector<float>(x, i);
            var b = new Vector<float>(y, i);
            (a + b * scale).CopyTo(z, i);
        }
    }
}
