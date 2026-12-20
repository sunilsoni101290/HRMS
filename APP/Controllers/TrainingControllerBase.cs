using APP.Helpers;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Shared plumbing for the Training planning controllers (thin proxies to api/training-planning).</summary>
    public abstract class TrainingControllerBase : Controller
    {
        protected const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        protected const string Api = "training-planning";
        protected const string Ops = "training-operations";
        protected const string Stp = "training-stipend";
        protected const string Cmp = "training-completion";
        protected const string Rpt = "training-reports";
        protected readonly IApiService _api;
        protected readonly IPermissionContext _perm;
        protected readonly APP.Excel.IExcelEngine _excel;

        protected TrainingControllerBase(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) { _api = api; _perm = perm; _excel = excel; }

        protected static string E(string? v) => Uri.EscapeDataString(v ?? "");
        protected static string D(DateTime? d) => d.HasValue ? d.Value.ToString("yyyy-MM-dd") : "";
        protected static string Ex(DateTime? d) => d.HasValue ? d.Value.ToString("dd-MMM-yyyy") : "";

        protected static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(api.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) || doc.RootElement.TryGetProperty("Message", out m)) return m.GetString() ?? ex.Message;
                }
                catch { }
            }
            return ex.Message;
        }

        protected async Task<T?> TryGet<T>(string url) where T : class
        {
            try { return await _api.GetAsync<T>(url); }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { return null; }
        }

        protected async Task<Application.DTOs.Training.TrainingLookups> LookupsAsync()
        {
            try { return await _api.GetAsync<Application.DTOs.Training.TrainingLookups>("training/lookups") ?? new(); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { return new(); }
        }

        protected async Task<Application.DTOs.Training.PlanningLookups> PlanningLookupsAsync()
        {
            try { return await _api.GetAsync<Application.DTOs.Training.PlanningLookups>($"{Api}/lookups") ?? new(); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { return new(); }
        }

        protected async Task<Application.DTOs.Training.OpsLookups> OpsLookupsAsync()
        {
            try { return await _api.GetAsync<Application.DTOs.Training.OpsLookups>($"{Ops}/lookups") ?? new(); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { return new(); }
        }

        protected async Task<Application.DTOs.Training.StipendLookups> StipendLookupsAsync()
        {
            try { return await _api.GetAsync<Application.DTOs.Training.StipendLookups>($"{Stp}/lookups") ?? new(); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { return new(); }
        }

        protected async Task<List<Application.DTOs.Training.TraineeHistoryItem>> StipendHistoryAsync(string kind, string id)
        {
            try { return await _api.GetAsync<List<Application.DTOs.Training.TraineeHistoryItem>>($"{Stp}/{kind}/{E(id)}/history") ?? new(); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { return new(); }
        }

        protected async Task<List<Application.DTOs.Training.TraineeHistoryItem>> OpsHistoryAsync(string kind, string id)
        {
            try { return await _api.GetAsync<List<Application.DTOs.Training.TraineeHistoryItem>>($"{Ops}/{kind}/{E(id)}/history") ?? new(); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { return new(); }
        }

        protected async Task<List<Application.DTOs.Training.TraineeHistoryItem>> HistoryAsync(string kind, string id)
        {
            try { return await _api.GetAsync<List<Application.DTOs.Training.TraineeHistoryItem>>($"{Api}/{kind}/{E(id)}/history") ?? new(); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { return new(); }
        }
    }
}
