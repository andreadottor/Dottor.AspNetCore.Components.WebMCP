# ADR-005 Tool registration and ownership

## Context

The browser requires document-wide unique names and scoped circuit state.

## Decision

Use scoped leases, first registrar wins and a separate abort signal per browser registration.

## Alternatives considered

Process-wide registry, automatic replacement and name-only removal.

## Consequences

Independent circuit state and disposal of the exact registration.
