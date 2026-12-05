# ADR-001 Source generation instead of runtime reflection

## Context

Component methods can be private and builds must be trim-friendly.

## Decision

Generate static descriptors and direct calls in partial types.

## Alternatives considered

Runtime member discovery and reflection-based invocation.

## Consequences

The consumer compiler owns discovery and reports unsupported signatures before deployment.
