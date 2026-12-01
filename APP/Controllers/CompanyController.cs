using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using static APP.Helpers.EnumExtensions;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class CompanyController : Controller
    {
        private readonly IApiService _apiService;
        private string _tenantId;
        private string _userId;
        private readonly APP.Excel.IExcelEngine _excelEngine;

        public CompanyController(IApiService apiService, APP.Excel.IExcelEngine excelEngine)
        {
            _apiService = apiService;
            _excelEngine = excelEngine;
            _tenantId = SessionHelper.GetActiveTenantId;
            _userId = SessionHelper.GetActiveUserId;
        }

        // =====================================================
        // INDEX
        // =====================================================
        public async Task<IActionResult> Index()
        {
            var data = await _apiService.GetAsync<List<CompanyDto>>(
                "company"
            );

            return View(data ?? new List<CompanyDto>());
        }

        // =====================================================
        // CREATE - GET
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadDropdowns();

            return View(new CompanyDto());
        }

        // =====================================================
        // CREATE - POST
        // =====================================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CompanyDto dto)
        {
            try
            {
                dto.TenantId = _tenantId;
                dto.CreatedBy = _userId;

                if (!await ValidateAsync(dto, isEdit: false))
                    return await ReturnFormAsync(dto);

                var created = await _apiService.PostAsync<CompanyDto>("company", ToApiModel(dto));

                if (created == null || string.IsNullOrEmpty(created.Id))
                {
                    TempData["Error"] = "Company could not be saved. Please check the values and try again.";
                    return await ReturnFormAsync(dto);
                }

                TempData["Success"] = "Company created successfully.";
                return RedirectToAction(nameof(Details), new { id = created.Id });
            }
            catch (Exception ex)
            {
                TempData["Error"] = ApiMessage(ex);
                return await ReturnFormAsync(dto);
            }
        }

        // =====================================================
        // EDIT - GET
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrEmpty(id))
                return NotFound();

            var data = await _apiService.GetAsync<CompanyDto>($"company/{id}");

            if (data == null)
                return NotFound();

            await LoadDropdowns(data.CountryId, data.StateId);

            return View("Create", data);
        }

        // =====================================================
        // EDIT - POST
        // =====================================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(CompanyDto dto)
        {
            if (dto == null || string.IsNullOrEmpty(dto.Id))
                return RedirectToAction(nameof(Index));

            try
            {
                dto.TenantId = _tenantId;
                dto.ModifiedOn = DateTime.UtcNow;
                dto.ModifiedBy = _userId;
                dto.CreatedBy ??= _userId;

                if (!await ValidateAsync(dto, isEdit: true))
                    return await ReturnFormAsync(dto);

                var updated = await _apiService.PutAsync<CompanyDto>($"company/{dto.Id}", ToApiModel(dto));

                if (updated == null)
                {
                    TempData["Error"] = "Company could not be updated. Please try again.";
                    return await ReturnFormAsync(dto);
                }

                TempData["Success"] = "Company updated successfully.";
                return RedirectToAction(nameof(Details), new { id = dto.Id });
            }
            catch (Exception ex)
            {
                TempData["Error"] = ApiMessage(ex);
                return await ReturnFormAsync(dto);
            }
        }

        // =====================================================
        // DETAILS
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            var data = await _apiService.GetAsync<CompanyDto>($"company/{id}");

            if (data == null)
                return NotFound();

            return View(data);
        }

        // =====================================================
        // ACTIVATE / DEACTIVATE
        // =====================================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetStatus(string id, bool isActive, string? returnTo)
        {
            try
            {
                await _apiService.PutAsync<dynamic>($"company/{id}/status?isActive={isActive.ToString().ToLower()}", new { });
                TempData["Success"] = isActive ? "Company activated." : "Company deactivated.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ApiMessage(ex);
            }

            return returnTo == "details"
                ? RedirectToAction(nameof(Details), new { id })
                : RedirectToAction(nameof(Index));
        }

        // =====================================================
        // DELETE (soft delete - record goes to the Recycle Bin)
        // =====================================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            try
            {
                await _apiService.DeleteAsync($"company/{id}");
                TempData["Success"] = "Company deleted. It can be restored from the Recycle Bin.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ApiMessage(ex);
            }

            return RedirectToAction(nameof(Index));
        }

        // =====================================================
        // EXPORT (list as Excel)
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Export()
        {
            var data = await _apiService.GetAsync<List<CompanyDto>>("company") ?? new();

            var cols = new List<APP.Excel.ExcelColumn<CompanyDto>>
            {
                new("Company", d => d.Name, (d, v) => { }),
                new("Code", d => d.Code, (d, v) => { }),
                new("Phone", d => d.Phone, (d, v) => { }),
                new("Email", d => d.Email, (d, v) => { }),
                new("City", d => d.CityName, (d, v) => { }),
                new("State", d => d.StateName, (d, v) => { }),
                new("GST Number", d => d.GSTNumber, (d, v) => { }),
                new("PAN Number", d => d.PANNumber, (d, v) => { }),
                new("Branches", d => d.BranchCount, (d, v) => { }),
                new("Employees", d => d.EmployeeCount, (d, v) => { }),
                new("Status", d => d.IsActive ? "Active" : "Inactive", (d, v) => { }),
            };

            var bytes = _excelEngine.Export(data, cols, "Companies");

            return File(bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "Companies.xlsx");
        }

        // =====================================================
        // VALIDATION + LOGO
        // =====================================================
        private const long MaxLogoBytes = 2 * 1024 * 1024;

        private static readonly System.Text.RegularExpressions.Regex GstRx =
            new(@"^\d{2}[A-Z]{5}\d{4}[A-Z][1-9A-Z]Z[0-9A-Z]$");
        private static readonly System.Text.RegularExpressions.Regex PanRx =
            new(@"^[A-Z]{5}\d{4}[A-Z]$");
        private static readonly System.Text.RegularExpressions.Regex CinRx =
            new(@"^[LU]\d{5}[A-Z]{2}\d{4}[A-Z]{3}\d{6}$");
        private static readonly System.Text.RegularExpressions.Regex PhoneRx =
            new(@"^\+?[0-9][0-9\- ]{6,14}$");

        private async Task<bool> ValidateAsync(CompanyDto dto, bool isEdit)
        {
            // Server-set fields must not fail model validation
            foreach (var k in new[] { "TenantId", "CreatedBy", "Id" })
                ModelState.Remove(k);

            dto.GSTNumber = dto.GSTNumber?.Trim().ToUpperInvariant();
            dto.PANNumber = dto.PANNumber?.Trim().ToUpperInvariant();
            dto.CINNumber = dto.CINNumber?.Trim().ToUpperInvariant();

            if (!string.IsNullOrEmpty(dto.GSTNumber) && !GstRx.IsMatch(dto.GSTNumber))
                ModelState.AddModelError(nameof(dto.GSTNumber), "Enter a valid 15-character GSTIN.");
            if (!string.IsNullOrEmpty(dto.PANNumber) && !PanRx.IsMatch(dto.PANNumber))
                ModelState.AddModelError(nameof(dto.PANNumber), "Enter a valid PAN (e.g. ABCDE1234F).");
            if (!string.IsNullOrEmpty(dto.CINNumber) && !CinRx.IsMatch(dto.CINNumber))
                ModelState.AddModelError(nameof(dto.CINNumber), "Enter a valid 21-character CIN.");
            if (!string.IsNullOrEmpty(dto.Phone) && !PhoneRx.IsMatch(dto.Phone))
                ModelState.AddModelError(nameof(dto.Phone), "Enter a valid phone number (7-15 digits).");
            if (!string.IsNullOrEmpty(dto.AlternatePhone) && !PhoneRx.IsMatch(dto.AlternatePhone))
                ModelState.AddModelError(nameof(dto.AlternatePhone), "Enter a valid phone number (7-15 digits).");
            if (!string.IsNullOrEmpty(dto.WebsiteUrl) &&
                !(Uri.TryCreate(dto.WebsiteUrl, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https")))
                ModelState.AddModelError(nameof(dto.WebsiteUrl), "Website must start with http:// or https://.");
            if (dto.IncorporationDate.HasValue && dto.IncorporationDate.Value.Date > DateTime.Today)
                ModelState.AddModelError(nameof(dto.IncorporationDate), "Incorporation date cannot be in the future.");

            // Logo
            if (dto.LogoFile != null && dto.LogoFile.Length > 0)
            {
                var ext = Path.GetExtension(dto.LogoFile.FileName).ToLowerInvariant();
                if (ext != ".jpg" && ext != ".jpeg" && ext != ".png")
                    ModelState.AddModelError(nameof(dto.LogoFile), "Only JPG, JPEG and PNG files are allowed.");
                else if (dto.LogoFile.Length > MaxLogoBytes)
                    ModelState.AddModelError(nameof(dto.LogoFile), "Logo must be 2 MB or smaller.");
                else if (!await LooksLikeImageAsync(dto.LogoFile))
                    ModelState.AddModelError(nameof(dto.LogoFile), "The file is not a valid JPG/PNG image.");
            }

            if (!ModelState.IsValid)
                return false;

            // Save logo only after everything else passed
            var oldLogo = dto.Logo;
            if (dto.LogoFile != null && dto.LogoFile.Length > 0)
            {
                dto.Logo = await SaveLogoAsync(dto.LogoFile);
                if (isEdit) DeleteLogoFile(oldLogo);
            }
            else if (dto.RemoveLogo)
            {
                if (isEdit) DeleteLogoFile(oldLogo);
                dto.Logo = null;
            }

            return true;
        }

        private static async Task<bool> LooksLikeImageAsync(IFormFile f)
        {
            var head = new byte[8];
            using var s = f.OpenReadStream();
            var n = await s.ReadAsync(head, 0, head.Length);
            if (n < 4) return false;
            bool png = head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47;
            bool jpg = head[0] == 0xFF && head[1] == 0xD8;
            return png || jpg;
        }

        private static async Task<string> SaveLogoAsync(IFormFile file)
        {
            var folder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "companylogo");
            Directory.CreateDirectory(folder);
            var name = Guid.NewGuid().ToString("N") + Path.GetExtension(file.FileName).ToLowerInvariant();
            using (var fs = new FileStream(Path.Combine(folder, name), FileMode.Create))
                await file.CopyToAsync(fs);
            return "/companylogo/" + name;
        }

        private static void DeleteLogoFile(string? logo)
        {
            if (string.IsNullOrEmpty(logo)) return;
            var full = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", logo.TrimStart('/')));
            var root = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "companylogo"));
            if (full.StartsWith(root) && System.IO.File.Exists(full))
                System.IO.File.Delete(full);
        }

        // The API takes JSON; the uploaded file object must not be serialised
        private static CompanyDto ToApiModel(CompanyDto dto)
        {
            dto.LogoFile = null;
            return dto;
        }

        private async Task<IActionResult> ReturnFormAsync(CompanyDto dto)
        {
            dto.LogoFile = null;
            await LoadDropdowns(dto.CountryId, dto.StateId);
            return View("Create", dto);
        }

        // Pulls the "Message" out of an API error body when there is one
        private static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(api.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) ||
                        doc.RootElement.TryGetProperty("Message", out m))
                        return m.GetString() ?? ex.Message;
                }
                catch { }
            }
            return ex.Message;
        }

        [HttpGet]
        public async Task<JsonResult> GetStatesByCountry(string countryId)
        {
            var states = await _apiService
                .GetAsync<List<DropdownDto>>(
                    $"dropdown/state/{countryId}"
                );

            var result = states.Select(x => new
            {
                value = x.Value,
                text = x.Text
            });

            return Json(result);
        }

        [HttpGet]
        public async Task<JsonResult> GetCityByState(string stateId)
        {
            var states = await _apiService
                .GetAsync<List<DropdownDto>>(
                    $"dropdown/city/{stateId}"
                );

            var result = states.Select(x => new
            {
                value = x.Value,
                text = x.Text
            });

            return Json(result);
        }


        // =====================================================
        // LOAD DROPDOWNS
        // =====================================================
        private async Task LoadDropdowns(string? selectedCountryId = null, string? selectedStatedId = null)
        {
            // =========================
            // Country Dropdown
            // =========================
            var countries = await _apiService
                .GetAsync<List<DropdownDto>>("dropdown/country");

            ViewBag.CountryList = countries.Select(x => new SelectListItem
            {
                Value = x.Value,
                Text = x.Text
            }).ToList();

            // =========================
            // State Dropdown
            // =========================
            List<DropdownDto> states = new();

            if (!string.IsNullOrEmpty(selectedCountryId))
            {
                states = await _apiService
                    .GetAsync<List<DropdownDto>>(
                        $"dropdown/state/{selectedCountryId}"
                    );
            }

            ViewBag.StateList = states.Select(x => new SelectListItem
            {
                Value = x.Value,
                Text = x.Text
            }).ToList();


            // ==============================
            // CITY
            // ==============================
            List<DropdownDto> cities = new();
            if (!string.IsNullOrEmpty(selectedStatedId))
            {
                cities = await _apiService
                    .GetAsync<List<DropdownDto>>(
                        $"dropdown/city/{selectedStatedId}"
                    );
            }

            ViewBag.CityList = cities.Select(x => new SelectListItem
            {
                Value = x.Value,
                Text = x.Text
            }).ToList();

            // ==============================
            // OWNERSHIP TYPE
            // ==============================
            ViewBag.OwnershipTypeList =
                Enum.GetValues(typeof(BusinessOwnershipType))
                .Cast<BusinessOwnershipType>()
                .Select(x => new SelectListItem
                {
                    Value = ((int)x).ToString(),
                    Text = x.ToString()
                }).ToList();

            // ==============================
            // BUSINESS CATEGORY
            // ==============================
            ViewBag.BusinessCategoryList =
                Enum.GetValues(typeof(BusinessCategory))
                .Cast<BusinessCategory>()
                .Select(x => new SelectListItem
                {
                    Value = ((int)x).ToString(),
                    Text = x.ToString()
                }).ToList();
        }
    }
}
