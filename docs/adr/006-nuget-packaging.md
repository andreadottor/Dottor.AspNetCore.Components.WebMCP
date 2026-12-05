# ADR-006 NuGet packaging strategy

## Context

Consumers need Razor static assets plus a compiler-time analyzer.

## Decision

Ship both in one runtime package using the NuGet analyzer path.

## Alternatives considered

Separate packages or a runtime dependency on Roslyn.

## Consequences

Consumers install one package while compiler dependencies remain private.
