using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Ess;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Shared plumbing for the performance screens: every call goes to api/performance, which takes the caller from the login token.</summary>
    public abstract class PerformanceControllerBase : Controller
    {
        protected const string Api = "performance";
        protected readonly IApiService ApiSvc;
        protected PerformanceControllerBase(IApiService api) { ApiSvc = api; }

        protected static string ApiMessage(Exception ex)
        {
            if (ex is ApiException a && !string.IsNullOrWhiteSpace(a.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(a.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) || doc.RootElement.TryGetProperty("Message", out m)) return m.GetString() ?? ex.Message;
                }
                catch { }
            }
            return ex.Message;
        }

        /// <summary>GET a DTO; on failure show the message and return a fresh instance so the page still renders.</summary>
        protected async Task<T> Load<T>(string url) where T : new()
        {
            try { return await ApiSvc.GetAsync<T>($"{Api}/{url}") ?? new T(); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return new T(); }
        }

        /// <summary>POST and redirect back with a flash message.</summary>
        protected async Task<IActionResult> Act(string url, object body, string action, object? route = null)
        {
            try { var r = await ApiSvc.PostAsync<EssResult>($"{Api}/{url}", body); TempData["Success"] = r?.Message ?? "Done."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(action, route);
        }
    }
}
