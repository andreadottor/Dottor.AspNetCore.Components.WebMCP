# AGENTS.md

## Project overview

This repository provides WebMCP integration for Blazor applications through strongly typed tools, source-generated bindings and browser-side registration.

The main goals of the project are:

- Excellent developer experience.
- Simple and intuitive public APIs.
- High performance and low overhead.
- Trimming and WebAssembly AOT compatibility.
- Correct integration with the Blazor component lifecycle.
- Alignment with the WebMCP browser specification.

## General development principles

- Prefer simple, readable and maintainable solutions.
- Follow existing project conventions and coding patterns.
- Avoid overengineering and premature abstractions.
- Do not introduce design patterns without a concrete benefit.
- Prefer built-in .NET and ASP.NET Core functionality over unnecessary custom implementations.
- Do not introduce new dependencies without a clear justification.
- Keep changes focused on the requested task.
- Avoid unrelated refactoring.
- Use English for code, comments and documentation.
- Comment non-obvious decisions rather than obvious code.

## Working approach

- Understand the existing implementation before modifying it.
- Identify the root cause of a problem before implementing a fix.
- Reuse existing components and abstractions where appropriate.
- Prefer small, incremental and independently verifiable changes.
- Do not implement speculative features.
- Do not expand the scope of a task without approval.
- Discuss significant architectural changes before implementing them.
- Document important architectural decisions when appropriate.
- Report assumptions, limitations and unresolved issues.

## Repository structure

- `src/`: runtime library and source generator.
- `tests/`: runtime, generator and browser integration tests.
- `samples/`: example Blazor applications.
- `benchmarks/`: performance benchmarks.
- `docs/`: documentation and architectural information.
- `artifacts/`: temporary build and verification outputs.

Read the relevant documentation and existing implementation before making changes.

Use `CONTRIBUTING.md` and the GitHub Actions workflows as references for build and verification procedures.

## .NET and Blazor compatibility

- Preserve support for .NET 10 and .NET 11.
- Use the SDK configuration defined in `global.json`.
- Preserve nullable reference type correctness.
- Follow ASP.NET Core and Blazor recommended practices.
- Support Interactive Server, Interactive WebAssembly and Interactive Auto rendering modes.
- Respect prerendering and interactive rendering boundaries.
- Do not invoke JavaScript interop during static prerendering.
- Respect renderer dispatcher and component disposal semantics.
- Do not introduce shared mutable state across circuits, users or application scopes.

## WebMCP specification

- Follow the WebMCP specification targeted by the project.
- Verify browser API changes against authoritative sources.
- Clearly distinguish experimental and standardized behavior.
- Do not assume browser APIs exist in every browser.
- Preserve graceful behavior when WebMCP is unavailable.
- Do not introduce an MCP server or transport layer.
- Keep browser compatibility documentation up to date.
- Distinguish native browser verification from simulated APIs.
- Do not claim external AI agent compatibility unless verified.

## Developer experience and public API

- Make common scenarios simple to implement.
- Prefer strongly typed APIs over string-based configuration.
- Minimize the amount of code required in consumer applications.
- Prefer sensible defaults over mandatory configuration.
- Expose advanced configuration only where necessary.
- Keep public API naming consistent with .NET conventions.
- Avoid unnecessary public types and extension points.
- Treat breaking public API changes as significant decisions.
- Update samples and documentation when public APIs change.

## Source generators

- Preserve incremental source generation.
- Prefer compile-time generation over runtime reflection.
- Generate deterministic and maintainable code.
- Use meaningful compiler diagnostics for unsupported scenarios.
- Avoid unnecessary allocations in generator execution.
- Keep generated bindings, schemas and invokers consistent.
- Test both valid and invalid input scenarios.
- Preserve trimming and AOT compatibility.
- Do not introduce reflection-based fallback mechanisms
  without an explicit architectural decision.

## Performance

- Avoid unnecessary allocations on hot paths.
- Avoid repeated reflection and redundant serialization.
- Do not introduce unnecessary JavaScript interop calls.
- Preserve cancellation support for asynchronous operations.
- Prefer measurable improvements over speculative optimization.
- Use existing benchmarks where relevant.
- Do not claim performance improvements without evidence.
- Balance performance with readability and maintainability.

## Security

- Treat all tool arguments as untrusted input.
- Preserve input validation and execution limits.
- Preserve registration ownership and isolation boundaries.
- Never bypass application authorization.
- Respect cancellation and disposal of tool registrations.
- Do not expose internal exceptions or sensitive information.
- Never commit credentials, tokens or secrets.
- Keep application-specific authorization outside the
  WebMCP infrastructure.

## Testing and verification

- Add regression tests when fixing bugs.
- Add meaningful tests when introducing new behavior.
- Preserve existing test coverage.
- Test both successful and failure scenarios.
- Include cancellation and lifecycle scenarios where relevant.
- Do not disable tests to make a build succeed.
- Do not suppress warnings without a valid justification.
- Do not claim a test passed unless it was actually executed.

Use the existing test projects:

- `tests/Runtime.Tests`
- `tests/Generators.Tests`
- `tests/Integration.Tests`

For each supported target framework, use the existing
CI configuration as the reference:

    dotnet build -c Release -p:SampleFramework=net11.0
    dotnet test tests/Runtime.Tests -c Release -f net11.0 --no-build
    dotnet test tests/Generators.Tests -c Release -f net11.0 --no-build

Repeat the relevant checks for `net10.0`.

Run browser integration tests when modifying browser registration, JavaScript interop or component lifecycle behavior.

Run trimming, AOT and package verification when changes could affect those scenarios.

Report any verification that could not be completed, including the reason.

## Documentation

- Keep documentation consistent with the implementation.
- Update documentation when changing public behavior.
- Prefer concise explanations and practical code examples.
- Avoid duplicating information across documentation files.
- Keep samples small, focused and easy to understand.
- Preserve XML documentation for public APIs.
- Verify documentation builds when modifying DocFX content.
- Do not document features that are not implemented.

## Git and collaboration

- Inspect the current Git status before modifying files.
- Respect existing user changes.
- Work only within the assigned branch or worktree.
- Do not modify unrelated files.
- Never overwrite changes made by another agent.
- Do not rewrite Git history without explicit approval.
- Do not merge pull requests without explicit approval.
- Do not publish packages or create releases unless requested.
- Keep commits focused and use descriptive commit messages.

## Build and verification artifacts

- Clean up temporary artifacts generated during the task before reporting its completion.
- Prefer temporary directories for disposable verification outputs.
- Reuse existing verification outputs when appropriate.
- Remove temporary publish outputs, test projects and
  intermediate build artifacts when no longer needed.
- Do not retain duplicate verification or benchmark outputs.
- Preserve artifacts required for releases or troubleshooting.
- Preserve CI artifacts required by existing workflows.
- Stop temporary application and browser processes started during the task.
- Never delete tracked files, user changes or artifacts
  belonging to other agent sessions.
- Never perform indiscriminate repository cleanup.
- Report significant retained temporary artifacts
  and explain why they are still needed.

## Task completion

Before considering a task complete:

1. Review the implemented changes.
2. Remove unnecessary code and temporary artifacts.
3. Build the affected projects.
4. Execute the relevant tests.
5. Update documentation and samples if necessary.
6. Review the final Git diff.
7. Verify that no unintended files have been modified.

Provide a concise final summary containing:

- Implemented changes.
- Important technical decisions.
- Tests and verification performed.
- Known limitations or remaining issues.

Prefer working software over unnecessary reports, documents or implementation summaries stored in the repository.
