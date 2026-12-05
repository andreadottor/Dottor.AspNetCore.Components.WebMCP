# ADR-004 WebMCP browser API isolation

## Context

The document API changes during incubation.

## Decision

Confine browser calls and AbortSignal handling to a single ES module.

## Alternatives considered

Interop calls distributed across each public API.

## Consequences

Browser revisions can be isolated from registrar and component code.
