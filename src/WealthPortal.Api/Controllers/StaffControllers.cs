using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WealthPortal.Api.Configuration;
using WealthPortal.Application.Administration;
using WealthPortal.Application.Applications;
using WealthPortal.Application.Assistant;
using WealthPortal.Application.Common;
using WealthPortal.Application.Documents;
using WealthPortal.Application.Identity;
using WealthPortal.Application.Products;
using WealthPortal.Application.Support;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Support;

namespace WealthPortal.Api.Controllers;

public sealed record RejectDocumentRequest([Required, StringLength(500, MinimumLength = 5)] string Reason);

public sealed record SetActiveRequest(bool Active);

[ApiController, Route("api/v1/review"), Authorize(Policies.Officer)]
public sealed class ReviewController(ReviewService review, DocumentService documents) : ControllerBase
{
    [HttpGet("summary")]
    public Task<ReviewSummary> Summary(CancellationToken ct) => review.SummaryAsync(ct);

    [HttpGet("applications")]
    public Task<PagedResult<ReviewListItem>> List(
        ApplicationStatus? status, bool mine = false, string? search = null,
        int page = 1, int pageSize = 20, CancellationToken ct = default) =>
        review.ListAsync(status, mine, search, page, pageSize, ct);

    [HttpGet("applications/{id:guid}")]
    public Task<ReviewDetail> Get(Guid id, CancellationToken ct) => review.GetAsync(id, ct);

    [HttpPost("applications/{id:guid}/assign")]
    public Task<ReviewDetail> Assign(Guid id, CancellationToken ct) => review.AssignToMeAsync(id, ct);

    [HttpPost("applications/{id:guid}/request-info")]
    public Task<ReviewDetail> RequestInfo(Guid id, ReasonRequest request, CancellationToken ct) =>
        review.RequestInfoAsync(id, request, ct);

    [HttpPost("applications/{id:guid}/approve")]
    public Task<ReviewDetail> Approve(Guid id, ApproveRequest request, CancellationToken ct) =>
        review.ApproveAsync(id, request, ct);

    [HttpPost("applications/{id:guid}/reject")]
    public Task<ReviewDetail> Reject(Guid id, ReasonRequest request, CancellationToken ct) =>
        review.RejectAsync(id, request, ct);

    [HttpGet("documents/{id:guid}/content")]
    public async Task<FileStreamResult> Download(Guid id, CancellationToken ct)
    {
        var content = await documents.OpenAsync(id, asOfficer: true, ct);
        return File(content.Content, content.ContentType, content.FileName);
    }

    [HttpPost("documents/{id:guid}/verify")]
    public Task<DocumentDto> VerifyDocument(Guid id, CancellationToken ct) => documents.VerifyAsync(id, ct);

    [HttpPost("documents/{id:guid}/reject")]
    public Task<DocumentDto> RejectDocument(Guid id, RejectDocumentRequest request, CancellationToken ct) =>
        documents.RejectAsync(id, request.Reason, ct);
}

[ApiController, Route("api/v1/support"), Authorize(Policies.Agent)]
public sealed class SupportController(SupportDeskService desk, AssistantService assistant) : ControllerBase
{
    [HttpGet("summary")]
    public Task<SupportSummary> Summary(CancellationToken ct) => desk.SummaryAsync(ct);

    [HttpGet("tickets")]
    public Task<PagedResult<AgentTicketListItem>> List(
        TicketStatus? status, Sentiment? sentiment, bool mine = false, string? search = null,
        int page = 1, int pageSize = 20, CancellationToken ct = default) =>
        desk.ListAsync(status, sentiment, mine, search, page, pageSize, ct);

    [HttpGet("tickets/{id:guid}")]
    public Task<AgentTicketDetail> Get(Guid id, CancellationToken ct) => desk.GetAsync(id, ct);

    [HttpPost("tickets/{id:guid}/assign")]
    public Task<AgentTicketDetail> Assign(Guid id, CancellationToken ct) => desk.AssignToMeAsync(id, ct);

    [HttpPost("tickets/{id:guid}/messages")]
    public Task<AgentTicketDetail> Reply(Guid id, AgentReplyRequest request, CancellationToken ct) =>
        desk.ReplyAsync(id, request, ct);

    [HttpPut("tickets/{id:guid}/priority")]
    public Task<AgentTicketDetail> SetPriority(Guid id, SetPriorityRequest request, CancellationToken ct) =>
        desk.SetPriorityAsync(id, request.Priority, ct);

    [HttpPost("tickets/{id:guid}/resolve")]
    public Task<AgentTicketDetail> Resolve(Guid id, ResolveTicketRequest request, CancellationToken ct) =>
        desk.ResolveAsync(id, request, ct);

    /// <summary>Runs (or returns the stored) AI analysis: summary, sentiment, suggested reply, next best actions.</summary>
    [HttpPost("tickets/{id:guid}/analysis"), EnableRateLimiting(RateLimits.Assistant)]
    public Task<TicketAnalysisDto> Analyze(Guid id, AnalyzeTicketRequest request, CancellationToken ct) =>
        assistant.AnalyzeAsync(id, request.Tone, request.Regenerate, ct);
}

[ApiController, Route("api/v1/admin"), Authorize(Policies.Admin)]
public sealed class AdminController(AdminService admin, IUserAdministration users, ProductService products) : ControllerBase
{
    [HttpGet("dashboard")]
    public Task<AdminDashboard> Dashboard(CancellationToken ct) => admin.DashboardAsync(ct);

    [HttpGet("audit")]
    public Task<PagedResult<AuditListItem>> Audit(
        string? action, string? entityId, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        admin.AuditAsync(action, entityId, page, pageSize, ct);

    [HttpGet("users")]
    public Task<PagedResult<UserListItem>> Users(
        string? role, string? search, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        users.ListAsync(role, search, page, pageSize, ct);

    [HttpPost("users")]
    public async Task<ActionResult<UserListItem>> CreateStaff(CreateStaffRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await users.CreateStaffAsync(request, ct));

    [HttpPut("users/{id:guid}/active")]
    public async Task<IActionResult> SetUserActive(Guid id, SetActiveRequest request, CancellationToken ct)
    {
        await users.SetActiveAsync(id, request.Active, ct);
        return NoContent();
    }

    [HttpGet("products")]
    public Task<IReadOnlyList<ProductDto>> Products(CancellationToken ct) => products.ListAsync(includeInactive: true, ct);

    [HttpPut("products/{id:guid}/active")]
    public async Task<IActionResult> SetProductActive(Guid id, SetActiveRequest request, CancellationToken ct)
    {
        await products.SetActiveAsync(id, request.Active, ct);
        return NoContent();
    }
}
