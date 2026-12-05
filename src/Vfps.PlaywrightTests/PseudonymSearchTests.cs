namespace Vfps.PlaywrightTests;

public class PseudonymSearchTests(PlaywrightFixture fixture) : VfpsPageTestBase(fixture)
{
    [Fact]
    public async Task Times_AreShownInTheBrowsersTimeZone()
    {
        // Every other page converted its times; this one showed UTC, unlabelled, beside them.
        var cdp = await Context.NewCDPSessionAsync(Page);
        await cdp.SendAsync(
            "Emulation.setTimezoneOverride",
            new Dictionary<string, object> { ["timezoneId"] = "Pacific/Auckland" }
        );

        var name = $"e2e-times-{UniqueSuffix()}";
        await CreateNamespaceAsync(name);
        await Page.APIRequest.PostAsync(
            $"{PlaywrightFixture.BaseUrl}/v1/namespaces/{name}/pseudonyms",
            new() { DataObject = new { originalValue = "alice" } }
        );

        await GotoAsync($"/ui/namespaces/{name}/pseudonyms");

        var expected = TimeZoneInfo
            .ConvertTime(
                DateTimeOffset.UtcNow,
                TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland")
            )
            .ToString("yyyy-MM-dd HH");
        await Expect(Page.Locator(".pseudonym-grid tbody td").Nth(2)).ToContainTextAsync(expected);
    }

    [Fact]
    public async Task Search_RunsOnEnterAndOnTheSearchButton_NotWhileTyping()
    {
        var name = $"e2e-search-{UniqueSuffix()}";
        await CreateNamespaceWithPseudonymsAsync(name, "alice", "alicia", "bob");

        await GotoAsync($"/ui/namespaces/{Uri.EscapeDataString(name)}/pseudonyms");
        await Expect(OriginalValue("bob")).ToBeVisibleAsync();

        var search = Page.Locator("#pseudonymSearch");
        await FillInputAsync(search, "bob");

        // Well past the 300ms the grid's own search box used to wait after the last keystroke.
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        await Expect(OriginalValue("alice")).ToBeVisibleAsync();

        await search.PressAsync("Enter");
        await Expect(OriginalValue("alice")).ToHaveCountAsync(0);
        await Expect(OriginalValue("bob")).ToBeVisibleAsync();

        await FillInputAsync(search, "ali");
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Search" })
            .ClickAsync();
        await Expect(OriginalValue("bob")).ToHaveCountAsync(0);
        await Expect(OriginalValue("alice")).ToBeVisibleAsync();
        await Expect(OriginalValue("alicia")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Search_OfAnEmptyBox_ListsEverythingAgain()
    {
        var name = $"e2e-search-{UniqueSuffix()}";
        await CreateNamespaceWithPseudonymsAsync(name, "alice", "bob");

        await GotoAsync($"/ui/namespaces/{Uri.EscapeDataString(name)}/pseudonyms");
        var search = Page.Locator("#pseudonymSearch");
        await FillInputAsync(search, "bob");
        await search.PressAsync("Enter");
        // Both halves: while the search runs the grid shows a skeleton and neither is on screen,
        // so "alice is gone" alone would let the next step start before this one has finished.
        await Expect(OriginalValue("alice")).ToHaveCountAsync(0);
        await Expect(OriginalValue("bob")).ToBeVisibleAsync();

        await FillInputAsync(search, "");
        await search.PressAsync("Enter");
        await Expect(OriginalValue("alice")).ToBeVisibleAsync();
        await Expect(OriginalValue("bob")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Search_SubmittedAgainWhileTheFirstIsStillRunning_ShowsTheLatestOne()
    {
        // Regression test: the grid of a search that had been replaced could still ask for its
        // rows and then reset the loading state of the search that replaced it, leaving that one
        // on its skeleton for good. It depends on timing - the second Enter has to land while the
        // first search is in flight - so the pair is repeated.
        var name = $"e2e-search-{UniqueSuffix()}";
        await CreateNamespaceWithPseudonymsAsync(name, "alice", "bob");

        for (var attempt = 0; attempt < 15; attempt++)
        {
            // A fresh page each time: the first search after a page load is where this happened.
            await GotoAsync($"/ui/namespaces/{Uri.EscapeDataString(name)}/pseudonyms");
            var search = Page.Locator("#pseudonymSearch");
            await Expect(OriginalValue("bob")).ToBeVisibleAsync();

            await FillInputAsync(search, "bob");
            await search.PressAsync("Enter");
            await Task.Delay(attempt % 3 * 30, TestContext.Current.CancellationToken);
            await FillInputAsync(search, "");
            await search.PressAsync("Enter");

            await Expect(OriginalValue("alice")).ToBeVisibleAsync();
            await Expect(OriginalValue("bob")).ToBeVisibleAsync();
        }
    }

    [Fact]
    public async Task Create_WithAValueFailingTheNamespacesPattern_ShowsTheErrorInTheDialog()
    {
        var name = $"e2e-regex-{UniqueSuffix()}";
        var created = await Context.APIRequest.PostAsync(
            $"{PlaywrightFixture.BaseUrl}/v1/namespaces",
            new APIRequestContextOptions
            {
                DataObject = new
                {
                    name,
                    pseudonymGenerationMethod = "PSEUDONYM_GENERATION_METHOD_SECURE_RANDOM_BASE64URL_ENCODED",
                    pseudonymLength = 16,
                    originalValueValidationRegex = @"^\d*$",
                },
            }
        );
        created.Ok.Should().BeTrue();

        await GotoAsync($"/ui/namespaces/{Uri.EscapeDataString(name)}/pseudonyms");
        await Page.ClickAsync("#showCreatePseudonymButton");

        // A rejected value used to escape the dialog's error handling and take down the whole
        // circuit, replacing the page with Blazor's "reload to continue" fallback.
        await FillInputAsync("#originalValue", "asd");
        await Page.ClickAsync("#createPseudonymButton");

        await Expect(Page.Locator("#createPseudonymError"))
            .ToContainTextAsync("does not match the required pattern");

        // The circuit survived: the same dialog still accepts a value that passes.
        await FillInputAsync("#originalValue", "123");
        await Page.ClickAsync("#createPseudonymButton");
        await Expect(Page.Locator("#createPseudonymError")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task ParentAndChainedBrowseLinks_LoadTheOtherNamespace()
    {
        // Both links lead to this same page for another namespace, so Blazor kept the component
        // and only changed NamespaceName: the URL changed, and the page stayed as it was.
        var parent = $"e2e-parent-{UniqueSuffix()}";
        var child = $"e2e-child-{UniqueSuffix()}";
        await CreateNamespaceWithPseudonymsAsync(parent, "alice");
        await CreateChildNamespaceWithPseudonymsAsync(child, parent, "bob");

        await GotoAsync($"/ui/namespaces/{Uri.EscapeDataString(child)}/pseudonyms");
        await Expect(OriginalValue("bob")).ToBeVisibleAsync();

        await Page.Locator("[data-testid=namespace-settings]")
            .GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = parent, Exact = true })
            .ClickAsync();

        await Expect(Page.Locator("h1")).ToContainTextAsync(parent);
        await Expect(OriginalValue("alice")).ToBeVisibleAsync();
        await Expect(OriginalValue("bob")).ToHaveCountAsync(0);

        await Page.Locator("[data-testid=chainPseudonymButton]").ClickAsync();
        await Page.ClickAsync("#chainPseudonymButton");
        await Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Browse" })
            .ClickAsync();

        await Expect(Page.Locator("h1")).ToContainTextAsync(child);
        await Expect(OriginalValue("bob")).ToBeVisibleAsync();
        await Expect(OriginalValue("alice")).ToHaveCountAsync(0);
        // The dialog belonged to the parent's page and is gone with it.
        await Expect(Page.Locator("#chainPseudonymButton")).ToHaveCountAsync(0);
    }

    private ILocator OriginalValue(string value) =>
        Page.Locator("code").GetByText(value, new LocatorGetByTextOptions { Exact = true });

    private Task CreateNamespaceWithPseudonymsAsync(string name, params string[] values) =>
        CreateChildNamespaceWithPseudonymsAsync(name, parentName: null, values);

    private async Task CreateChildNamespaceWithPseudonymsAsync(
        string name,
        string? parentName,
        params string[] values
    )
    {
        var created = await Context.APIRequest.PostAsync(
            $"{PlaywrightFixture.BaseUrl}/v1/namespaces",
            new APIRequestContextOptions
            {
                DataObject = new
                {
                    name,
                    pseudonymGenerationMethod = "PSEUDONYM_GENERATION_METHOD_SECURE_RANDOM_BASE64URL_ENCODED",
                    pseudonymLength = 16,
                    parentName,
                },
            }
        );
        created.Ok.Should().BeTrue();

        foreach (var value in values)
        {
            var pseudonym = await Context.APIRequest.PostAsync(
                $"{PlaywrightFixture.BaseUrl}/v1/namespaces/{name}/pseudonyms",
                new APIRequestContextOptions { DataObject = new { originalValue = value } }
            );
            pseudonym.Ok.Should().BeTrue();
        }
    }
}
