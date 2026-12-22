using Application.Interfaces.Ess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>ESS payroll &amp; finance - the signed-in employee's own data only. No employee-id parameter exists on purpose; the employee is resolved from the JWT user.</summary>
    [ApiController]
    [Route("api/ess/finance")]
    [Authorize]
    public class EssFinanceController : ControllerBase
    {
        private readonly IEssFinanceService _s;
        public EssFinanceController(IEssFinanceService s) { _s = s; }
        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;
        private bool Ok2 => !string.IsNullOrEmpty(UserId) && !string.IsNullOrEmpty(Tenant);

        [HttpGet("overview")]
        public async Task<IActionResult> Overview(CancellationToken ct) => Ok2 ? Ok(await _s.OverviewAsync(UserId!, Tenant!, ct)) : Unauthorized();

        [HttpGet("payslips")]
        public async Task<IActionResult> Payslips([FromQuery] int? year, CancellationToken ct) => Ok2 ? Ok(await _s.PayslipsAsync(UserId!, Tenant!, year ?? DateTime.Today.Year, ct)) : Unauthorized();

        [HttpGet("salary")]
        public async Task<IActionResult> Salary(CancellationToken ct) => Ok2 ? Ok(await _s.SalaryAsync(UserId!, Tenant!, ct)) : Unauthorized();

        [HttpGet("tax")]
        public async Task<IActionResult> Tax(CancellationToken ct) => Ok2 ? Ok(await _s.TaxAsync(UserId!, Tenant!, ct)) : Unauthorized();

        [HttpGet("loans")]
        public async Task<IActionResult> Loans(CancellationToken ct) => Ok2 ? Ok(await _s.LoansAsync(UserId!, Tenant!, ct)) : Unauthorized();
    }
}
