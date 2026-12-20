using APP.Attributes;
using APP.Helpers;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    /// <summary>
    /// Training & Development masters (Category, Type, Skills, Trainer, Location) - one shared screen driven by the master kind.
    /// Thin proxy: validation, uniqueness, dependency checks and tenant scoping live in the API (ITrainingMasterService).
    /// Each master has its own feature code, so the page actions are attribute-gated and the AJAX actions are checked per kind.
    /// </summary>
    [JwtAuthorize]
    public class TrainingMastersController : Controller
    {
        private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        private readonly APP.Excel.IExcelEngine _excel;

        public TrainingMastersController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel)
        { _api = api; _perm = perm; _excel = excel; }

        private sealed record Def(string Feature, string Title, string Subtitle, string Icon);
        private static readonly Dictionary<string, Def> Defs = new()
        {
            [TrainingMasterKinds.Categories] = new(AppFeatureConstants.TRAINING_CATEGORY, "Training Category",
                "Industrial trainee, apprentice, intern, safety training ... Category is separate from training type and legal classification.", "bi bi-tags"),
            [TrainingMasterKinds.Types] = new(AppFeatureConstants.TRAINING_TYPE, "Training Type",
                "How the training is delivered: classroom, on-the-job, workshop, e-learning ...", "bi bi-diagram-3"),
            [TrainingMasterKinds.Skills] = new(AppFeatureConstants.TRAINING_SKILL, "Training Skills Master",
                "Skills that programs develop and the skill matrix measures.", "bi bi-lightbulb"),
            [TrainingMasterKinds.Trainers] = new(AppFeatureConstants.TRAINING_TRAINER, "Trainer Master",
                "Internal trainers (from Employee Master) and external trainers.", "bi bi-person-video3"),
            [TrainingMasterKinds.Locations] = new(AppFeatureConstants.TRAINING_LOCATION, "Training Location",
                "Classrooms, labs, workshops and shop-floor areas used for training.", "bi bi-geo-alt")
        };

        private static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(api.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) || doc.RootElement.TryGetProperty("Message", out m))
                        return m.GetString() ?? ex.Message;
                }
                catch { }
            }
            return ex.Message;
        }

        private async Task<IActionResult> Page(string kind)
        {
            var d = Defs[kind];
            return View("Master", new TrainingMasterPageVm
            {
                Kind = kind, Title = d.Title, Subtitle = d.Subtitle, Icon = d.Icon,
                CanAdd = await _perm.CanAsync(d.Feature, Actions.Create),
                CanEdit = await _perm.CanAsync(d.Feature, Actions.Edit),
                CanDelete = await _perm.CanAsync(d.Feature, Actions.Delete),
                CanExport = await _perm.CanAsync(d.Feature, Actions.Export)
            });
        }

        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINING_CATEGORY, Actions.View)]
        public Task<IActionResult> Categories() => Page(TrainingMasterKinds.Categories);
        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINING_TYPE, Actions.View)]
        public Task<IActionResult> Types() => Page(TrainingMasterKinds.Types);
        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINING_SKILL, Actions.View)]
        public Task<IActionResult> Skills() => Page(TrainingMasterKinds.Skills);
        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINING_TRAINER, Actions.View)]
        public Task<IActionResult> Trainers() => Page(TrainingMasterKinds.Trainers);
        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINING_LOCATION, Actions.View)]
        public Task<IActionResult> Locations() => Page(TrainingMasterKinds.Locations);

        // ---------------------------------------------------------------- AJAX (permission checked per master)

        private async Task<bool> Allowed(string kind, string action) =>
            Defs.TryGetValue(kind ?? "", out var d) && await _perm.CanAsync(d.Feature, action);

        [HttpGet]
        public async Task<IActionResult> Data(string kind, string? search, string? status, int page = 1, int pageSize = 25)
        {
            if (!await Allowed(kind, Actions.View)) return StatusCode(403, new { message = "You do not have permission to view this master." });
            try
            {
                var r = await _api.GetAsync<JObject>($"training/masters/{kind}?search={Uri.EscapeDataString(search ?? "")}&status={Uri.EscapeDataString(status ?? "")}&page={page}&pageSize={pageSize}");
                return Content((r ?? new JObject()).ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { message = ApiMessage(ex) }); }
        }

        [HttpGet]
        public async Task<IActionResult> Item(string kind, string id)
        {
            if (!await Allowed(kind, Actions.View)) return StatusCode(403, new { message = "You do not have permission to view this master." });
            try
            {
                var r = await _api.GetAsync<JObject>($"training/masters/{kind}/{Uri.EscapeDataString(id)}");
                return Content((r ?? new JObject()).ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { message = ApiMessage(ex) }); }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(string kind, [FromBody] TrainingMasterDto dto)
        {
            if (dto == null) return BadRequest(new { message = "Nothing to save." });
            if (!await Allowed(kind, string.IsNullOrEmpty(dto.Id) ? Actions.Create : Actions.Edit))
                return StatusCode(403, new { message = "You do not have permission to perform this action." });
            try
            {
                var r = await _api.PostAsync<JObject>($"training/masters/{kind}", dto);
                return Content((r ?? new JObject()).ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { message = ApiMessage(ex) }); }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string kind, string id)
        {
            if (!await Allowed(kind, Actions.Delete)) return StatusCode(403, new { message = "You do not have permission to delete." });
            try
            {
                await _api.PostAsync<JObject>($"training/masters/{kind}/{Uri.EscapeDataString(id)}/delete", new { });
                return Ok(new { message = "Deleted." });
            }
            catch (Exception ex) { return BadRequest(new { message = ApiMessage(ex) }); }
        }

        // ---------------------------------------------------------------- Excel

        [HttpGet]
        public async Task<IActionResult> Export(string kind, string? search, string? status)
        {
            if (!await Allowed(kind, Actions.Export)) return Forbid();
            var all = new List<TrainingMasterDto>();
            for (int page = 1; page <= 100; page++)
            {
                var r = await _api.GetAsync<TrainingPagedResult<TrainingMasterDto>>(
                    $"training/masters/{kind}?search={Uri.EscapeDataString(search ?? "")}&status={Uri.EscapeDataString(status ?? "")}&page={page}&pageSize=200");
                if (r == null || r.Items.Count == 0) break;
                all.AddRange(r.Items);
                if (all.Count >= r.TotalCount) break;
            }
            var d = Defs[kind];
            var cols = new List<APP.Excel.ExcelColumn<TrainingMasterDto>>
            {
                new("Code", x => x.Code, (x, v) => { }),
                new("Name", x => x.Name, (x, v) => { })
            };
            switch (kind)
            {
                case TrainingMasterKinds.Skills:
                    cols.Add(new("Skill Group", x => x.SkillGroup, (x, v) => { }));
                    cols.Add(new("Description", x => x.Description, (x, v) => { }));
                    break;
                case TrainingMasterKinds.Locations:
                    cols.Add(new("Location Type", x => x.LocationType, (x, v) => { }));
                    cols.Add(new("Branch", x => x.BranchName, (x, v) => { }));
                    cols.Add(new("Capacity", x => x.Capacity?.ToString(), (x, v) => { }));
                    cols.Add(new("Address", x => x.Address, (x, v) => { }));
                    break;
                case TrainingMasterKinds.Trainers:
                    cols.Add(new("Type", x => x.TrainerType, (x, v) => { }));
                    cols.Add(new("Employee", x => x.EmployeeName, (x, v) => { }));
                    cols.Add(new("Organization", x => x.Organization, (x, v) => { }));
                    cols.Add(new("Expertise", x => x.Expertise, (x, v) => { }));
                    cols.Add(new("Email", x => x.Email, (x, v) => { }));
                    cols.Add(new("Phone", x => x.Phone, (x, v) => { }));
                    break;
                default:
                    cols.Add(new("Description", x => x.Description, (x, v) => { }));
                    cols.Add(new("Sort Order", x => x.SortOrder.ToString(), (x, v) => { }));
                    break;
            }
            cols.Add(new("Status", x => x.IsActive ? "Active" : "Inactive", (x, v) => { }));
            return File(_excel.Export(all, cols, d.Title), Xlsx, d.Title.Replace(' ', '-') + ".xlsx");
        }
    }
}
