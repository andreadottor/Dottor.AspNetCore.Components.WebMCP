const registrations = new Map();
const inputLimit = 32 * 1024;
const inputEncoder = new TextEncoder();

export function isSupported() {
    return typeof document.modelContext?.registerTool === "function";
}

export async function register(id, name, description, schema, readOnlyHint, consequentialHint, bridge) {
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

                const json = JSON.stringify(input);
                if (typeof json !== "string" || inputEncoder.encode(json).byteLength > inputLimit) {
                    throw new Error("Invalid tool arguments or input exceeds the size limit.");
                }

                const invocation = crypto.randomUUID();
                const target = registration.bridge;
                const cancel = () => { target.invokeMethodAsync("Cancel", invocation).catch(() => {}); };
                const result = target.invokeMethodAsync("Execute", invocation, json);
                signal?.addEventListener("abort", cancel, { once: true });
                try {
                    const response = await result.catch(() => { throw new Error("Tool unavailable."); });
                    if (signal?.aborted || response[0] === "2") {
                        throw new DOMException("Tool execution was canceled.", "AbortError");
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
