using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReviewAssistant.Tracing;

/// <summary>
/// A tiny run tracer, like a local LangSmith. Records the run's state changes and a tree of spans
/// (git, model calls, tool calls) with timing, tokens, cost and errors. At the end of the run it prints
/// a summary table and writes the full trace to .traces/&lt;run-id&gt;.jsonl (gitignored).
/// </summary>
public sealed class Tracer
{
    private readonly List<TraceSpan> _spans = [];
    private readonly List<StateChange> _states = [];
    private readonly AsyncLocal<TraceSpan?> _current = new();   // the open span on this async flow = parent of the next one
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private int _nextId;

    public string RunId { get; } = DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    /// <summary>Opens a span; dispose it to close it. Spans opened while it is open become its children.</summary>
    public TraceSpan Start(string kind, string name, string? model = null)
    {
        var parent = _current.Value;
        var span = new TraceSpan(this, Interlocked.Increment(ref _nextId), parent, kind, name, model, _clock.Elapsed);
        lock (_spans) _spans.Add(span);
        _current.Value = span;
        return span;
    }

    /// <summary>Records a move of the run's state machine, e.g. "read-diff" -> "split". Printed live.</summary>
    public void State(string state)
    {
        lock (_states) _states.Add(new StateChange(state, _clock.Elapsed.TotalMilliseconds));
        // stdout, like the rest of the output, so the two streams can't interleave in CI logs (e.g. inside the JSON).
        Console.WriteLine($"[{_clock.Elapsed.TotalSeconds,6:F1}s] state: {state}");
    }

    internal void Close(TraceSpan span)
    {
        span.End(_clock.Elapsed);
        if (_current.Value == span) _current.Value = span.Parent;
    }

    /// <summary>Model usage so far: calls, tokens, cost and elapsed time. Goes into the review artifact.</summary>
    public (int ModelCalls, long InputTokens, long OutputTokens, decimal CostUsd, double Seconds) Totals()
    {
        List<TraceSpan> models;
        lock (_spans) models = [.. _spans.Where(s => s.Kind == "model")];
        return (models.Count, models.Sum(s => s.InputTokens ?? 0), models.Sum(s => s.OutputTokens ?? 0),
            models.Sum(s => s.CostUsd ?? 0), _clock.Elapsed.TotalSeconds);
    }

    /// <summary>Writes the trace file and prints the summary. Call once, at the end of the run.</summary>
    public void Finish(string workflow)
    {
        List<TraceSpan> spans;
        lock (_spans) spans = [.. _spans.OrderBy(s => s.Id)];

        var dir = Path.Combine(Directory.GetCurrentDirectory(), ".traces");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{RunId}-{workflow}.jsonl");
        using (var file = new StreamWriter(path))
        {
            file.WriteLine(JsonSerializer.Serialize(new { run = RunId, workflow, states = _states }, Json));
            foreach (var span in spans) file.WriteLine(JsonSerializer.Serialize(span.ToRecord(), Json));
        }

        var models = spans.Where(s => s.Kind == "model").ToList();
        var cost = models.Sum(s => s.CostUsd ?? 0);
        Console.WriteLine();
        Console.WriteLine($"# Trace {RunId} ({path})");
        if (_states.Count > 0) Console.WriteLine($"states: {string.Join(" -> ", _states.Select(s => s.State))}");
        Console.WriteLine($"{"#",3}  {"kind",-8} {"name",-44} {"model",-30} {"ms",7} {"in",7} {"out",6} {"cost $",9}  status");
        foreach (var s in spans)
        {
            var name = new string(' ', s.Depth * 2) + s.Name;
            Console.WriteLine($"{s.Id,3}  {s.Kind,-8} {Fit(name, 44),-44} {Fit(s.Model ?? "", 30),-30} {s.DurationMs,7:F0} " +
                              $"{s.InputTokens?.ToString() ?? "",7} {s.OutputTokens?.ToString() ?? "",6} {(s.CostUsd is { } c ? c.ToString("F5") : ""),9}  {s.Status}");
        }
        Console.WriteLine($"total: {models.Count} model call(s), {models.Sum(s => s.InputTokens ?? 0)} in / " +
                          $"{models.Sum(s => s.OutputTokens ?? 0)} out tokens, ${cost:F5}, {_clock.Elapsed.TotalSeconds:F1}s");

        foreach (var s in spans.Where(s => s.Error is not null && !spans.Any(c => c.Parent == s && c.Error == s.Error)))
        {
            Console.WriteLine($"error in #{s.Id} {s.Kind} '{s.Name}': {s.Error}");
        }
    }

    private static string Fit(string text, int width) => text.Length <= width ? text : text[..(width - 1)] + "~";

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private sealed record StateChange(string State, double AtMs);
}

/// <summary>One timed step in the trace. Not thread-safe per span: each span is written by the flow that opened it.</summary>
public sealed class TraceSpan : IDisposable
{
    private readonly Tracer _tracer;
    private readonly TimeSpan _started;
    private readonly Dictionary<string, string> _details = [];

    internal TraceSpan(Tracer tracer, int id, TraceSpan? parent, string kind, string name, string? model, TimeSpan started)
    {
        _tracer = tracer;
        Id = id;
        Parent = parent;
        Depth = parent is null ? 0 : parent.Depth + 1;
        Kind = kind;
        Name = name;
        Model = model;
        _started = started;
    }

    public int Id { get; }
    public TraceSpan? Parent { get; }
    public int Depth { get; }
    public string Kind { get; }
    public string Name { get; }
    public string? Model { get; }
    public string Status { get; private set; } = "running";
    public string? Error { get; private set; }
    public double DurationMs { get; private set; }
    public long? InputTokens { get; private set; }
    public long? OutputTokens { get; private set; }
    public decimal? CostUsd { get; private set; }

    /// <summary>Adds a key/value shown in the trace file, e.g. finish reason or tool arguments. Long values are cut.</summary>
    public void Set(string key, object? value)
    {
        var text = value?.ToString() ?? "";
        _details[key] = text.Length > 2000 ? text[..2000] + "..." : text;
    }

    public void SetUsage(long? input, long? output, decimal? usdPerMillionIn, decimal? usdPerMillionOut)
    {
        InputTokens = input;
        OutputTokens = output;
        if (input is not null && output is not null && usdPerMillionIn is not null && usdPerMillionOut is not null)
        {
            CostUsd = (input.Value * usdPerMillionIn.Value + output.Value * usdPerMillionOut.Value) / 1_000_000m;
        }
    }

    public void Fail(string error)
    {
        Status = "error";
        Error = error;
    }

    public void Fail(Exception ex) => Fail($"{ex.GetType().Name}: {ex.Message}");

    internal void End(TimeSpan now)
    {
        DurationMs = (now - _started).TotalMilliseconds;
        if (Status == "running") Status = "ok";
    }

    public void Dispose() => _tracer.Close(this);

    internal object ToRecord() => new
    {
        id = Id, parent = Parent?.Id, kind = Kind, name = Name, model = Model, status = Status, error = Error,
        start_ms = _started.TotalMilliseconds, duration_ms = DurationMs,
        input_tokens = InputTokens, output_tokens = OutputTokens, cost_usd = CostUsd,
        details = _details.Count > 0 ? _details : null,
    };
}
