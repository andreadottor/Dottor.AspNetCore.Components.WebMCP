const registrations = new Map();
const signalRDefaultLimit = 32 * 1024;
const signalREnvelopeAllowance = 2 * 1024;
const inputEncoder = new TextEncoder();

export function isSupported() {
    return typeof document.modelContext?.registerTool === "function";
}

const updates = new Map();

export function finishUpdate(id) {
    const update = updates.get(id);
    if (!update) return;

    clearTimeout(update.timeout);
    updates.delete(id);
    update.resolve();
}

function beginUpdate(id) {
    const context = document.modelContext;
    if (typeof context.waitForToolsUntil !== "function") return;

    let update = updates.get(id);
    if (!update) {
        const { promise, resolve } = Promise.withResolvers();
        // Bound the lifetime of a batch if a server circuit disconnects before finishUpdate.
        const timeout = setTimeout(() => finishUpdate(id), 10000);
        update = { promise, resolve, timeout };
        updates.set(id, update);
        try {
            context.waitForToolsUntil(promise);
        } catch (error) {
            finishUpdate(id);
            console.warn("WebMCP readiness notification failed.", error.name);
            return;
        }
    }

    // Navigation can attach a new listener while the same batch is still registering tools.
    document.dispatchEvent(new CustomEvent("webmcp:registrationstarted", { detail: update.promise }));
}

export async function register(id, name, description, schema, readOnlyHint, consequentialHint, bridge,
    inputLimit, usesRemoteInterop, title, outputSchema, untrustedContentHint, debugging, batchId) {
    if (!isSupported()) return;

    beginUpdate(batchId ?? id);
    const controller = new AbortController();
    const registration = { controller, bridge };
    registrations.set(id, registration);

    try {
        await document.modelContext.registerTool({
            name,
            description,
            inputSchema: JSON.parse(schema),
            ...(title != null && { title }),
            ...(outputSchema != null && { outputSchema: JSON.parse(outputSchema) }),
            annotations: { readOnlyHint, consequentialHint, untrustedContentHint, debugging },
            execute: async (input, { signal } = {}) => {
                if (!registration.bridge || signal?.aborted) {
                    throw new DOMException("Tool execution was canceled.", "AbortError");
                }

                const invocation = crypto.randomUUID();
                const json = JSON.stringify(input);
                if (typeof json !== "string" || inputEncoder.encode(json).byteLength > inputLimit) {
                    throw new Error("Invalid tool arguments or input exceeds the size limit.");
                }

                // Blazor sends the serialized argument array as a string in a MessagePack hub message.
                if (usesRemoteInterop && inputEncoder.encode(JSON.stringify([invocation, json])).byteLength
                    > signalRDefaultLimit - signalREnvelopeAllowance) {
                    throw new Error("Invalid tool arguments or input exceeds the size limit.");
                }

                const target = registration.bridge;
                let rejectOnAbort;
                const aborted = new Promise((_, reject) => { rejectOnAbort = reject; });
                const abortError = () => new DOMException("Tool execution was canceled.", "AbortError");
                const cancel = () => {
                    rejectOnAbort(abortError());
                    target.invokeMethodAsync("Cancel", invocation).catch(() => {});
                };
                // Send Execute before Cancel, including when dispatch aborts synchronously.
                try {
                    const result = target.invokeMethodAsync("Execute", invocation, json)
                        .catch(() => { throw new Error("Tool unavailable."); });
                    signal?.addEventListener("abort", cancel, { once: true });
                    if (signal?.aborted) cancel();
                    const response = await Promise.race([result, aborted]);
                    if (signal?.aborted || response[0] === "2") {
                        throw abortError();
                    }

                    if (response[0] === "1") throw new Error(response.slice(1));
                    return JSON.parse(response.slice(1));
                } finally {
                    signal?.removeEventListener("abort", cancel);
                }
            }
        }, { signal: controller.signal });
    } catch (error) {
        remove(id);
        throw error;
    } finally {
        if (!batchId) finishUpdate(id);
    }
}

export function remove(id) {
    const registration = registrations.get(id);
    if (!registration) return;

    registration.bridge = null;
    registration.controller.abort();
    registrations.delete(id);
}
