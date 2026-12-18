using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Stores.Errors;
using POS.Contracts.V1.Reports;
using POS.Domain.Common;

namespace POS.Application.UseCases.Reports.Queries.GetShiftReport;

public record GetShiftReportQuery(Guid ShiftId) : IQuery<ShiftReportResponse>, IRequirePermission
{
    public string RequiredPermission => "reports:revenue_view";
}

public class GetShiftReportQueryHandler : IQueryHandler<GetShiftReportQuery, ShiftReportResponse>
{
    private readonly IReportRepository _reportRepository;
    private readonly ICurrentUser? _currentUser;
    private readonly IEmployeeRepository? _employeeRepository;
    private readonly IShiftRepository? _shiftRepository;

    public GetShiftReportQueryHandler(
        IReportRepository reportRepository,
        ICurrentUser? currentUser = null,
        IEmployeeRepository? employeeRepository = null,
        IShiftRepository? shiftRepository = null)
    {
        _reportRepository = reportRepository;
        _currentUser = currentUser;
        _employeeRepository = employeeRepository;
        _shiftRepository = shiftRepository;
    }

    public async Task<Result<ShiftReportResponse>> Handle(
        GetShiftReportQuery query,
        CancellationToken cancellationToken)
    {
        if (_currentUser?.EmployeeId is Guid employeeId &&
            _employeeRepository is not null &&
            _shiftRepository is not null)
        {
            var employee = await _employeeRepository.GetByIdAsync(employeeId, cancellationToken);
            if (employee != null && !employee.IsChainOwner)
            {
                var shift = await _shiftRepository.GetByIdAsync(query.ShiftId, cancellationToken);
                if (shift != null && shift.StoreId != employee.StoreId)
                {
                    return StoreErrors.StoreAccessDenied;
                }
            }
        }

        var report = await _reportRepository.GetShiftReportAsync(query.ShiftId, cancellationToken);
        if (report is null)
        {
            return new Error(ErrorType.NotFound, "Shift.NotFound", "Không tìm thấy thông tin ca làm việc.");
        }

        return Result<ShiftReportResponse>.Success(report);
    }
}
