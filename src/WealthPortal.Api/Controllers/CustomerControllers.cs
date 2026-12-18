using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using WealthPortal.Api.Configuration;
using WealthPortal.Application.Applications;
using WealthPortal.Application.Common;
using WealthPortal.Application.Documents;
using WealthPortal.Application.Products;
using WealthPortal.Application.Profiles;
using WealthPortal.Application.Support;
using WealthPortal.Domain.Documents;

namespace WealthPortal.Api.Controllers;

// Controllers stay thin: bind input, call one service method, choose a status code.

[ApiController, Route("api/v1/profile"), Authorize(Policies.Customer)]
public sealed class ProfileController(ProfileService profiles) : ControllerBase
{
    /// <summary>204 when the customer has not completed a profile yet.</summary>
    [HttpGet]
    public async Task<ActionResult<ProfileDto>> Get(CancellationToken ct) =>
        await profiles.GetAsync(ct) is { } profile ? profile : NoContent();

    [HttpPut]
    public Task<ProfileDto> Save(SaveProfileRequest request, CancellationToken ct) => profiles.SaveAsync(request, ct);
}

[ApiController, Route("api/v1/products"), AllowAnonymous]
public sealed class ProductsController(ProductService products) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<ProductDto>> List(CancellationToken ct) => products.ListAsync(includeInactive: false, ct);

    [HttpGet("{id:guid}")]
    public Task<ProductDto> Get(Guid id, CancellationToken ct) => products.GetAsync(id, ct);
}

[ApiController, Route("api/v1/documents"), Authorize(Policies.Customer)]
public sealed class DocumentsController(DocumentService documents) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<DocumentDto>> List(CancellationToken ct) => documents.ListMineAsync(ct);

    [HttpPost, EnableRateLimiting(RateLimits.Upload), RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<DocumentDto>> Upload([FromForm, BindRequired] DocumentType type, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return StatusCode(StatusCodes.Status201Created, await documents.UploadAsync(type, file.FileName, stream, ct));
    }

    [HttpGet("{id:guid}/content")]
    public async Task<FileStreamResult> Download(Guid id, CancellationToken ct)
    {
        var content = await documents.OpenAsync(id, asOfficer: false, ct);
        return File(content.Content, content.ContentType, content.FileName); // a file name forces "attachment"
    }
}

[ApiController, Route("api/v1/applications"), Authorize(Policies.Customer)]
public sealed class ApplicationsController(ApplicationService applications) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<ApplicationListItem>> List(int page = 1, int pageSize = 20, CancellationToken ct = default) =>
        applications.ListAsync(page, pageSize, ct);

    [HttpGet("{id:guid}")]
    public Task<ApplicationDetail> Get(Guid id, CancellationToken ct) => applications.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<ApplicationDetail>> Create(CreateApplicationRequest request, CancellationToken ct)
    {
        var created = await applications.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    public Task<ApplicationDetail> Update(Guid id, UpdateApplicationRequest request, CancellationToken ct) =>
        applications.UpdateAsync(id, request, ct);

    [HttpPost("{id:guid}/submit")]
    public Task<ApplicationDetail> Submit(Guid id, CancellationToken ct) => applications.SubmitAsync(id, ct);

    [HttpPost("{id:guid}/withdraw")]
    public Task<ApplicationDetail> Withdraw(Guid id, CancellationToken ct) => applications.WithdrawAsync(id, ct);
}

[ApiController, Route("api/v1/tickets"), Authorize(Policies.Customer)]
public sealed class TicketsController(TicketService tickets) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<TicketListItem>> List(int page = 1, int pageSize = 20, CancellationToken ct = default) =>
        tickets.ListAsync(page, pageSize, ct);

    [HttpGet("{id:guid}")]
    public Task<TicketDetail> Get(Guid id, CancellationToken ct) => tickets.GetAsync(id, ct);

    [HttpPost, EnableRateLimiting(RateLimits.Ticket)]
    public async Task<ActionResult<TicketDetail>> Create(CreateTicketRequest request, CancellationToken ct)
    {
        var created = await tickets.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPost("{id:guid}/messages"), EnableRateLimiting(RateLimits.Ticket)]
    public Task<TicketDetail> Reply(Guid id, TicketReplyRequest request, CancellationToken ct) =>
        tickets.ReplyAsync(id, request, ct);

    [HttpPost("{id:guid}/close")]
    public Task<TicketDetail> Close(Guid id, CancellationToken ct) => tickets.CloseAsync(id, ct);
}
