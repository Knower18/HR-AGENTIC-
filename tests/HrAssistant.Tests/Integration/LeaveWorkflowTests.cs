using System.Net;
using System.Net.Http.Json;
using HrAssistant.Application.Common.Models;
using HrAssistant.Application.Leave;
using HrAssistant.Domain;

namespace HrAssistant.Tests.Integration;

/// <summary>
/// End-to-end leave workflow against the real API + LocalDB with the seeded demo accounts.
/// Every test books its own future week (see <see cref="Week"/>) so requests never overlap across tests,
/// and balance assertions are relative (before/after) because the database is shared by the whole test run.
/// </summary>
public class LeaveWorkflowTests : ApiTestBase
{
    private const string Sara = "sara.ahmed@demo-hr.local";    // EMP-1001, annual balance 21
    private const string Omar = "omar.khalil@demo-hr.local";   // EMP-1002
    private const string Lina = "lina.hassan@demo-hr.local";   // EMP-1003, annual balance 2
    private const string HrManager = "hr.manager@demo-hr.local";
    private const string EmployeePassword = "Employee123!";
    private const string ManagerPassword = "Manager123!";

    private static int _weekCounter;

    public LeaveWorkflowTests(CustomWebApplicationFactory factory) : base(factory) { }

    /// <summary>A Sunday at least two weeks ahead; each call hands out a later week so tests never overlap.</summary>
    private static DateOnly Week()
    {
        var slot = Interlocked.Increment(ref _weekCounter);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var daysUntilSunday = ((int)DayOfWeek.Sunday - (int)today.DayOfWeek + 7) % 7;
        var nextSunday = today.AddDays(daysUntilSunday == 0 ? 7 : daysUntilSunday);
        return nextSunday.AddDays(7 * (slot + 1));
    }

    private static object Request(LeaveType type, DateOnly start, DateOnly end, string? reason = null) =>
        new { leaveType = type.ToString(), startDate = start.ToString("yyyy-MM-dd"), endDate = end.ToString("yyyy-MM-dd"), reason };

    private static async Task<ProblemBody> ProblemOf(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        return (await response.Content.ReadFromJsonAsync<ProblemBody>(Json))!;
    }

    private async Task<LeaveRequestDto> CreateRequestAsync(HttpClient client, LeaveType type, DateOnly start, DateOnly end, string? reason = null)
    {
        var response = await client.PostAsJsonAsync("/api/leave-requests", Request(type, start, end, reason));
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        response.Headers.Location.Should().NotBeNull();
        return (await response.Content.ReadFromJsonAsync<LeaveRequestDto>(Json))!;
    }

    private static Task<LeaveBalanceDto> BalanceAsync(HttpClient client) =>
        client.GetFromJsonAsync<LeaveBalanceDto>("/api/leave-requests/balance", Json)!;

    /// <summary>Cancels the caller's pending requests so a test can reason about an exact available balance.</summary>
    private static async Task CancelAllPendingAsync(HttpClient client)
    {
        var mine = await client.GetFromJsonAsync<List<LeaveRequestDto>>("/api/leave-requests", Json);
        foreach (var pending in mine!.Where(r => r.Status == LeaveStatus.Pending))
            (await client.PostAsync($"/api/leave-requests/{pending.Id}/cancel", null)).EnsureSuccessStatusCode();
    }

    // ---------- Scenario 1: insufficient balance ----------

    [Fact]
    public async Task Employee_with_two_days_requesting_four_annual_days_gets_422_mentioning_balance()
    {
        var lina = await CreateAuthenticatedClientAsync(Lina, EmployeePassword);
        await CancelAllPendingAsync(lina);   // other tests may have left pending days reserved
        var sunday = Week();

        var response = await lina.PostAsJsonAsync("/api/leave-requests", Request(LeaveType.Annual, sunday, sunday.AddDays(3)));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = await ProblemOf(response);
        problem.Status.Should().Be(422);
        problem.Detail.Should().Be("Insufficient annual leave balance: 2 days available, 4 requested.");
    }

    // ---------- Scenario 2: invalid dates ----------

    [Fact]
    public async Task End_before_start_is_rejected_with_a_meaningful_detail()
    {
        var sara = await CreateAuthenticatedClientAsync(Sara, EmployeePassword);
        var sunday = Week();

        var response = await sara.PostAsJsonAsync("/api/leave-requests", Request(LeaveType.Annual, sunday.AddDays(3), sunday));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = await ProblemOf(response);
        problem.Detail.Should().Contain("before start date");
    }

    [Fact]
    public async Task Start_date_in_the_past_is_rejected_with_422()
    {
        var sara = await CreateAuthenticatedClientAsync(Sara, EmployeePassword);
        var lastWeek = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-10);

        var response = await sara.PostAsJsonAsync("/api/leave-requests", Request(LeaveType.Annual, lastWeek, lastWeek.AddDays(1)));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = await ProblemOf(response);
        problem.Detail.Should().Contain("in the past");
    }

    [Fact]
    public async Task Weekend_only_range_is_rejected_with_422()
    {
        var sara = await CreateAuthenticatedClientAsync(Sara, EmployeePassword);
        var friday = Week().AddDays(5);

        var response = await sara.PostAsJsonAsync("/api/leave-requests", Request(LeaveType.Annual, friday, friday.AddDays(1)));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ProblemOf(response)).Detail.Should().Contain("no working days");
    }

    [Fact]
    public async Task Missing_fields_are_rejected_with_400_and_errors_map()
    {
        var sara = await CreateAuthenticatedClientAsync(Sara, EmployeePassword);

        var response = await sara.PostAsJsonAsync("/api/leave-requests", new { reason = "no dates" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("startDate").And.Contain("leaveType");
    }

    // ---------- Scenarios 3–7: create → approve → conflicts ----------

    [Fact]
    public async Task Full_approval_flow_deducts_balance_once_and_writes_audit_and_notification()
    {
        var sara = await CreateAuthenticatedClientAsync(Sara, EmployeePassword);
        var hr = await CreateAuthenticatedClientAsync(HrManager, ManagerPassword);
        var sunday = Week();
        var balanceBefore = await BalanceAsync(sara);

        // (3) create: 201 Pending with 3 working days (Sun–Tue)
        var created = await CreateRequestAsync(sara, LeaveType.Annual, sunday, sunday.AddDays(2), "Family trip");
        created.Status.Should().Be(LeaveStatus.Pending);
        created.DaysRequested.Should().Be(3);
        created.EmployeeCode.Should().Be("EMP-1001");
        created.EmployeeName.Should().Be("Sara Ahmed");
        created.Reason.Should().Be("Family trip");

        var mine = await sara.GetFromJsonAsync<List<LeaveRequestDto>>("/api/leave-requests", Json);
        mine.Should().Contain(r => r.Id == created.Id);

        var pendingBalance = await BalanceAsync(sara);
        pendingBalance.AnnualLeaveBalance.Should().Be(balanceBefore.AnnualLeaveBalance);
        pendingBalance.PendingAnnualDays.Should().Be(balanceBefore.PendingAnnualDays + 3);

        // HR sees it in the pending queue and receives a notification
        var queue = await hr.GetFromJsonAsync<PagedResult<LeaveRequestDto>>("/api/leave-requests/all?status=Pending&pageSize=100", Json);
        queue!.Items.Should().Contain(r => r.Id == created.Id);
        var hrNotifications = await hr.GetFromJsonAsync<List<NotificationDto>>("/api/notifications?unreadOnly=true", Json);
        hrNotifications.Should().Contain(n => n.Message.Contains("Sara Ahmed"));

        // (4) an employee cannot approve
        var forbidden = await sara.PostAsJsonAsync($"/api/leave-requests/{created.Id}/approve", new { comment = "self-approval" });
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // (5) HR approves
        var approveResponse = await hr.PostAsJsonAsync($"/api/leave-requests/{created.Id}/approve", new { comment = "Enjoy!" });
        approveResponse.StatusCode.Should().Be(HttpStatusCode.OK, await approveResponse.Content.ReadAsStringAsync());
        var approved = (await approveResponse.Content.ReadFromJsonAsync<LeaveRequestDto>(Json))!;
        approved.Status.Should().Be(LeaveStatus.Approved);
        approved.ReviewerComment.Should().Be("Enjoy!");
        approved.ReviewedBy.Should().Be("Nour El-Sayed");
        approved.ReviewedAt.Should().NotBeNull();

        var balanceAfter = await BalanceAsync(sara);
        balanceAfter.AnnualLeaveBalance.Should().Be(balanceBefore.AnnualLeaveBalance - 3);
        balanceAfter.PendingAnnualDays.Should().Be(balanceBefore.PendingAnnualDays);

        var audit = await sara.GetFromJsonAsync<List<LeaveAuditDto>>($"/api/leave-requests/{created.Id}/audit", Json);
        audit!.Select(a => a.Action).Should().ContainInOrder(LeaveAuditAction.Created, LeaveAuditAction.Approved);
        audit.Should().HaveCount(2);
        audit.Last().OldStatus.Should().Be(LeaveStatus.Pending);
        audit.Last().NewStatus.Should().Be(LeaveStatus.Approved);
        audit.Last().PerformedBy.Should().Be("Nour El-Sayed");
        audit.Last().Details.Should().Contain("balanceBefore");

        var notifications = await sara.GetFromJsonAsync<List<NotificationDto>>("/api/notifications?unreadOnly=true", Json);
        notifications.Should().Contain(n => n.Title.Contains("approved") && n.Message.Contains("Enjoy!"));

        // (6) approving again → 409, balance unchanged
        var again = await hr.PostAsJsonAsync($"/api/leave-requests/{created.Id}/approve", new { comment = "twice" });
        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ProblemOf(again)).Detail.Should().Contain("already Approved");
        (await BalanceAsync(sara)).AnnualLeaveBalance.Should().Be(balanceBefore.AnnualLeaveBalance - 3);

        // (7) an overlapping request (Mon–Wed of the same week) → 409
        var overlap = await sara.PostAsJsonAsync("/api/leave-requests", Request(LeaveType.Annual, sunday.AddDays(1), sunday.AddDays(3)));
        overlap.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ProblemOf(overlap)).Detail.Should().Contain("overlaps");

        // (8) another employee cannot see Sara's request (404, not 403, so existence is not leaked)
        var omar = await CreateAuthenticatedClientAsync(Omar, EmployeePassword);
        (await omar.GetAsync($"/api/leave-requests/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await omar.GetAsync($"/api/leave-requests/{created.Id}/audit")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await omar.PostAsync($"/api/leave-requests/{created.Id}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // HR can read it by id
        (await hr.GetAsync($"/api/leave-requests/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---------- Scenario 9: reject ----------

    [Fact]
    public async Task Reject_keeps_balance_unchanged_and_stores_comment()
    {
        var omar = await CreateAuthenticatedClientAsync(Omar, EmployeePassword);
        var hr = await CreateAuthenticatedClientAsync(HrManager, ManagerPassword);
        var sunday = Week();
        var before = await BalanceAsync(omar);

        var created = await CreateRequestAsync(omar, LeaveType.Annual, sunday, sunday.AddDays(1));

        var rejectResponse = await hr.PostAsJsonAsync($"/api/leave-requests/{created.Id}/reject", new { comment = "Quarter-end close" });
        rejectResponse.StatusCode.Should().Be(HttpStatusCode.OK, await rejectResponse.Content.ReadAsStringAsync());
        var rejected = (await rejectResponse.Content.ReadFromJsonAsync<LeaveRequestDto>(Json))!;
        rejected.Status.Should().Be(LeaveStatus.Rejected);
        rejected.ReviewerComment.Should().Be("Quarter-end close");

        var after = await BalanceAsync(omar);
        after.AnnualLeaveBalance.Should().Be(before.AnnualLeaveBalance);
        after.PendingAnnualDays.Should().Be(before.PendingAnnualDays);

        var audit = await omar.GetFromJsonAsync<List<LeaveAuditDto>>($"/api/leave-requests/{created.Id}/audit", Json);
        audit!.Select(a => a.Action).Should().Equal(LeaveAuditAction.Created, LeaveAuditAction.Rejected);

        var notifications = await omar.GetFromJsonAsync<List<NotificationDto>>("/api/notifications", Json);
        notifications.Should().Contain(n => n.Title.Contains("rejected") && n.Message.Contains("Quarter-end close"));

        // A rejected request no longer blocks the same dates.
        var retry = await omar.PostAsJsonAsync("/api/leave-requests", Request(LeaveType.Annual, sunday, sunday.AddDays(1)));
        retry.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    // ---------- Cancel + pending-balance reservation ----------

    [Fact]
    public async Task Pending_days_reserve_balance_and_cancel_releases_them()
    {
        var lina = await CreateAuthenticatedClientAsync(Lina, EmployeePassword);
        await CancelAllPendingAsync(lina);
        var week = Week();

        // Lina has 2 days: 1 day pending leaves 1 available, so a second 2-day request must fail with the pending rule.
        var first = await CreateRequestAsync(lina, LeaveType.Annual, week, week);
        var second = await lina.PostAsJsonAsync("/api/leave-requests", Request(LeaveType.Annual, week.AddDays(2), week.AddDays(3)));
        second.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ProblemOf(second)).Detail.Should().Contain("pending");

        // Cancel the pending one → it stops counting
        var cancel = await lina.PostAsync($"/api/leave-requests/{first.Id}/cancel", null);
        cancel.StatusCode.Should().Be(HttpStatusCode.OK);
        (await cancel.Content.ReadFromJsonAsync<LeaveRequestDto>(Json))!.Status.Should().Be(LeaveStatus.Cancelled);

        (await lina.PostAsync($"/api/leave-requests/{first.Id}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var retry = await lina.PostAsJsonAsync("/api/leave-requests", Request(LeaveType.Annual, week.AddDays(2), week.AddDays(3)));
        retry.StatusCode.Should().Be(HttpStatusCode.Created, await retry.Content.ReadAsStringAsync());

        // Unpaid leave needs no balance.
        var unpaidWeek = Week();
        var unpaid = await CreateRequestAsync(lina, LeaveType.Unpaid, unpaidWeek, unpaidWeek.AddDays(4));
        unpaid.DaysRequested.Should().Be(5);

        var audit = await lina.GetFromJsonAsync<List<LeaveAuditDto>>($"/api/leave-requests/{first.Id}/audit", Json);
        audit!.Select(a => a.Action).Should().Equal(LeaveAuditAction.Created, LeaveAuditAction.Cancelled);
    }

    [Fact]
    public async Task Employee_cannot_list_all_requests_or_reject()
    {
        var sara = await CreateAuthenticatedClientAsync(Sara, EmployeePassword);

        (await sara.GetAsync("/api/leave-requests/all")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await sara.PostAsJsonAsync($"/api/leave-requests/{Guid.NewGuid()}/reject", new { comment = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await sara.GetAsync($"/api/leave-requests/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private record ProblemBody(string Type, string Title, int Status, string Detail, string TraceId);
}
