using Microsoft.Playwright;

namespace WebMcp.Tests;

public sealed class BrowserTests
{
    [BrowserFact("WEBMCP_TEST_URL")]
    [Trait("Browser", "Simulated")]
    public async Task ReadinessCoversSuccessfulRegistration() => await CheckReadinessAsync(false);

    [BrowserFact("WEBMCP_TEST_URL")]
    [Trait("Browser", "Simulated")]
    public async Task ReadinessSettlesOnRegistrationFailure() => await CheckReadinessAsync(true);

    [BrowserFact("WEBMCP_TEST_URL")]
    [Trait("Browser", "Simulated")]
    public async Task NavigationDuringRegistrationJoinsThePendingBatch()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();
        await page.AddInitScriptAsync("""
            const names = [];
            const waits = [];
            Object.defineProperty(document, 'modelContext', {
                value: {
                    waitForToolsUntil(promise) {
                        waits.push(promise.then(() => [...names]));
                    },
                    async registerTool(tool) {
                        names.push(tool.name);
                        if (names.length === 1) {
                            const index = waits.length;
                            history.pushState(history.state, "", "/pending");
                            window.routeSnapshot = waits[index];
                        }
                    }
                }
            });
            """);
        await page.GotoAsync(Environment.GetEnvironmentVariable("WEBMCP_TEST_URL")!);
        await page.WaitForFunctionAsync("() => !!window.routeSnapshot");
        var snapshot = await page.EvaluateAsync<string[]>("window.routeSnapshot").WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("get_current_count", snapshot);
        Assert.Contains("search_products", snapshot);
    }

    private static async Task CheckReadinessAsync(bool fail)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();
        await page.AddInitScriptAsync("""
            const gate = Promise.withResolvers();
            window.releaseRegistration = gate.resolve;
            window.snapshots = [];
            window.registered = new Map();
            Object.defineProperty(document, 'modelContext', {
                value: {
                    waitForToolsUntil(promise) {
                        if (!snapshots.length) window.startedInHead = document.body === null;
                        snapshots.push(promise.then(() => [...registered.keys()]));
                    },
                    async registerTool(tool, { signal }) {
                        if (tool.name === 'refresh_catalog') {
                            window.blocked = true;
                            if (await gate.promise) throw new Error('Rejected by browser');
                        }
                        registered.set(tool.name, tool);
                        signal.addEventListener('abort', () => registered.delete(tool.name), { once: true });
                    }
                }
            });
            """);
        await page.GotoAsync(Environment.GetEnvironmentVariable("WEBMCP_TEST_URL")!);
        await page.WaitForFunctionAsync("window.blocked");
        Assert.True(await page.EvaluateAsync<bool>("window.startedInHead"));
        Assert.False(await page.EvaluateAsync<bool>("""
            () => Promise.race([snapshots[0].then(() => true), new Promise(resolve => setTimeout(resolve, 0, false))])
            """));
        await page.EvaluateAsync("fail => releaseRegistration(fail)", fail);
        var names = await page.EvaluateAsync<string[]>("snapshots[0]").WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("get_current_count", names);
        Assert.Contains("search_products", names);
        Assert.Equal(!fail, names.Contains("refresh_catalog"));
        var before = await page.EvaluateAsync<int>("snapshots.length");
        await page.GetByRole(AriaRole.Link, new() { Name = "Lifecycle" }).ClickAsync();
        await page.WaitForFunctionAsync("count => snapshots.length > count", before);
        var route = await page.EvaluateAsync<string[]>("index => snapshots[index]", before).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("increment_counter", route);
        Assert.DoesNotContain("search_products", route);
    }

    [BrowserFact("WEBMCP_TEST_URL")]
    [Trait("Browser", "Simulated")]
    public async Task BrowserInteropUpdatesUiValidatesArgumentsAndRevokesToolsOnNavigation()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync();
        var pageErrors = new List<string>();
        page.PageError += (_, error) => pageErrors.Add(error);
        var server = Environment.GetEnvironmentVariable("WEBMCP_TEST_SERVER") == "1";
        if (server)
        {
            await page.AddInitScriptAsync("""
                window.WebSocket = class extends window.WebSocket {
                    constructor(...args) {
                        super(...args);
                        if (new URL(args[0], location.href).pathname.endsWith('/_blazor')) window.demoSocket = this;
                    }
                };
                """);
        }

        await page.AddInitScriptAsync("""
            const tools = new Map();
            Object.defineProperty(document, 'modelContext', {
                value: {
                    async registerTool(tool, { signal }) {
                        if (tools.has(tool.name)) throw new Error('Duplicate tool');
                        tools.set(tool.name, tool);
                        signal.addEventListener('abort', () => tools.delete(tool.name), { once: true });
                    }
                }
            });
            window.demoTools = tools;
            """);

        await page.GotoAsync(Environment.GetEnvironmentVariable("WEBMCP_TEST_URL")!);
        await page.WaitForFunctionAsync("demoTools.has('increment_counter') && demoTools.has('reset_counter')");
        Assert.True(await page.EvaluateAsync<bool>("""
            () => {
                const tool = demoTools.get('increment_counter');
                return tool.title === 'Increment counter' && tool.outputSchema.type === 'integer'
                    && !('outputSchema' in demoTools.get('reset_counter'));
            }
            """));
        var defaultAmount = await page.EvaluateAsync<int>("() => demoTools.get('increment_counter').execute({})");
        Assert.Equal(1, defaultAmount);
        await Assertions.Expect(page.GetByTestId("counter")).ToHaveTextAsync("1");
        Assert.True(await page.EvaluateAsync<bool>("async () => await demoTools.get('reset_counter').execute({}) === null"));
        await Assertions.Expect(page.GetByTestId("counter")).ToHaveTextAsync("0");
        var increment = await page.EvaluateAsync<int>("() => demoTools.get('increment_counter').execute({ amount: 5 })");
        Assert.Equal(5, increment);
        await Assertions.Expect(page.GetByTestId("counter")).ToHaveTextAsync("5");
        var otherPage = await browser.NewPageAsync();
        await otherPage.AddInitScriptAsync("Object.defineProperty(document, 'modelContext', { value: undefined });");
        await otherPage.GotoAsync(Environment.GetEnvironmentVariable("WEBMCP_TEST_URL")!);
        await Assertions.Expect(otherPage.GetByText("Browser API unavailable", new() { Exact = false })).ToBeVisibleAsync();
        await otherPage.GetByRole(AriaRole.Button, new() { Name = "Refresh tools" }).ClickAsync();
        await otherPage.GetByLabel("Tool", new() { Exact = true }).SelectOptionAsync("increment_counter");
        await otherPage.GetByLabel("JSON arguments").FillAsync("""{"amount":3}""");
        await otherPage.GetByRole(AriaRole.Button, new() { Name = "Run tool" }).ClickAsync();
        await Assertions.Expect(otherPage.GetByTestId("counter")).ToHaveTextAsync("3");
        await Assertions.Expect(page.GetByTestId("counter")).ToHaveTextAsync("5");
        await otherPage.CloseAsync();

        var product = await page.EvaluateAsync<string>("""
            async () => {
                const products = await demoTools.get('search_products').execute({ Query: 'lamp' });
                return products[0].Name;
            }
            """);
        Assert.Equal("Desk lamp", product);
        await Assertions.Expect(page.GetByText("Field notebook", new() { Exact = true })).ToHaveCountAsync(0);

        var largeSearch = await page.EvaluateAsync<int>("""
            async () => (await demoTools.get('search_products').execute({ Query: 'a'.repeat(28000) })).length
            """);
        Assert.Equal(0, largeSearch);
        var escapedSearchWithinBudget = await page.EvaluateAsync<int>("""
            async () => (await demoTools.get('search_products')
                .execute({ Query: String.fromCharCode(92).repeat(7000) })).length
            """);
        Assert.Equal(0, escapedSearchWithinBudget);
        var oversizedSearch = await page.EvaluateAsync<string>("""
            () => demoTools.get('search_products').execute({ Query: 'é'.repeat(17000) })
                .catch(error => error.message)
            """);
        Assert.Equal("Invalid tool arguments or input exceeds the size limit.", oversizedSearch);
        if (server)
        {
            var oversizedEnvelope = await page.EvaluateAsync<string>("""
                () => demoTools.get('search_products').execute({ Query: String.fromCharCode(92).repeat(15000) })
                    .catch(error => error.message)
                """);
            Assert.Equal("Invalid tool arguments or input exceeds the size limit.", oversizedEnvelope);
        }
        else
        {
            var escapedSearch = await page.EvaluateAsync<int>("""
                async () => (await demoTools.get('search_products')
                    .execute({ Query: String.fromCharCode(92).repeat(15000) })).length
                """);
            Assert.Equal(0, escapedSearch);
        }

        await page.EvaluateAsync("() => { window.originalAdd = demoTools.get('add_product'); }");
        Assert.False(await page.EvaluateAsync<bool>("() => demoTools.has('checkout')"));
        await page.EvaluateAsync("() => demoTools.get('add_product').execute({ productId: 2 })");
        await page.WaitForFunctionAsync("demoTools.has('remove_product') && demoTools.has('checkout')");
        var checkedOut = await page.EvaluateAsync<int>("async () => (await demoTools.get('checkout').execute({})).Items");
        Assert.Equal(1, checkedOut);
        await page.WaitForFunctionAsync("!demoTools.has('remove_product') && !demoTools.has('checkout')");
        Assert.True(await page.EvaluateAsync<bool>("() => demoTools.get('add_product') === window.originalAdd"));

        var invalid = await page.EvaluateAsync<string>("""
            () => demoTools.get('increment_counter').execute({ amount: 'invalid' }).catch(error => error.message)
            """);
        Assert.Equal("Invalid tool arguments.", invalid);

        var canceled = await page.GetByText("Ready to refresh.", new() { Exact = true })
            .EvaluateAsync<string>("""
                async status => {
                    const abort = new AbortController();
                    const observer = new MutationObserver(() => {
                        if (status.textContent === 'Refreshing…') abort.abort();
                    });
                    observer.observe(status, { childList: true, characterData: true, subtree: true });
                    try {
                        return await demoTools.get('refresh_catalog').execute({}, { signal: abort.signal })
                            .catch(error => error.name);
                    } finally {
                        observer.disconnect();
                    }
                }
                """).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("AbortError", canceled);
        await Assertions.Expect(page.GetByText("Refresh canceled.", new() { Exact = true })).ToBeVisibleAsync();

        var immediatelyCanceled = await page.EvaluateAsync<string>("""
            () => {
                const abort = new AbortController();
                const execution = demoTools.get('refresh_catalog').execute({}, { signal: abort.signal });
                abort.abort();
                return execution.catch(error => error.name);
            }
            """);
        Assert.Equal("AbortError", immediatelyCanceled);

        var refreshed = await page.EvaluateAsync<string>("() => demoTools.get('refresh_catalog_quick').execute({})");
        Assert.Equal("Catalog refreshed.", refreshed);
        await Assertions.Expect(page.GetByText(refreshed, new() { Exact = true })).ToBeVisibleAsync();

        if (server)
        {
            await page.EvaluateAsync("""
                () => {
                    window.previousDemoSocket = demoSocket;
                    demoSocket.close(4000);
                }
                """);
            await page.WaitForFunctionAsync("demoSocket !== previousDemoSocket && demoSocket.readyState === WebSocket.OPEN");
            await WaitForConditionAsync(() => page.EvaluateAsync<bool>("""
                () => demoTools.get('get_current_count').execute({}).then(count => count === 5, () => false)
                """));
            var afterReconnect = await page.EvaluateAsync<int>("() => demoTools.get('increment_counter').execute({ amount: 2 })");
            Assert.Equal(7, afterReconnect);
            await Assertions.Expect(page.GetByTestId("counter")).ToHaveTextAsync("7");
        }

        await page.GetByRole(AriaRole.Link, new() { Name = "Lifecycle" }).ClickAsync();
        await page.WaitForFunctionAsync("!window.demoTools.has('search_products')");
        await page.WaitForFunctionAsync("window.demoTools.has('increment_counter')");
        await page.GetByRole(AriaRole.Button, new() { Name = "Unmount first counter" }).ClickAsync();
        await page.WaitForFunctionAsync("!window.demoTools.has('increment_counter')");
        Assert.True(pageErrors.Count == 0, string.Join(Environment.NewLine, pageErrors));
    }

    [BrowserFact("WEBMCP_TEST_URL")]
    [Trait("Browser", "Simulated")]
    public async Task UnsupportedBrowserKeepsTheLocalPlaygroundAndMobileLayoutWorking()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright);
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 390, Height = 844 } });
        await page.AddInitScriptAsync("Object.defineProperty(document, 'modelContext', { value: undefined });");
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync(Environment.GetEnvironmentVariable("WEBMCP_TEST_URL")!);
        await Assertions.Expect(page.GetByText("Browser API unavailable", new() { Exact = false })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Refresh tools" }).ClickAsync();
        await page.GetByLabel("Tool", new() { Exact = true }).SelectOptionAsync("increment_counter");
        await page.GetByLabel("JSON arguments").FillAsync("""{"amount":3}""");
        await page.GetByRole(AriaRole.Button, new() { Name = "Run tool" }).ClickAsync();
        await Assertions.Expect(page.GetByTestId("counter")).ToHaveTextAsync("3");
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));

        var screenshot = Environment.GetEnvironmentVariable("WEBMCP_SCREENSHOT");
        if (!string.IsNullOrEmpty(screenshot))
            await page.ScreenshotAsync(new() { Path = screenshot, FullPage = true });
    }

    [BrowserFact("WEBMCP_TEST_URL", "WEBMCP_NATIVE")]
    [Trait("Browser", "Native")]
    public async Task DocumentModelContextExecutesTheRegisteredNativeTool()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright, native: true);
        var page = await browser.NewPageAsync();
        var chrome160 = Version.Parse(browser.Version).Major >= 160;
        if (chrome160)
        {
            await page.AddInitScriptAsync("""
                window.initialTools = new Promise(resolve => {
                    document.addEventListener("webmcp:registrationstarted", async event => {
                        await event.detail;
                        resolve(await document.modelContext.getTools());
                    }, { once: true });
                });
                """);
        }
        await page.GotoAsync(Environment.GetEnvironmentVariable("WEBMCP_TEST_URL")!);
        Assert.True(await page.EvaluateAsync<bool>("typeof document.modelContext?.executeTool === 'function'"),
            $"The document WebMCP API is unavailable in Chromium {browser.Version}.");
        var tool = chrome160
            ? await page.EvaluateHandleAsync("""
                async () => (await initialTools).find(tool => tool.name === 'increment_counter')
                """).WaitAsync(TimeSpan.FromSeconds(15))
            : await page.WaitForFunctionAsync("""
            () => new Promise(resolve => {
                const deadline = performance.now() + 10000;
                async function find() {
                    const tool = (await document.modelContext.getTools()).find(tool => tool.name === "increment_counter");
                    if (tool || performance.now() >= deadline) resolve(tool);
                    else setTimeout(find, 30);
                }
                find().catch(() => resolve(undefined));
            })
            """);
        if (chrome160)
        {
            Assert.True(await page.EvaluateAsync<bool>("""
                tool => !!tool && typeof document.modelContext.waitForToolsUntil === 'function'
                    && tool.source === window && tool.inputSchema.type === 'object'
                    && tool.title === 'Increment counter' && tool.outputSchema.type === 'integer'
                    && JSON.stringify(tool) === '{}'
                """, tool));
        }
        var result = await page.EvaluateAsync<string>("""
            async tool => {
                if (!tool) throw new Error("The native WebMCP registry did not expose increment_counter.");
                const result = await document.modelContext.executeTool(tool, { amount: 4 });
                return typeof result === "string" ? result : JSON.stringify(result);
            }
            """, tool);
        Assert.Equal("4", result);
        await Assertions.Expect(page.GetByTestId("counter")).ToHaveTextAsync("4");
        Assert.True(await page.EvaluateAsync<bool>("""
            async () => (await document.modelContext.getTools())
                .some(tool => tool.name === 'get_current_count' && tool.annotations?.readOnlyHint === true)
            """));

        await page.EvaluateAsync("""
            async () => {
                const refresh = (await document.modelContext.getTools()).find(tool => tool.name === 'refresh_catalog');
                window.nativeAbort = new AbortController();
                window.nativeRefresh = document.modelContext.executeTool(refresh, {}, { signal: nativeAbort.signal })
                    .catch(error => error.name);
            }
            """);
        await Assertions.Expect(page.GetByText("Refreshing…", new() { Exact = true })).ToBeVisibleAsync();
        Assert.Equal("AbortError", await page.EvaluateAsync<string>("() => { nativeAbort.abort(); return nativeRefresh; }"));
        await Assertions.Expect(page.GetByText("Refresh canceled.", new() { Exact = true })).ToBeVisibleAsync();

        await page.GetByRole(AriaRole.Link, new() { Name = "Lifecycle" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Unmount first counter" }).ClickAsync();
        await WaitForConditionAsync(() => page.EvaluateAsync<bool>("""
            async () => !(await document.modelContext.getTools()).some(tool => tool.name === 'increment_counter')
            """));
        Assert.True(await page.EvaluateAsync<bool>("""
            async tool => document.modelContext.executeTool(tool, { amount: 4 }).then(() => false, () => true)
            """, tool));
    }

    [BrowserFact("WEBMCP_TEST_URL", "WEBMCP_NATIVE")]
    [Trait("Browser", "Native")]
    public async Task NativeAvailabilityRetirementLetsAdmittedCallFinish() =>
        await CheckNativeRetirementAsync(disposeOwner: false);

    [BrowserFact("WEBMCP_TEST_URL", "WEBMCP_NATIVE")]
    [Trait("Browser", "Native")]
    public async Task NativeOwnerDisposalCancelsAnAdmittedCallAfterRetirement() =>
        await CheckNativeRetirementAsync(disposeOwner: true);

    private static async Task CheckNativeRetirementAsync(bool disposeOwner)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchAsync(playwright, native: true);
        var page = await browser.NewPageAsync();
        await page.GotoAsync(Environment.GetEnvironmentVariable("WEBMCP_TEST_URL")!);
        await page.GetByRole(AriaRole.Link, new() { Name = "Lifecycle" }).ClickAsync();
        await WaitForConditionAsync(() => page.EvaluateAsync<bool>("""
            async () => (await document.modelContext.getTools()).some(tool => tool.name === 'wait_for_release')
            """));
        var tool = await page.EvaluateHandleAsync("""
            async () => (await document.modelContext.getTools()).find(tool => tool.name === 'wait_for_release')
            """);
        await page.EvaluateAsync("""
            tool => {
                window.admittedCall = document.modelContext.executeTool(tool, {}).then(
                    result => ({ completed: true, result: String(result) }),
                    () => ({ completed: false }));
            }
            """, tool);
        await Assertions.Expect(page.GetByText("Tool call is waiting.", new() { Exact = true })).ToBeVisibleAsync();

        await page.GetByRole(AriaRole.Button, new() { Name = "Withdraw tool" }).ClickAsync();
        await WaitForConditionAsync(() => page.EvaluateAsync<bool>("""
            async () => !(await document.modelContext.getTools()).some(tool => tool.name === 'wait_for_release')
            """));
        Assert.True(await page.EvaluateAsync<bool>("""
            tool => document.modelContext.executeTool(tool, {}).then(() => false, () => true)
            """, tool).WaitAsync(TimeSpan.FromSeconds(10)));

        if (disposeOwner)
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Unmount first counter" }).ClickAsync();
            Assert.False(await page.EvaluateAsync<bool>(
                "async () => (await admittedCall).completed").WaitAsync(TimeSpan.FromSeconds(10)));
        }
        else
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Release tool call" }).ClickAsync();
            Assert.Equal("42", await page.EvaluateAsync<string>(
                "async () => (await admittedCall).result").WaitAsync(TimeSpan.FromSeconds(10)));
        }
    }

    private static async Task WaitForConditionAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await condition().WaitAsync(timeout.Token))
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
    }

    private static Task<IBrowser> LaunchAsync(IPlaywright playwright, bool native = false) =>
        playwright.Chromium.LaunchAsync(new()
        {
            ExecutablePath = Environment.GetEnvironmentVariable("WEBMCP_CHROMIUM"),
            Headless = !native,
            ChromiumSandbox = true,
            Args = native ? ["--enable-blink-features=WebMCP,WebMCPTesting"] : null
        });

    private sealed class BrowserFactAttribute : FactAttribute
    {
        public BrowserFactAttribute(params string[] variables)
        {
            var missing = variables.FirstOrDefault(variable => string.IsNullOrEmpty(Environment.GetEnvironmentVariable(variable)));
            if (missing is not null)
                Skip = $"Set {missing} to enable this browser test.";
        }
    }
}
