using Application.DTOs.Employee;
using Application.Interfaces.EmployeeInterface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    #region Designation API

    [ApiController]
    [Route("api/designation")]
    [Authorize]
    public class DesignationController : ControllerBase
    {
        private readonly IDesignationService _service;

        public DesignationController(IDesignationService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var data = await _service.GetAllAsync();
            return Ok(data);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(string id)
        {
            var data = await _service.GetByIdAsync(id);

            if (data == null)
                return NotFound();

            return Ok(data);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] DesignationDto dto)
        {
            var id = await _service.CreateAsync(dto);

            return Ok(new
            {
                Message = "Designation Created Successfully",
                Id = id
            });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(string id, [FromBody] DesignationDto dto)
        {
            var result = await _service.UpdateAsync(id, dto);

            // UpdateAsync returns the id on success, otherwise a message
            // ("Designation Not Found" or the exception text). Previously
            // every outcome was reported as "Updated Successfully".
            if (result == "Designation Not Found")
                return NotFound(new { Message = result });

            if (result != id)
                return BadRequest(new { Message = "Unable to update designation.", Error = result });

            return Ok(new
            {
                Message = "Designation Updated Successfully",
                Id = result
            });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(string id)
        {
            var result = await _service.DeleteAsync(id);

            if (!result)
                return NotFound();

            return Ok(new
            {
                Message = "Designation Deleted Successfully"
            });
        }
    }

    #endregion
}
