using Application.DTOs.Overtime;
using Application.Interfaces.Overtime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class OvertimeRequestController : ControllerBase
    {
        private readonly IOvertimeRequestService _service;
        public OvertimeRequestController(IOvertimeRequestService service) { _service = service; }

        private string? TenantId => User.FindFirst("TenantId")?.Value;
        private string? ActingUserId => User.FindFirst("UserId")?.Value;

        private async Task<IActionResult> Run<T>(Func<Task<T>> action, bool notFoundOnError = false)
        {
            try { return Ok(await action()); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
            catch (Exception ex) { return notFoundOnError ? NotFound(new { Message = ex.Message }) : BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost]
        public Task<IActionResult> Create([FromBody] CreateOvertimeRequestDto dto)
            => ModelState.IsValid ? Run(() => _service.CreateAsync(dto, TenantId!, ActingUserId!))
                                  : Task.FromResult<IActionResult>(BadRequest(ModelState));

        [HttpGet]
        public Task<IActionResult> GetAll([FromQuery] OvertimeRequestFilterDto filter)
            => Run(() => _service.GetAllAsync(TenantId!, ActingUserId!, filter));

        [HttpGet("my")]
        public Task<IActionResult> GetMy([FromQuery] OvertimeRequestFilterDto filter)
            => Run(() => _service.GetMyRequestsAsync(ActingUserId!, TenantId!, filter));

        [HttpGet("pending-for-approver")]
        public Task<IActionResult> GetPending() => Run(() => _service.GetPendingForApproverAsync(ActingUserId!, TenantId!));

        [HttpGet("context")]
        public Task<IActionResult> Context([FromQuery] string employeeId, [FromQuery] DateTime date)
            => Run(() => _service.GetContextAsync(employeeId, date, TenantId!, ActingUserId!));

        [HttpGet("{id}")]
        public Task<IActionResult> GetById(string id) => Run(() => _service.GetByIdAsync(id, TenantId!, ActingUserId!), true);

        [HttpPut("{id}/approve")]
        public Task<IActionResult> Approve(string id, [FromBody] OvertimeApproveDto? dto)
            => Run(() => _service.ApproveAsync(id, dto ?? new OvertimeApproveDto(), ActingUserId!, TenantId!));

        [HttpPut("{id}/reject")]
        public Task<IActionResult> Reject(string id, [FromBody] OvertimeRejectDto dto)
            => Run(() => _service.RejectAsync(id, dto?.Reason, ActingUserId!, TenantId!));

        [HttpPut("{id}/cancel")]
        public Task<IActionResult> Cancel(string id) => Run(() => _service.CancelAsync(id, ActingUserId!, TenantId!));

        [HttpPut("{id}/additional-approval")]
        public Task<IActionResult> AdditionalApproval(string id, [FromBody] OvertimeAdditionalApprovalDto dto)
            => Run(() => _service.AdditionalApprovalAsync(id, dto, ActingUserId!, TenantId!));

        [HttpPut("{id}/verify")]
        public Task<IActionResult> Verify(string id) => Run(() => _service.VerifyAsync(id, ActingUserId!, TenantId!));

        [HttpPost("finalize-week")]
        public Task<IActionResult> FinalizeWeek([FromBody] OvertimeFinalizeDto dto)
            => Run(async () => new { Finalized = await _service.FinalizeWeekAsync(dto, ActingUserId!, TenantId!) });

        // ---- Payroll feed: verified + finalised + not yet included in a payroll.
        [HttpGet("payroll-entries")]
        public Task<IActionResult> PayrollEntries([FromQuery] DateTime fromDate, [FromQuery] DateTime toDate, [FromQuery] string? employeeId)
            => Run(async () =>
            {
                if (!await _service.IsHrOrAdminAsync(ActingUserId!)) throw new UnauthorizedAccessException("Only HR/Admin/Payroll can read the payroll OT feed.");
                return await _service.GetPayrollEntriesAsync(TenantId!, fromDate, toDate, employeeId);
            });

        [HttpPost("payroll-entries/mark-included")]
        public Task<IActionResult> MarkIncluded([FromBody] OvertimePayrollMarkDto dto)
            => Run(async () => new { Marked = await _service.MarkIncludedInPayrollAsync(dto, ActingUserId!, TenantId!) });
    }
}
