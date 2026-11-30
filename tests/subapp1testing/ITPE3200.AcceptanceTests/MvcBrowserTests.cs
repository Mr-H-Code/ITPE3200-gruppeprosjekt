using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;
using static ITPE3200.AcceptanceTests.MvcBrowserApplication;

namespace ITPE3200.AcceptanceTests;

[Trait("Category", "Browser")]
public sealed class MvcBrowserTests(BrowserFixture browser, ITestOutputHelper output) : IClassFixture<BrowserFixture>
{
    [Fact]
    public Task Sign_in_refresh_and_sign_out_control_access_to_protected_pages() => RunAsync(async (_, page, _) =>
    {
        await page.GotoAsync("/dashboard");
        await Expect(page).ToHaveURLAsync(LoginUrl);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Sign in", Exact = true })).ToBeVisibleAsync();

        await SubmitLoginAsync(page, StudentEmail, "incorrect password");
        await Expect(page.GetByText("Unable to sign in.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Sign out" })).ToHaveCountAsync(0);

        await SubmitLoginAsync(page, StudentEmail);
        await ExpectDashboardAsync(page);
        await page.ReloadAsync();
        await ExpectDashboardAsync(page);

        await page.GetByRole(AriaRole.Button, new() { Name = "Sign out" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Navigation)
            .GetByRole(AriaRole.Link, new() { Name = "Sign in", Exact = true })).ToBeVisibleAsync();
        await page.GotoAsync("/dashboard");
        await Expect(page).ToHaveURLAsync(LoginUrl);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Sign in", Exact = true })).ToBeVisibleAsync();
    });

    [Fact]
    public Task Admin_issues_a_link_and_a_separate_student_session_activates_and_signs_in() => RunAsync(async (_, admin, newPage) =>
    {
        const string email = "invited@browser.example.test";
        await SignInAsync(admin, AdminEmail);
        await admin.GetByRole(AriaRole.Link, new() { Name = "Students", Exact = true }).ClickAsync();
        await admin.GetByRole(AriaRole.Link, new() { Name = "Create account or issue a private link" }).ClickAsync();
        await admin.GetByLabel("Email", new() { Exact = true }).FillAsync(email);
        await admin.GetByRole(AriaRole.Button, new() { Name = "Issue setup link", Exact = true }).ClickAsync();
        await Expect(admin.GetByRole(AriaRole.Heading, new() { Name = "Setup link ready" })).ToBeVisibleAsync();
        var link = await admin.GetByLabel("Setup link", new() { Exact = true }).InputValueAsync();

        var student = await newPage();
        await student.GotoAsync(link);
        await Expect(student.GetByRole(AriaRole.Heading, new() { Name = "Choose your password" })).ToBeVisibleAsync();
        await student.GetByLabel("Password", new() { Exact = true }).FillAsync(Password);
        await student.GetByLabel("Confirm password", new() { Exact = true }).FillAsync(Password);
        await student.GetByRole(AriaRole.Button, new() { Name = "Set password" }).ClickAsync();
        await Expect(student).ToHaveURLAsync(LoginUrl);
        await SubmitLoginAsync(student, email);
        await ExpectDashboardAsync(student);
        await Expect(student.GetByRole(AriaRole.Link, new() { Name = "Students", Exact = true })).ToHaveCountAsync(0);
        await student.ReloadAsync();
        await ExpectDashboardAsync(student);
    });

    [Fact]
    public Task A_room_can_be_booked_and_found_in_my_bookings_after_reload() => RunAsync(async (app, page, _) =>
    {
        await SignInAsync(page);
        await OpenRoomBookingAsync(page);
        await Expect(page.GetByLabel("Room", new() { Exact = true })).ToHaveValueAsync(app.RoomId.ToString(CultureInfo.InvariantCulture));
        await FillBookingAsync(page, app.BookingDate, "1", "Browser subject", "");
        var submissions = new List<IRequest>();
        void RecordSubmission(object? sender, IRequest request)
        {
            if (request.Method == "POST") submissions.Add(request);
        }
        page.Request += RecordSubmission;
        await page.GetByRole(AriaRole.Button, new() { Name = "Save booking", Exact = true }).ClickAsync();
        await Expect(page.GetByText("The Topic field is required.", new() { Exact = true })).ToBeVisibleAsync();
        Assert.Empty(submissions); // Exercise client validation, not just the server's fallback.
        page.Request -= RecordSubmission;

        // jQuery revalidates a previously invalid field on keyup, as a user types.
        await page.GetByLabel("Topic", new() { Exact = true }).PressSequentiallyAsync("Browser topic");
        await page.GetByRole(AriaRole.Button, new() { Name = "Save booking", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Browser topic", Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByText($"Browser subject · {RoomName}", new() { Exact = true })).ToBeVisibleAsync();
        await OpenMyBookingsAsync(page);
        await page.ReloadAsync();
        await ExpectBookingAsync(page, "Browser topic", "Browser subject", RoomName, "08:00–10:00", "Open");
    });

    [Fact]
    public Task A_booking_can_be_edited_kept_at_confirmation_and_then_cancelled() => RunAsync(async (app, page, _) =>
    {
        await app.SeedBookingAsync();
        await SignInAsync(page);
        await OpenMyBookingsAsync(page);
        await page.GetByRole(AriaRole.Link, new() { Name = "Edit", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Edit booking", Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByLabel("Subject", new() { Exact = true })).ToHaveValueAsync("Original subject");
        await Expect(page.GetByLabel("Topic", new() { Exact = true })).ToHaveValueAsync("Original topic");
        await Expect(page.GetByLabel("Room", new() { Exact = true })).ToHaveValueAsync(app.RoomId.ToString(CultureInfo.InvariantCulture));
        await Expect(page.GetByLabel("Date", new() { Exact = true })).ToHaveValueAsync(DateText(app.BookingDate));
        await Expect(page.GetByLabel("Time slot", new() { Exact = true })).ToHaveValueAsync("1");
        await Expect(page.GetByLabel("Allow other students to join")).ToBeCheckedAsync();

        var newDate = app.BookingDate.AddDays(1);
        await page.GetByLabel("Room", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Label = OtherRoomName });
        await FillBookingAsync(page, newDate, "2", "Updated subject", "Updated topic", allowParticipants: false);
        await page.GetByRole(AriaRole.Button, new() { Name = "Save changes", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Updated topic", Exact = true })).ToBeVisibleAsync();
        await OpenMyBookingsAsync(page);
        await page.ReloadAsync();
        await ExpectBookingAsync(page, "Updated topic", "Updated subject", OtherRoomName, "10:00–12:00", "Private");
        await Expect(page.GetByText("Original topic", new() { Exact = true })).ToHaveCountAsync(0);

        // Reopen the saved form to verify the date as well as the visible listing.
        await page.GetByRole(AriaRole.Link, new() { Name = "Edit", Exact = true }).ClickAsync();
        await Expect(page.GetByLabel("Date", new() { Exact = true })).ToHaveValueAsync(DateText(newDate));
        await page.GetByRole(AriaRole.Link, new() { Name = "Cancel", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Cancel", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Cancel this booking?" })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Keep booking", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Updated topic", Exact = true })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Cancel booking", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Cancel booking", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "My bookings", Exact = true })).ToBeVisibleAsync();
        await page.ReloadAsync();
        await Expect(page.GetByText("You have no bookings yet.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Edit", Exact = true })).ToHaveCountAsync(0);
    });

    [Fact]
    public Task An_old_booking_explains_that_it_must_be_moved_to_the_future_before_saving() => RunAsync(async (app, page, _) =>
    {
        await app.SeedBookingAsync(date: DateOnly.FromDateTime(DateTime.Today.AddDays(-1)));
        await SignInAsync(page);
        await OpenMyBookingsAsync(page);
        await page.GetByRole(AriaRole.Link, new() { Name = "Edit", Exact = true }).ClickAsync();

        await Expect(page.GetByText("This booking has already started. To save your changes, choose a future date and time.",
            new() { Exact = true })).ToBeVisibleAsync();
        await page.GetByLabel("Date", new() { Exact = true }).FillAsync(DateText(app.BookingDate));
        await page.GetByRole(AriaRole.Button, new() { Name = "Save changes", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Original topic", Exact = true })).ToBeVisibleAsync();
    });

    [Fact]
    public Task A_conflict_keeps_the_form_values_and_another_slot_can_be_booked() => RunAsync(async (app, page, _) =>
    {
        await app.SeedBookingAsync(AdminEmail);
        await SignInAsync(page);
        await Expect(page.Locator(".rooms").GetByText("Free", new() { Exact = true })).ToHaveCountAsync(0);
        await OpenRoomBookingAsync(page);
        await FillBookingAsync(page, app.BookingDate, "1", "Conflict subject", "Conflict topic");
        await page.GetByRole(AriaRole.Button, new() { Name = "Save booking", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync(
            "This room is already booked for that time. Choose another room or time.");
        await Expect(page.GetByLabel("Subject", new() { Exact = true })).ToHaveValueAsync("Conflict subject");
        await Expect(page.GetByLabel("Topic", new() { Exact = true })).ToHaveValueAsync("Conflict topic");
        await Expect(page.GetByLabel("Room", new() { Exact = true })).ToHaveValueAsync(app.RoomId.ToString(CultureInfo.InvariantCulture));
        await Expect(page.GetByLabel("Date", new() { Exact = true })).ToHaveValueAsync(DateText(app.BookingDate));
        await Expect(page.GetByLabel("Time slot", new() { Exact = true })).ToHaveValueAsync("1");
        await Expect(page.GetByLabel("Allow other students to join")).ToBeCheckedAsync();

        await page.GetByLabel("Time slot", new() { Exact = true }).SelectOptionAsync("2");
        await page.GetByRole(AriaRole.Button, new() { Name = "Save booking", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Conflict topic", Exact = true })).ToBeVisibleAsync();
        await OpenMyBookingsAsync(page);
        await page.ReloadAsync();
        await ExpectBookingAsync(page, "Conflict topic", "Conflict subject", RoomName, "10:00–12:00", "Open");
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "View", Exact = true })).ToHaveCountAsync(1);
    });

    private static readonly Regex LoginUrl = new(@"/account/login(?:\?.*)?$", RegexOptions.IgnoreCase);

    private static async Task SignInAsync(IPage page, string email = StudentEmail)
    {
        await page.GotoAsync("/account/login");
        await SubmitLoginAsync(page, email);
        await ExpectDashboardAsync(page);
    }

    private static async Task SubmitLoginAsync(IPage page, string email, string password = Password)
    {
        await page.GetByLabel("Email", new() { Exact = true }).FillAsync(email);
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
    }

    private static Task ExpectDashboardAsync(IPage page) =>
        Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Where do you want to study today?" })).ToBeVisibleAsync();

    private static Task OpenRoomBookingAsync(IPage page) =>
        page.Locator(".room").Filter(new() { Has = page.GetByText(RoomName, new() { Exact = true }) })
            .GetByRole(AriaRole.Link, new() { Name = "Book", Exact = true }).ClickAsync();

    private static Task OpenMyBookingsAsync(IPage page) =>
        page.GetByRole(AriaRole.Link, new() { Name = "My bookings", Exact = true }).ClickAsync();

    private static async Task FillBookingAsync(IPage page, DateOnly date, string slot, string subject, string topic, bool allowParticipants = true)
    {
        await page.GetByLabel("Date", new() { Exact = true }).FillAsync(DateText(date));
        await page.GetByLabel("Time slot", new() { Exact = true }).SelectOptionAsync(slot);
        await page.GetByLabel("Subject", new() { Exact = true }).FillAsync(subject);
        await page.GetByLabel("Topic", new() { Exact = true }).FillAsync(topic);
        await page.GetByLabel("Allow other students to join").SetCheckedAsync(allowParticipants);
    }

    private static async Task ExpectBookingAsync(IPage page, string topic, string subject, string room, string time, string visibility)
    {
        var booking = page.Locator(".room").Filter(new() { Has = page.GetByText(topic, new() { Exact = true }) });
        await Expect(booking).ToHaveCountAsync(1);
        foreach (var text in new[] { topic, subject, room, time, visibility })
            await Expect(booking).ToContainTextAsync(text);
    }

    private static string DateText(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task RunAsync(Func<MvcBrowserApplication, IPage, Func<Task<IPage>>, Task> scenario,
        [CallerMemberName] string testName = "")
    {
        await using var app = new MvcBrowserApplication();
        await app.InitializeAsync();
        var contexts = new List<IBrowserContext>();
        async Task<IPage> NewPageAsync()
        {
            var context = await browser.Browser.NewContextAsync(new()
            {
                BaseURL = app.BaseUrl, IgnoreHTTPSErrors = true, Locale = "en-GB"
            });
            contexts.Add(context);
            context.SetDefaultTimeout(10_000);
            await context.RouteAsync("**/*", route =>
                route.Request.Url.StartsWith(app.BaseUrl + "/", StringComparison.Ordinal)
                    ? route.ContinueAsync() : route.AbortAsync());
            await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = true });
            return await context.NewPageAsync();
        }

        try { await scenario(app, await NewPageAsync(), NewPageAsync); }
        catch
        {
            var project = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../.."));
            var artifacts = Path.Combine(project, "test-results", $"{testName}-{Guid.NewGuid():N}");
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
                catch (Exception error) { output.WriteLine($"Could not capture context {index}: {error.Message}"); }
            }
            throw;
        }
        finally
        {
            foreach (var context in contexts)
                await context.CloseAsync();
        }
    }
}
