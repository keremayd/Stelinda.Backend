using MediatR;
using Service.DataTransferObjects.Responses;

namespace Service.DataTransferObjects.Requests;

/// Günlük özet: Cloud Scheduler her gece çağırır (bkz. AnalyticsController).
public class SendDailySnapshotRequest : IRequest<DailySnapshotResponse>
{
}
