const registrations = new Map();
const signalRDefaultLimit = 32 * 1024;
const signalREnvelopeAllowance = 2 * 1024;
const inputEncoder = new TextEncoder();

export function isSupported() {
    return typeof document.modelContext?.registerTool === "function";
}

export async function register(id, name, description, schema, readOnlyHint, consequentialHint, bridge,
    inputLimit, usesRemoteInterop) {
    if (!isSupported()) return;

    const controller = new AbortController();
    const registration = { controller, bridge };
    registrations.set(id, registration);

    try {
        await document.modelContext.registerTool({
            name,
            description,
            inputSchema: JSON.parse(schema),
            annotations: { readOnlyHint, consequentialHint },
            execute: async (input, { signal } = {}) => {
                if (!registration.bridge || signal?.aborted) {
                    throw new DOMException("Tool execution was canceled.", "AbortError");
                }

                const invocation = crypto.randomUUID();
                const json = JSON.stringify(input);
                if (typeof json !== "string" || inputEncoder.encode(json).byteLength > inputLimit) {
                    throw new Error("Invalid tool arguments or input exceeds the size limit.");
                }

                // Blazor serializes the arguments, then sends that JSON string in a hub message.
                if (usesRemoteInterop && inputEncoder.encode(JSON.stringify(JSON.stringify([invocation, json]))).byteLength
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
    }
}

export function remove(id) {
    const registration = registrations.get(id);
    if (!registration) return;

    registration.bridge = null;
    registration.controller.abort();
    registrations.delete(id);
}
