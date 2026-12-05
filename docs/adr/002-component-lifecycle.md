# ADR-002 Blazor component lifecycle integration

## Context

Components may already override lifecycle methods and own disposal.

## Decision

Use a marker interface and a child that registers after interactive render.

## Alternatives considered

Generated overrides, a custom base class and manual leasing.

## Consequences

A single markup element establishes lifetime without changing the user’s class hierarchy.
