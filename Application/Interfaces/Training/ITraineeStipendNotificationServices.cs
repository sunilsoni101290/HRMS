using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    /// <summary>Trainee Self Service Portal - Phase 7: the trainee's own stipend (assignment, payments, payslip). Read-only; payroll stays with HR.</summary>
    public interface ITraineeStipendService
    {
        Task<TraineeStipendPage> StipendAsync(string traineeId, string tenantId, CancellationToken ct = default);
        Task<TraineeStipendPayslip> PayslipAsync(string traineeId, string tenantId, string lineId, CancellationToken ct = default);
    }

    public interface ITraineeNotificationService
    {
        Task<TraineeNotificationsPage> ListAsync(string traineeId, string tenantId, bool unreadOnly, CancellationToken ct = default);
        Task<int> UnreadCountAsync(string traineeId, string tenantId, CancellationToken ct = default);
        Task MarkReadAsync(string traineeId, string tenantId, string id, CancellationToken ct = default);
        Task MarkAllReadAsync(string traineeId, string tenantId, CancellationToken ct = default);
    }
}
