using API.Filters;
using Application.DTOs.Help;
using Application.Interfaces.Help;
using Application.Interfaces.Permissions;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Help Center. Reading endpoints return PUBLISHED content only. Which target audiences a reader sees is decided here from permissions
    /// (users with HELP_MANAGE see every audience, everyone else sees All/Employee/Manager) - the client cannot choose.
    /// Authoring/lifecycle endpoints are guarded by HELP_MANAGE actions: Create/Edit author, Approve publishes.
    /// </summary>
    [ApiController]
    [Route("api/help")]
    [Authorize]
    public class HelpController : ControllerBase
    {
        private const string Read = AppFeatureConstants.HELP_CENTER;
        private const string Manage = AppFeatureConstants.HELP_MANAGE;
        private static readonly string[] EssAudiences = { "Employee", "Manager" };

        private readonly IHelpService _help;
        private readonly IPermissionService _permissions;
        public HelpController(IHelpService help, IPermissionService permissions) { _help = help; _permissions = permissions; }
        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? TenantId => User.FindFirst("TenantId")?.Value;

        private async Task<IReadOnlyCollection<string>?> AudiencesAsync() =>
            await _permissions.HasPermissionAsync(UserId, Manage, Actions.View) ? null : EssAudiences;

        // ---------------- reading ----------------
        [HttpGet("home"), PermissionAuthorize(Read, Actions.View)]
        public async Task<IActionResult> Home() => Ok(await _help.GetHomeAsync(TenantId, await AudiencesAsync()));

        [HttpGet("categories"), PermissionAuthorize(Read, Actions.View)]
        public async Task<IActionResult> Categories() => Ok(await _help.GetCategoriesAsync(TenantId, false));

        [HttpGet("articles"), PermissionAuthorize(Read, Actions.View)]
        public async Task<IActionResult> Articles([FromQuery] string? categoryId, [FromQuery] string? moduleKey, [FromQuery] string? type, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
            => Ok(await _help.ListPublishedAsync(TenantId, categoryId, moduleKey, type, await AudiencesAsync(), page, pageSize));

        [HttpGet("article/{slugOrId}"), PermissionAuthorize(Read, Actions.View)]
        public async Task<IActionResult> Article(string slugOrId)
        {
            var a = await _help.GetPublishedAsync(TenantId, slugOrId, await AudiencesAsync());
            return a == null ? NotFound() : Ok(a);
        }

        [HttpGet("search"), PermissionAuthorize(Read, Actions.View)]
        public async Task<IActionResult> Search([FromQuery] string q, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
            => Ok(await _help.SearchAsync(TenantId, UserId, q, await AudiencesAsync(), page, pageSize));

        /// <summary>Context-sensitive help: route is "Controller/Action". Found=false means "show the general Help Center".</summary>
        [HttpGet("context"), PermissionAuthorize(Read, Actions.View)]
        public async Task<IActionResult> Context([FromQuery] string route) => Ok(await _help.GetContextAsync(TenantId, route, await AudiencesAsync()));

        [HttpPost("feedback"), PermissionAuthorize(Read, Actions.View)]
        public async Task<IActionResult> Feedback([FromBody] HelpFeedbackRequest r)
        {
            var res = await _help.SubmitFeedbackAsync(TenantId, UserId, r);
            return res.Success ? Ok(res) : BadRequest(res);
        }

        // ---------------- authoring & lifecycle ----------------
        [HttpGet("manage/articles"), PermissionAuthorize(Manage, Actions.View)]
        public async Task<IActionResult> ManageList([FromQuery] string? status, [FromQuery] string? moduleKey, [FromQuery] bool needsReview = false, [FromQuery] string? q = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 25)
            => Ok(await _help.ListForManagementAsync(TenantId, status, moduleKey, needsReview, q, page, pageSize));

        [HttpGet("manage/article/{id}"), PermissionAuthorize(Manage, Actions.View)]
        public async Task<IActionResult> ManageGet(string id)
        {
            var a = await _help.GetForEditAsync(TenantId, id);
            return a == null ? NotFound() : Ok(a);
        }

        [HttpGet("manage/categories"), PermissionAuthorize(Manage, Actions.View)]
        public async Task<IActionResult> ManageCategories() => Ok(await _help.GetCategoriesAsync(TenantId, true));

        [HttpPost("manage/categories"), PermissionAuthorize(Manage, Actions.Edit)]
        public async Task<IActionResult> SaveCategory([FromBody] HelpCategoryDto dto)
        {
            var res = await _help.SaveCategoryAsync(TenantId, UserId, dto);
            return res.Success ? Ok(res) : BadRequest(res);
        }

        /// <summary>Create (no Id) needs Create; changing an existing article needs Edit.</summary>
        [HttpPost("manage/article"), PermissionAuthorize(Manage, Actions.View)]
        public async Task<IActionResult> SaveDraft([FromBody] HelpArticleEdit dto)
        {
            var needed = string.IsNullOrWhiteSpace(dto.Id) ? Actions.Create : Actions.Edit;
            if (!await _permissions.HasPermissionAsync(UserId, Manage, needed)) return Forbid();
            var res = await _help.SaveDraftAsync(TenantId, UserId, dto);
            return res.Success ? Ok(res) : BadRequest(res);
        }

        [HttpPost("manage/article/{id}/submit"), PermissionAuthorize(Manage, Actions.Edit)]
        public async Task<IActionResult> Submit(string id) => Result(await _help.SubmitForReviewAsync(TenantId, UserId, id));

        [HttpPost("manage/article/{id}/reject"), PermissionAuthorize(Manage, Actions.Approve)]
        public async Task<IActionResult> Reject(string id, [FromBody] HelpReviewRequest? r) => Result(await _help.RejectAsync(TenantId, UserId, id, r?.Note));

        [HttpPost("manage/article/{id}/approve"), PermissionAuthorize(Manage, Actions.Approve)]
        public async Task<IActionResult> Approve(string id, [FromBody] HelpReviewRequest? r) => Result(await _help.ApproveAsync(TenantId, UserId, id, r?.Note));

        [HttpPost("manage/article/{id}/publish"), PermissionAuthorize(Manage, Actions.Approve)]
        public async Task<IActionResult> Publish(string id) => Result(await _help.PublishAsync(TenantId, UserId, id));

        [HttpPost("manage/article/{id}/archive"), PermissionAuthorize(Manage, Actions.Approve)]
        public async Task<IActionResult> Archive(string id) => Result(await _help.ArchiveAsync(TenantId, UserId, id));

        [HttpPost("manage/article/{id}/restore"), PermissionAuthorize(Manage, Actions.Approve)]
        public async Task<IActionResult> Restore(string id) => Result(await _help.RestoreAsync(TenantId, UserId, id));

        [HttpPost("manage/article/{id}/rollback"), PermissionAuthorize(Manage, Actions.Approve)]
        public async Task<IActionResult> Rollback(string id, [FromBody] HelpRollbackRequest r) => Result(await _help.RollbackAsync(TenantId, UserId, id, r.VersionNumber));

        [HttpGet("manage/article/{id}/versions"), PermissionAuthorize(Manage, Actions.View)]
        public async Task<IActionResult> Versions(string id) => Ok(await _help.GetVersionsAsync(TenantId, id));

        [HttpGet("manage/article/{id}/version/{number:int}"), PermissionAuthorize(Manage, Actions.View)]
        public async Task<IActionResult> Version(string id, int number)
        {
            var v = await _help.GetVersionAsync(TenantId, id, number);
            return v == null ? NotFound() : Ok(v);
        }

        // ---------------- version-aware documentation ----------------
        [HttpPost("manage/article/{id}/review"), PermissionAuthorize(Manage, Actions.Edit)]
        public async Task<IActionResult> Review(string id, [FromBody] HelpReviewRequest? r) => Result(await _help.MarkReviewedAsync(TenantId, UserId, id, r ?? new HelpReviewRequest()));

        [HttpGet("manage/module-status"), PermissionAuthorize(Manage, Actions.View)]
        public async Task<IActionResult> ModuleStatus() => Ok(await _help.GetModuleStatusAsync(TenantId));

        [HttpGet("manage/module-changes"), PermissionAuthorize(Manage, Actions.View)]
        public async Task<IActionResult> ModuleChanges([FromQuery] string? moduleKey, [FromQuery] int take = 100) => Ok(await _help.GetModuleChangesAsync(TenantId, moduleKey, take));

        [HttpPost("manage/module-changes"), PermissionAuthorize(Manage, Actions.Edit)]
        public async Task<IActionResult> RegisterModuleChange([FromBody] HelpModuleChangeRequest r)
        {
            try { return Ok(await _help.RegisterModuleChangeAsync(TenantId, UserId, r)); }
            catch (ArgumentException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        private IActionResult Result(HelpActionResult r) => r.Success ? Ok(r) : BadRequest(r);
    }
}
