using POS.Domain.Employees;

namespace POS.Application.Abstractions.Persistence;

public interface IShiftRepository
{
  Task<int> CountOpenShiftsForEmployeeAsync(Guid storeId, Guid employeeId, CancellationToken cancellationToken = default);
  Task<Shift?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
  Task<Shift?> GetOpenShiftAsync(Guid storeId, Guid? registerId = null, CancellationToken cancellationToken = default, Guid? employeeId = null);
  Task<Shift?> GetOpenShiftByRegisterAsync(Guid registerId, CancellationToken cancellationToken = default);
  Task<IReadOnlyList<Shift>> GetByDateRangeAsync(Guid? storeId, DateTime? fromUtc, DateTime? toUtc, int limit = 200, CancellationToken cancellationToken = default);
  Task AddAsync(Shift shift, CancellationToken cancellationToken = default);


  /// Aggregate paid-order payments for a shift, grouped by payment method.
  /// Returns (CashSales, CardSales, QrSales, Refunds, OrderCount).
  /// </summary>
  Task<ShiftSalesData> GetShiftSalesAsync(Guid shiftId, CancellationToken cancellationToken = default);
}

public record ShiftSalesData(
    decimal CashSales,
    decimal CardSales,
    decimal QrSales,
    decimal Refunds,
    int OrderCount);
