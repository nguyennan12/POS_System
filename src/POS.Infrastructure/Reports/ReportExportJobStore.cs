using System.Collections.Concurrent;
using POS.Application.Abstractions.Reports;

namespace POS.Infrastructure.Reports;

public class ReportExportJobStore : IReportExportJobStore
{
    private static readonly TimeSpan JobTtl = TimeSpan.FromMinutes(30);
    private const int MaxStoredJobs = 100;
    private readonly ConcurrentDictionary<Guid, ReportExportJob> _jobs = new();

    public void CreateJob(Guid jobId, Guid? ownerEmployeeId = null, Guid? storeId = null)
    {
        EvictExpiredOrExcessJobs();
        _jobs[jobId] = new ReportExportJob(
            JobId: jobId,
            Status: "Processing",
            CreatedAt: DateTimeOffset.UtcNow,
            OwnerEmployeeId: ownerEmployeeId,
            StoreId: storeId);
    }

    public void CompleteJob(Guid jobId, string fileName, string contentType, byte[] fileBytes)
    {
        if (_jobs.TryGetValue(jobId, out var job))
        {
            _jobs[jobId] = job with
            {
                Status = "Completed",
                FileName = fileName,
                ContentType = contentType,
                FileBytes = fileBytes
            };
        }
    }

    public void FailJob(Guid jobId, string errorMessage)
    {
        if (_jobs.TryGetValue(jobId, out var job))
        {
            _jobs[jobId] = job with
            {
                Status = "Failed",
                ErrorMessage = errorMessage
            };
        }
    }

    public ReportExportJob? GetJob(Guid jobId)
    {
        EvictExpiredOrExcessJobs();
        _jobs.TryGetValue(jobId, out var job);
        return job;
    }

    private void EvictExpiredOrExcessJobs()
    {
        var cutoff = DateTimeOffset.UtcNow - JobTtl;
        foreach (var pair in _jobs)
        {
            if (pair.Value.CreatedAt < cutoff)
            {
                _jobs.TryRemove(pair.Key, out _);
            }
        }

        if (_jobs.Count > MaxStoredJobs)
        {
            foreach (var old in _jobs.OrderBy(p => p.Value.CreatedAt).Take(_jobs.Count - MaxStoredJobs))
            {
                _jobs.TryRemove(old.Key, out _);
            }
        }
    }
}
