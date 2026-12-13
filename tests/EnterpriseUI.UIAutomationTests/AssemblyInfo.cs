using Xunit;

// Focus- and cursor-dependent tests compete for the foreground window when run in parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
