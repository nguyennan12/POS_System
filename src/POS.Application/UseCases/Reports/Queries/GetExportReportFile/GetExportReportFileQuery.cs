using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.Abstractions.Reports;
using POS.Domain.Common;

namespace POS.Application.UseCases.Reports.Queries.GetExportReportFile;

public record ExportReportFileDto(
    string FileName,
    string ContentType,
    byte[] FileBytes);

public record GetExportReportFileQuery(Guid JobId) : IQuery<ExportReportFileDto>, IRequirePermission
{
    public string RequiredPermission => "reports:export";
}

public class GetExportReportFileQueryHandler : IQueryHandler<GetExportReportFileQuery, ExportReportFileDto>
{
    private readonly IReportExportJobStore _jobStore;
    private readonly ICurrentUser? _currentUser;
    private readonly IEmployeeRepository? _employeeRepository;

    public GetExportReportFileQueryHandler(
        IReportExportJobStore jobStore,
        ICurrentUser? currentUser = null,
        IEmployeeRepository? employeeRepository = null)
    {
        _jobStore = jobStore;
        _currentUser = currentUser;
        _employeeRepository = employeeRepository;
    }

    public async Task<Result<ExportReportFileDto>> Handle(
        GetExportReportFileQuery query,
        CancellationToken cancellationToken)
    {
        var job = _jobStore.GetJob(query.JobId);
        if (job is null)
        {
            return new Error(ErrorType.NotFound, "Export.JobNotFound", "Không tìm thấy yêu cầu xuất báo cáo.");
        }

        if (_currentUser?.EmployeeId is Guid employeeId &&
            job.OwnerEmployeeId.HasValue &&
            job.OwnerEmployeeId.Value != employeeId &&
            !_currentUser.IsChainOwner)
        {
            var employee = _employeeRepository is not null
                ? await _employeeRepository.GetByIdAsync(employeeId, cancellationToken)
                : null;
            if (employee is null || (!employee.IsChainOwner && (!job.StoreId.HasValue || job.StoreId != employee.StoreId)))
            {
                return new Error(ErrorType.Forbidden, "Export.Forbidden", "Bạn không có quyền truy cập file báo cáo này.");
            }
        }

        if (job.Status != "Completed" || job.FileBytes is null || string.IsNullOrWhiteSpace(job.FileName))
        {
            return new Error(ErrorType.Invalid, "Export.NotReady", $"File chưa sẵn sàng để tải về. Trạng thái hiện tại: {job.Status}");
        }

        return Result<ExportReportFileDto>.Success(
            new ExportReportFileDto(job.FileName, job.ContentType ?? "application/octet-stream", job.FileBytes));
    }
}
