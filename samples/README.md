# Sample project for the review demo

`SampleShop/` is a tiny C# project (the baseline). `SampleShop.change/` holds the files of a pretend pull request
that changes it: a new discount rule, a new search query, a sync wrapper and a new notifier, with a few deliberate
bugs mixed in (SQL built by string concatenation, blocking on `.Result`, `throw ex`, `async void`, an `HttpClient`
per call, `DateTime.Now`) and one harmless change.

Run the demo from the repository root:

```
dotnet run --project src/ReviewAssistant -- --Workflow demo                      # uses the configured provider
dotnet run --project src/ReviewAssistant -- --Workflow demo --Ai:Provider Mock   # offline, no API key
```

It copies `SampleShop/` into a temporary folder, commits it as the baseline, copies `SampleShop.change/` over it,
and reviews the uncommitted change exactly like `--Workflow review` would. The temporary repo is kept so you can
inspect it (`git -C <path> diff`).

These files contain bugs on purpose, so `samples/**` is in `Review:Exclude`: reviews of this repository skip them.
