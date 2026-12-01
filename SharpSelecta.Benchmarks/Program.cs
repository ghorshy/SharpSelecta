using BenchmarkDotNet.Running;

// dotnet run -c Release --project SharpSelecta.Benchmarks -- --filter '*'
BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
