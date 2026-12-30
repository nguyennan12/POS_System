using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Shifts.Commands.OpenShift;
using POS.Domain.Common;

namespace POS.Application.UseCases.Shifts.Queries.GetShifts;

public record GetShiftsQuery(
    Guid? StoreId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Limit = 200
) : IQuery<IReadOnlyList<ShiftDto>>, IRequirePermission
{
    public string RequiredPermission => "shifts:read";
}

public sealed class GetShiftsQueryHandler(
    IShiftRepository shiftRepository,
    ICurrentUser currentUser,
    IEmployeeRepository employeeRepository)
    : IQueryHandler<GetShiftsQuery, IReadOnlyList<ShiftDto>>
{
    public async Task<Result<IReadOnlyList<ShiftDto>>> Handle(
        GetShiftsQuery query,
        CancellationToken cancellationToken)
    {
        var effectiveStoreId = query.StoreId;

        if (currentUser.EmployeeId.HasValue)
        {
            var employee = await employeeRepository.GetByIdAsync(currentUser.EmployeeId.Value, cancellationToken);
            if (employee is null || !employee.IsActive)
                return new Error(ErrorType.Forbidden, "Employee.Inactive", "Nhân viên không còn hoạt động.");

            if (!employee.IsChainOwner)
            {
                effectiveStoreId = employee.StoreId;
            }
        }

        var shifts = await shiftRepository.GetByDateRangeAsync(
            effectiveStoreId,
            query.From?.UtcDateTime,
            query.To?.UtcDateTime,
            query.Limit,
            cancellationToken);

        var result = shifts
            .Select(shift => new ShiftDto(
                shift.Id,
                shift.StoreId,
                shift.RegisterId,
                shift.Register?.Name ?? "Quầy",
                shift.EmployeeId,
                shift.Employee?.Name ?? string.Empty,
                shift.OpeningCash,
                shift.ClosingCash,
                shift.ActualCash,
                shift.Status.ToString(),
                shift.Note,
                new DateTimeOffset(DateTime.SpecifyKind(shift.OpenedAt, DateTimeKind.Utc), TimeSpan.Zero),
                shift.ClosedAt.HasValue
                    ? new DateTimeOffset(DateTime.SpecifyKind(shift.ClosedAt.Value, DateTimeKind.Utc), TimeSpan.Zero)
                    : null))
            .ToList();

        return Result<IReadOnlyList<ShiftDto>>.Success(result);
    }
}
