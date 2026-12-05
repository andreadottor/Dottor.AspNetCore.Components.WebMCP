# Benchmarks

Run all local microbenchmarks with BenchmarkDotNet.

```bash
dotnet run --project benchmarks/WebMCP.Benchmarks -c Release -- --filter '*'
```

The benchmark project includes discovery, descriptor and schema access, scalar and DTO binding, typed and reflection invocation, serialization and registry disposal for 1, 10 and 100 tools. Registration uses an in-process JavaScript interop test double to isolate registry costs.

## Measured invocation

A ShortRun in-process job used one launch, three warmup iterations and three measurements with BenchmarkDotNet 0.15.8, SDK 11.0.100, .NET 11.0.0 x64 RyuJIT, Ubuntu 26.04.1 and AMD Ryzen 9 5950X. The runner could not raise process priority.

| Method | Mean | Standard deviation | Allocated |
| --- | ---: | ---: | ---: |
| ReflectionInvoke | 17.547 ns | 2.038 ns | 24 B |
| TypedInvoke | 1.017 ns | 0.013 ns | 0 B reported |

The two methods use the same integer inputs and call the same target. Typed invocation can be inlined by the JIT. These measurements exclude schema validation, Blazor dispatch, JSON transport, browser scheduling and SignalR. The small sample and large reflection error interval limit the precision of the comparison. The compiler tests cover incremental determinism. A diagnostic Release rebuild of the shared Razor sample with `ReportAnalyzer=true` measured 0.137 seconds in ToolGenerator out of 0.823 seconds of reported generator execution time in that compilation. One run does not quantify the change in overall solution build time. A WebAssembly payload comparison with an equivalent app built without WebMCP remains outstanding.

A separate Dry job ran all 13 scenarios as an execution check. Its single-iteration timings are unsuitable for comparisons.

## Artifact sizes

The trimmed .NET 11 WebAssembly sample ships a 73,497-byte WebMCP Webcil asset, or 24,149 bytes with Brotli. Its Brotli-compressed native runtime module is 1,003,700 bytes. The AOT sample emits a 3,789,700-byte Brotli-compressed native runtime module containing compiled code from the app and framework. These are sample outputs, so the change in runtime module size cannot be attributed to WebMCP alone.
