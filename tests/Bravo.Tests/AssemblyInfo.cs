using Xunit.Sdk;
using Xunit.v3;

// Every test here starts a browser and most show a window. Run side by side on a CI runner, they compete for the
// machine, and a page sometimes takes longer to load than the tests wait.
[assembly: Parallelization(Mode = ParallelMode.None)]
