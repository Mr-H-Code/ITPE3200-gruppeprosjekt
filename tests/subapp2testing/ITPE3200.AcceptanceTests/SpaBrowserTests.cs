using System.Globalization;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using ITPE3200.Api.DTOs;
using ITPE3200.Core.Bookings;
using ITPE3200.Core.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Subapp2.Testing;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace Subapp2.AcceptanceTests;

[Trait("Category", "Browser")]
public sealed class SpaBrowserTests(BrowserFixture browser, ITestOutputHelper output) : IClassFixture<BrowserFixture>
{
    [Theory]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    public Task Fresh_installation_prompts_for_the_key_only_when_required(string environment, bool requiresKey) =>
        RunAsync(async (app, page, _) =>
        {
            if (!requiresKey)
                app.Services.GetRequiredService<IConfiguration>()["InitialSetup:Key"] = null;
            await page.GotoAsync("/");
            var setup = page.GetByRole(AriaRole.Button, new() { Name = "Set up the first administrator" });
            await setup.ClickAsync();
            var key = page.GetByLabel("Private setup key");
            await Expect(key).ToHaveCountAsync(requiresKey ? 1 : 0);
            if (requiresKey) await key.FillAsync(ApiApplication.SetupKey);
            await page.GetByLabel("Email", new() { Exact = true }).FillAsync(ApiApplication.Admin);
            await page.GetByLabel("Password (15–128 characters)", new() { Exact = true }).FillAsync(ApiApplication.Password);
            await page.GetByLabel("Confirm password", new() { Exact = true }).FillAsync(ApiApplication.Password);
            await page.GetByRole(AriaRole.Button, new() { Name = "Create administrator" }).ClickAsync();
            await Expect(page.GetByText("Administrator created. Sign in with your new account.")).ToBeVisibleAsync();
            await SignInAsync(page, ApiApplication.Admin);
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Admin", Exact = true })).ToBeVisibleAsync();
        }, accounts: false, environment: environment);

    [Fact]
    public Task Restoring_after_a_temporary_outage_keeps_the_session() => RunAsync(async (_, page, _) =>
    {
        await SignInAsync(page, ApiApplication.Student);
        await page.RouteAsync("**/api/auth/me", route => route.FulfillAsync(new() { Status = 503 }));
        await page.ReloadAsync();
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("Could not check your session");
        await Expect(page.GetByRole(AriaRole.Navigation, new() { Name = "Main navigation" })).ToHaveCountAsync(0);
        await page.UnrouteAsync("**/api/auth/me");
        await page.GetByRole(AriaRole.Button, new() { Name = "Retry" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Navigation, new() { Name = "Main navigation" })).ToBeVisibleAsync();
    });

    [Fact]
    public Task Reload_restores_the_current_tab_and_server_revocation_returns_to_sign_in() => RunAsync(async (app, page, _) =>
    {
        await SignInAsync(page, ApiApplication.Student);
        await NavigateAsync(page, "Groups");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Open study groups" })).ToBeVisibleAsync();
        await page.ReloadAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Open study groups" })).ToBeVisibleAsync();

        await page.GetByRole(AriaRole.Button, new() { Name = "Sign out", Exact = true }).ClickAsync();
        await page.ReloadAsync();
        await Expect(SignInHeading(page)).ToBeVisibleAsync();
        await SignInAsync(page, ApiApplication.Student);
        await app.ChangeUserAsync(ApiApplication.Student, async (users, user) =>
            Assert.True((await users.UpdateSecurityStampAsync(user)).Succeeded));
        await NavigateAsync(page, "Groups");
        await Expect(SignInHeading(page)).ToBeVisibleAsync();
        await Expect(page.GetByText("Your session ended. Please sign in again.", new() { Exact = true })).ToBeVisibleAsync();
    });

    [Fact]
    public Task Admin_invites_a_student_who_activates_in_a_separate_browser_session() => RunAsync(async (_, admin, newPage) =>
    {
        const string email = "invited-browser@subapp2.example.test";
        await SignInAsync(admin, ApiApplication.Admin);
        await NavigateAsync(admin, "Admin");
        await admin.GetByLabel("Student email", new() { Exact = true }).FillAsync(email);
        await admin.GetByRole(AriaRole.Button, new() { Name = "Issue activation link", Exact = true }).ClickAsync();
        var link = admin.Locator(".activation-link a");
        await Expect(link).ToBeVisibleAsync();
        var student = await newPage();
        await student.GotoAsync((await link.GetAttributeAsync("href"))!);
        await Expect(student.GetByRole(AriaRole.Heading, new() { Name = "Activate your account" })).ToBeVisibleAsync();
        await student.GetByLabel("Password (15–128 characters)", new() { Exact = true }).FillAsync(ApiApplication.Password);
        await student.GetByLabel("Confirm password", new() { Exact = true }).FillAsync(ApiApplication.Password);
        await student.GetByRole(AriaRole.Button, new() { Name = "Set password", Exact = true }).ClickAsync();
        await Expect(student.GetByText("Account activated. You can now sign in.", new() { Exact = true })).ToBeVisibleAsync();
        await SignInAsync(student, email);
        await Expect(student.GetByRole(AriaRole.Navigation, new() { Name = "Main navigation" })
            .GetByRole(AriaRole.Button, new() { Name = "Admin", Exact = true })).ToHaveCountAsync(0);
    });

    [Fact]
    public Task Booking_changes_are_persisted_and_cancellation_requires_confirmation() => RunAsync(async (_, page, _) =>
    {
        await SignInAsync(page, ApiApplication.Student);
        await OpenBookingAsync(page);
        var form = BookingForm(page, "Create booking");
        await FillBookingAsync(form, "Browser booking", "1");
        await ClickAsync(form, "Create booking");
        var card = Card(page, "Browser booking");
        await Expect(card).ToBeVisibleAsync();
        await page.ReloadAsync();
        await Expect(card).ToContainTextAsync(ApiApplication.RoomName);
        await ClickAsync(card, "Edit booking");
        form = BookingForm(page, "Save booking");
        await Expect(form.GetByLabel("Topic", new() { Exact = true })).ToHaveValueAsync("Browser booking");
        await form.GetByLabel("Room").SelectOptionAsync(new SelectOptionValue { Label = $"{ApiApplication.OtherRoomName} · 4 seats" });
        await FillBookingAsync(form, "Edited booking", "2", open: false);
        await ClickAsync(form, "Save booking");
        card = Card(page, "Edited booking");
        await Expect(card).ToContainTextAsync("Private session");
        await page.ReloadAsync();
        await Expect(card).ToContainTextAsync(ApiApplication.OtherRoomName);
        await Expect(card).ToContainTextAsync("10:00–12:00");

        await AnswerConfirmationAsync(page, card, "Cancel booking", accept: false, "Cancel Edited booking?");
        await Expect(card).ToBeVisibleAsync();
        await AnswerConfirmationAsync(page, card, "Cancel booking", accept: true, "The group and its chat will also be deleted.");
        await Expect(page.GetByText("No results found.", new() { Exact = true })).ToBeVisibleAsync();
        await page.ReloadAsync();
        await Expect(page.GetByText("No results found.", new() { Exact = true })).ToBeVisibleAsync();
    });

    [Fact]
    public Task An_old_booking_explains_that_it_must_be_moved_to_the_future_before_saving() => RunAsync(async (app, page, _) =>
    {
        var pastDate = ApiApplication.BookingDate.AddDays(-2);
        var (start, end) = BookingRules.GetSlot(pastDate, 1);
        await app.WithDatabaseAsync(async db =>
        {
            var userId = await db.Users.Where(user => user.Email == ApiApplication.Student)
                .Select(user => user.Id).SingleAsync();
            db.Bookings.Add(new Booking
            {
                UserId = userId,
                RoomId = app.RoomId,
                StartTime = start,
                EndTime = end,
                StudySession = new StudySession
                {
                    CreatedByUserId = userId,
                    RoomId = app.RoomId,
                    StartTime = start,
                    EndTime = end,
                    Subject = "Browser subject",
                    Title = "Old booking",
                    AllowParticipants = 1
                }
            });
            await db.SaveChangesAsync();
        });

        await SignInAsync(page, ApiApplication.Student);
        await NavigateAsync(page, "My bookings");
        await ClickAsync(Card(page, "Old booking"), "Edit booking");
        var form = BookingForm(page, "Save booking");
        await Expect(form.GetByText("This booking has already started. To save your changes, choose a future date and time.",
            new() { Exact = true })).ToBeVisibleAsync();
        await form.GetByLabel("Date", new() { Exact = true })
            .FillAsync(ApiApplication.BookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        await ClickAsync(form, "Save booking");
        await Expect(Card(page, "Old booking")).ToContainTextAsync(ApiApplication.RoomName);
    });

    [Fact]
    public Task Stale_availability_shows_a_conflict_and_preserves_the_form_for_a_retry() => RunAsync(async (app, page, _) =>
    {
        await SignInAsync(page, ApiApplication.Student);
        var room = Card(page, ApiApplication.RoomName);
        await Expect(room.GetByText("Enabled", new() { Exact = true })).ToBeVisibleAsync();
        var search = BookingForm(page, "Search rooms");
        await search.GetByLabel("Room name", new() { Exact = true }).FillAsync(ApiApplication.RoomName);
        var date = ApiApplication.BookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await search.GetByLabel("Date", new() { Exact = true }).FillAsync(date);
        await search.GetByLabel("Time slot").SelectOptionAsync("1");
        var results = await page.RunAndWaitForResponseAsync(() => ClickAsync(search, "Search rooms"),
            response => response.Url.Contains("/api/rooms/search?", StringComparison.Ordinal) &&
                response.Url.Contains("timeSlot=1", StringComparison.Ordinal));
        Assert.Equal(200, results.Status);
        await Expect(room.GetByText("Free for this slot", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Article)).ToHaveCountAsync(1);
        await OpenBookingAsync(page);
        var form = BookingForm(page, "Create booking");
        await Expect(form.GetByLabel("Date", new() { Exact = true })).ToHaveValueAsync(date);
        await Expect(form.GetByLabel("Time slot")).ToHaveValueAsync("1");
        await form.GetByLabel("Subject", new() { Exact = true }).FillAsync("Browser subject");
        await form.GetByLabel("Topic", new() { Exact = true }).FillAsync("Recovered booking");
        await SeedBookingAsync(app, "Competing booking");
        await ClickAsync(form, "Create booking");
        await Expect(form.GetByRole(AriaRole.Alert)).ToContainTextAsync("This room is already booked for that time.");
        await Expect(form.GetByLabel("Topic", new() { Exact = true })).ToHaveValueAsync("Recovered booking");
        await Expect(form.GetByLabel("Time slot")).ToHaveValueAsync("1");
        await form.GetByLabel("Time slot").SelectOptionAsync("2");
        await ClickAsync(form, "Create booking");
        await Expect(Card(page, "Recovered booking")).ToContainTextAsync("10:00–12:00");
        await Expect(page.GetByRole(AriaRole.Article)).ToHaveCountAsync(1);
    });

    [Fact]
    public Task A_student_joins_from_open_groups_sees_the_group_in_my_groups_and_can_leave() => RunAsync(async (app, owner, newPage) =>
    {
        const string title = "Shared browser group";
        await SeedBookingAsync(app, title);
        await SignInAsync(owner, ApiApplication.Owner);
        await NavigateAsync(owner, "Groups");
        await ClickAsync(Card(owner, title), "Open chat");

        var student = await newPage();
        await SignInAsync(student, ApiApplication.Student);
        await NavigateAsync(student, "Groups");
        await ClickAsync(Card(student, title), "Join");
        await Expect(student.GetByRole(AriaRole.Heading, new() { Name = "Session chat" })).ToBeVisibleAsync();
        await student.GetByLabel("New message", new() { Exact = true }).FillAsync("Hello from the student");
        await student.GetByRole(AriaRole.Button, new() { Name = "Send message", Exact = true }).ClickAsync();
        await Expect(student.GetByText("Hello from the student", new() { Exact = true })).ToBeVisibleAsync();
        await owner.GetByRole(AriaRole.Button, new() { Name = "Refresh messages", Exact = true }).ClickAsync();
        await Expect(owner.GetByText("Hello from the student", new() { Exact = true })).ToBeVisibleAsync();

        var groups = student.GetByRole(AriaRole.Navigation, new() { Name = "Study group views" });
        await ClickAsync(groups, "My groups");
        await Expect(Card(student, title)).ToContainTextAsync("Participant");
        await ClickAsync(Card(student, title), "View session");
        var details = student.Locator(".session-detail");
        await AnswerConfirmationAsync(student, details, "Leave session", accept: true, $"Leave {title}?");
        await Expect(details.GetByLabel("New message", new() { Exact = true })).ToHaveCountAsync(0);
        await Expect(Card(student, title)).ToHaveCountAsync(0);
        await Expect(student.GetByText("No results found.", new() { Exact = true })).ToBeVisibleAsync();
    });

    private static Task NavigateAsync(IPage page, string name) =>
        ClickAsync(page.GetByRole(AriaRole.Navigation, new() { Name = "Main navigation" }), name);

    private static Task ClickAsync(ILocator area, string name) =>
        area.GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();

    private static ILocator SignInHeading(IPage page) =>
        page.GetByRole(AriaRole.Heading, new() { Name = "Sign in", Exact = true });

    private static async Task SignInAsync(IPage page, string email)
    {
        if (page.Url == "about:blank") await page.GotoAsync("/");
        await page.GetByLabel("Email", new() { Exact = true }).FillAsync(email);
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(ApiApplication.Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Find a room" })).ToBeVisibleAsync();
    }

    private static Task OpenBookingAsync(IPage page) =>
        page.GetByRole(AriaRole.Button, new() { Name = $"Book {ApiApplication.RoomName}", Exact = true }).ClickAsync();

    private static ILocator BookingForm(IPage page, string submit) => page.Locator("form").Filter(new()
    {
        Has = page.GetByRole(AriaRole.Button, new() { Name = submit, Exact = true })
    });

    private static ILocator Card(IPage page, string title) => page.GetByRole(AriaRole.Article).Filter(new()
    {
        Has = page.GetByRole(AriaRole.Heading, new() { Name = title, Exact = true })
    });

    private static async Task FillBookingAsync(ILocator form, string topic, string slot, bool open = true)
    {
        await form.GetByLabel("Date", new() { Exact = true }).FillAsync(ApiApplication.BookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        await form.GetByLabel("Time slot").SelectOptionAsync(slot);
        await form.GetByLabel("Subject", new() { Exact = true }).FillAsync("Browser subject");
        await form.GetByLabel("Topic", new() { Exact = true }).FillAsync(topic);
        await form.GetByLabel("Allow other students to join").SetCheckedAsync(open);
    }

    private static async Task SeedBookingAsync(ApiApplication app, string title)
    {
        using var owner = await app.SignedInAsync();
        using var response = await owner.PostAsJsonAsync("/api/bookings", new BookingInputDto
        {
            RoomId = app.RoomId, Date = ApiApplication.BookingDate, TimeSlot = 1,
            Topic = title, Subject = "Browser subject", AllowParticipants = true
        });
        response.EnsureSuccessStatusCode();
    }

    private static async Task AnswerConfirmationAsync(IPage page, ILocator area, string button, bool accept, string expected)
    {
        var confirmation = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        async void Answer(object? sender, IDialog dialog)
        {
            try
            {
                if (accept) await dialog.AcceptAsync();
                else await dialog.DismissAsync();
                confirmation.TrySetResult(dialog.Message);
            }
            catch (Exception error) { confirmation.TrySetException(error); }
        }

        page.Dialog += Answer;
        try
        {
            await ClickAsync(area, button);
            Assert.Contains(expected, await confirmation.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally { page.Dialog -= Answer; }
    }

    private async Task RunAsync(Func<ApiApplication, IPage, Func<Task<IPage>>, Task> scenario,
        bool accounts = true, string environment = "Testing",
        [CallerMemberName] string testName = "")
    {
        await using var app = await ApiApplication.StartAsync(accounts: accounts, useKestrel: true, environment: environment);
        await using var frontend = await FrontendServer.StartAsync(app.BaseUrl);
        app.Services.GetRequiredService<IConfiguration>()["Frontend:Origin"] = frontend.BaseUrl;

        var contexts = new List<IBrowserContext>();
        async Task<IPage> NewPageAsync()
        {
            var context = await browser.Browser.NewContextAsync(new() { BaseURL = frontend.BaseUrl, Locale = "en-GB" });
            contexts.Add(context);
            context.SetDefaultTimeout(10_000);
            await context.RouteAsync("**/*", route => route.Request.Url.StartsWith(frontend.BaseUrl + "/", StringComparison.Ordinal)
                ? route.ContinueAsync() : route.AbortAsync());
            await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = true });
            return await context.NewPageAsync();
        }

        try { await scenario(app, await NewPageAsync(), NewPageAsync); }
        catch
        {
            var artifacts = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../..", "test-results",
                $"{testName}-{Guid.NewGuid():N}"));
            Directory.CreateDirectory(artifacts);
            output.WriteLine($"Browser failure artifacts: {artifacts}");
            for (var index = 0; index < contexts.Count; index++)
            {
                try
                {
                    foreach (var page in contexts[index].Pages)
                        await page.ScreenshotAsync(new() { Path = Path.Combine(artifacts, $"context-{index}.png"), FullPage = true });
                    await contexts[index].Tracing.StopAsync(new() { Path = Path.Combine(artifacts, $"context-{index}.zip") });
                }
                catch (Exception error) { output.WriteLine($"Could not save browser artifacts: {error.Message}"); }
            }
            throw;
        }
        finally
        {
            foreach (var context in contexts) await context.CloseAsync();
        }
    }
}
