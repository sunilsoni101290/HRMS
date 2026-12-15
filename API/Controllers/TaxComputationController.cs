using Application.Interfaces.Taxation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    // HR/Payroll surface over the Income Tax / TDS calculation engine -
    // see Domain/Entities/EmployeeTaxComputation.cs / TaxComputationService.
    // TenantId/ActingUserId are resolved from JWT claims exactly like
    // ProbationConfirmationController.
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class TaxComputationController : ControllerBase
    {
        private readonly ITaxComputationService _taxComputationService;

        public TaxComputationController(ITaxComputationService taxComputationService)
        {
            _taxComputationService = taxComputationService;
        }


        // GET api/taxcomputation/monthly-tds?employeeId=&year=&month= - TDS to deduct that month (computes it first if needed).
        // Tenant comes from the JWT, so CTC Builder can call it without passing tenant/user ids.
        [HttpGet("monthly-tds")]
        public async Task<IActionResult> MonthlyTds([FromQuery] string employeeId, [FromQuery] int? year, [FromQuery] int? month)
        {
            var tenantId = User.FindFirst("TenantId")?.Value;
            if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(employeeId)) return BadRequest(new { Message = "employeeId is required." });
            var period = year is > 0 && month is >= 1 and <= 12 ? new DateTime(year.Value, month.Value, 1) : DateTime.Today;
            return Ok(new { MonthlyTds = await _taxComputationService.GetMonthlyTdsAsync(employeeId, period, tenantId) });
        }

        // POST api/taxcomputation/compute-all?financialYearId=&departmentId=
        [HttpPost("compute-all")]
        public async Task<IActionResult> ComputeAll([FromQuery] string financialYearId, [FromQuery] string? departmentId, string tenantId, string actingUserId)
        {
            try { return Ok(await _taxComputationService.ComputeAllAsync(tenantId, financialYearId, departmentId, actingUserId)); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
            catch (Exception ex) { return BadRequest(new { Message = ex.Message }); }
        }

        // POST api/taxcomputation/compute?employeeId=&financialYearId= - runs/re-runs the calculation.
        [HttpPost("compute")]
        public async Task<IActionResult> Compute([FromQuery] string employeeId, [FromQuery] string financialYearId, string tenantId, string actingUserId)
        {
            try
            {
                var result = await _taxComputationService.ComputeAsync(employeeId, financialYearId, tenantId, actingUserId);
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new { Message = ex.Message });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        // DELETE api/taxcomputation?employeeId=&financialYearId=
        [HttpDelete]
        public async Task<IActionResult> Delete([FromQuery] string employeeId, [FromQuery] string financialYearId, string tenantId, string actingUserId)
        {
            try { return Ok(new { Deleted = await _taxComputationService.DeleteAsync(employeeId, financialYearId, tenantId, actingUserId) }); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
            catch (Exception ex) { return BadRequest(new { Message = ex.Message }); }
        }

        // DELETE api/taxcomputation/all?financialYearId=&departmentId=
        [HttpDelete("all")]
        public async Task<IActionResult> DeleteAll([FromQuery] string financialYearId, [FromQuery] string? departmentId, string tenantId, string actingUserId)
        {
            try { return Ok(new { Deleted = await _taxComputationService.DeleteAllAsync(financialYearId, departmentId, tenantId, actingUserId) }); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
            catch (Exception ex) { return BadRequest(new { Message = ex.Message }); }
        }

        // GET api/taxcomputation?employeeId=&financialYearId=
        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] string employeeId, [FromQuery] string financialYearId, string tenantId, string actingUserId)
        {
            try
            {
                var result = await _taxComputationService.GetAsync(employeeId, financialYearId, tenantId, actingUserId);
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new { Message = ex.Message });
            }
        }

        // GET api/taxcomputation/all?financialYearId=&departmentId=&search=
        [HttpGet("all")]
        public async Task<IActionResult> GetAll([FromQuery] string financialYearId, [FromQuery] string? departmentId, 
            [FromQuery] string? search, string tenantId, string actingUserId)
        {
            try
            {
                var result = await _taxComputationService.GetAllAsync(tenantId, financialYearId, departmentId, search, actingUserId);
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new { Message = ex.Message });
            }
        }
    }
}
