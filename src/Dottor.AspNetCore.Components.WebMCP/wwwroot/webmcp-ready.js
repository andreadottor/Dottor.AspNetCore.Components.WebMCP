// Load synchronously in <head>, before Blazor starts its first interactive render.
if (typeof document.modelContext?.waitForToolsUntil === "function") {
    const waitForRender = () => {
        const { promise, resolve } = Promise.withResolvers();
        const started = event => {
            clearTimeout(timeout);
            resolve(event.detail);
        };
        // A route without tools or a failed startup must not retain an event listener.
        const timeout = setTimeout(() => {
            document.removeEventListener("webmcp:registrationstarted", started);
            resolve();
        }, 10000);
        document.addEventListener("webmcp:registrationstarted", started, { once: true });
        document.modelContext.waitForToolsUntil(promise);
    };

    waitForRender();
    window.navigation?.addEventListener("currententrychange", event => {
        if (event.from.url && new URL(event.from.url).pathname !== location.pathname) waitForRender();
    });
}
