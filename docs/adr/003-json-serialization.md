# ADR-003 JSON serialization strategy

## Context

Two ordinary source generators cannot rely on each other’s emitted syntax.

## Decision

Use built-in scalar metadata and explicit source-authored JSON contexts for complex shapes.

## Alternatives considered

Runtime reflection metadata or building a general-purpose serializer.

## Consequences

Consumers supply metadata for complex types and receive a diagnostic when it is missing.
