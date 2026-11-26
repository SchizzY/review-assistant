using System;

public static class Benchmark
{
    public static TimeSpan Measure(Action work)
    {
        var start = DateTime.Now;
        work();
        return DateTime.Now - start;
    }
}
