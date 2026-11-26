using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ReviewAssistant.Ai;
using ReviewAssistant.Tracing;
using ReviewAssistant.Workflows;

// Load .env (searching up from the current folder) into environment variables, like python-dotenv.
// NoClobber: variables already set in the real environment (CI secrets) are never overwritten.
DotNetEnv.Env.NoClobber().TraversePath().Load();

// Generic Host = .NET's built-in app bootstrap: configuration, dependency injection and logging.
// Config sources, in priority order (later wins): appsettings.json, user-secrets, environment variables, command line.
var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    // Load appsettings.json from next to the .exe, not from wherever the command was run.
    ContentRootPath = AppContext.BaseDirectory,
});
builder.Configuration.AddUserSecrets<Program>(optional: true);
builder.Services.AddSingleton<Tracer>();   // one trace per run, see Tracing/
builder.Services.AddReviewers(builder.Configuration);
builder.Services.AddWorkflows();

using var host = builder.Build();

// Ctrl+C cancels the running workflow cleanly.
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

try
{
    // Choose a workflow with: dotnet run --project src/ReviewAssistant -- --Workflow <name>
    var runner = host.Services.GetRequiredService<WorkflowRunner>();
    return await runner.RunAsync(builder.Configuration["Workflow"], cts.Token);
}
catch (InvalidOperationException ex)
{
    // Expected problems (missing key, no reviewers, bad repo or baseline) get a clean message instead of a stack trace.
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}
catch (System.ClientModel.ClientResultException ex)
{
    // Provider rejected the call (bad key, unknown model, rate limit, outage).
    Console.Error.WriteLine($"Provider error (HTTP {ex.Status}): {ex.Message}");
    return 1;
}
catch (Exception ex) when (ex is not OperationCanceledException)
{
    // Anything unexpected: one line here, full details in the trace printed above.
    Console.Error.WriteLine($"Unexpected error: {ex.GetType().Name}: {ex.Message}");
    return 1;
}
