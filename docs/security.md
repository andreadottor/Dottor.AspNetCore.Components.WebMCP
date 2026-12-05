# Security

Expose a small set of explicit actions. Verify authorization and application invariants inside handlers, including ownership, tenant boundaries and mutation permissions. Agent input is untrusted. Use authoritative IDs and server-side validation for operations that change persisted state.

Generated bindings validate structure, required arguments and types, then deserialize using supplied metadata. The registry caps invocation input at 32 KiB and results at 256 KiB measured as UTF-8 JSON. See [transport-specific limits](getting-started.md#input-and-output-limits) for Interactive Server. Output limits apply after serialization. Avoid producing large results in application handlers.

The package reports sanitized failure messages and logs unexpected exception types without arguments, results or exception details. A disposed lease rejects new calls and signals outstanding calls. When a component updates the availability of its tools in place, an already admitted call may finish on the retired registration. Application code must observe cancellation and verify permissions even during races.

Chrome can use consequential action hints to request confirmation. Hints are advisory. Enforce confirmation within the application for actions that require it. The sample playground uses the same handlers and authorization responsibilities as browser invocations. Keep development tools out of production pages unless they serve an explicit product requirement.
