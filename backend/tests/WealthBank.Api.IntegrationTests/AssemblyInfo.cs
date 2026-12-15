using Xunit;

// WebApplicationFactory<Program> boots the real app via a diagnostic-listener
// trick to discover the host (see Program.cs's HostAbortedException comment).
// Two test classes each creating their own WebApplicationFactory and running
// in parallel (xUnit's default: different test classes = different
// collections = concurrent) can race on that shared listener, causing a
// flaky "entry point exited without ever building an IHost" failure. This is
// a documented WebApplicationFactory limitation, not a bug in our code -
// the standard fix is exactly this: run this assembly's tests sequentially.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
