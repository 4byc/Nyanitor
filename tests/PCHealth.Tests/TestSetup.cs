// Several tests switch global state (the app language, the log folder), so run them one at a time
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
