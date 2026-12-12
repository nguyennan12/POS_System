using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Caching;
using POS.Application.Abstractions.Persistence;
using POS.Application.Common.Behaviors;
using POS.Domain.Common;
using POS.Domain.Employees;
using Role = POS.Domain.Rbac.Role;
using POS.Infrastructure.Cache;
using StackExchange.Redis;

namespace POS.Infrastructure.Tests.Cache;

public class RedisCacheServiceTests
{
    private readonly IDatabase database = Substitute.For<IDatabase>();
    private readonly RedisCacheService cache;

    public RedisCacheServiceTests()
    {
        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(database);
        cache = new(redis, NullLogger<RedisCacheService>.Instance);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Redis_read_failure_still_checks_database_permissions(bool allowed)
    {
        database.StringGetAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>())
            .Returns(Task.FromException<RedisValue>(new RedisConnectionException(ConnectionFailureType.UnableToConnect, "offline")));
        var result = await AuthorizeAsync(allowed);
        Assert.Equal(allowed, result.IsSuccess);
        if (!allowed) Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        await database.DidNotReceiveWithAnyArgs().StringSetAsync(default, default, default(TimeSpan?), false, When.Always, CommandFlags.None);
    }

    [Fact]
    public async Task Redis_write_failure_does_not_discard_database_authorization()
    {
        database.StringGetAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>()).Returns(RedisValue.Null);
        database.StringSetAsync(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<When>(), Arg.Any<CommandFlags>())
            .Returns(Task.FromException<bool>(new RedisServerException("NOPERM SETEX")));
        Assert.True((await AuthorizeAsync(allowed: true)).IsSuccess);
        Assert.Null(await cache.GetAsync<string[]>("perm:another-read"));
        await database.Received(1).StringGetAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>());
        await database.Received(1).StringSetAsync(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<When>(), Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task Slow_read_is_bounded_and_skips_subsequent_cache_write()
    {
        var pending = new TaskCompletionSource<RedisValue>(TaskCreationOptions.RunContinuationsAsynchronously);
        database.StringGetAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>()).Returns(pending.Task);
        try
        {
            Assert.Null(await cache.GetAsync<string[]>("perm:test").WaitAsync(TimeSpan.FromSeconds(3)));
            await cache.SetAsync("perm:test", new[] { "stores:read" });
            await database.DidNotReceiveWithAnyArgs().StringSetAsync(default, default, default(TimeSpan?), false, When.Always, CommandFlags.None);
        }
        finally { pending.TrySetResult(RedisValue.Null); }
    }

    [Fact]
    public async Task Request_cancellation_is_not_converted_to_cache_miss()
    {
        var pending = new TaskCompletionSource<RedisValue>(TaskCreationOptions.RunContinuationsAsynchronously);
        database.StringGetAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>()).Returns(pending.Task);
        using var cancellation = new CancellationTokenSource();
        var read = cache.GetAsync<string[]>("perm:test", cancellation.Token);
        cancellation.Cancel();
        try { await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read); }
        finally { pending.TrySetResult(RedisValue.Null); }
    }

    [Fact]
    public async Task Cache_invalidation_failure_remains_visible_to_mutation_handlers()
    {
        database.KeyDeleteAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>())
            .Returns(Task.FromException<bool>(new RedisServerException("NOPERM DEL")));
        await Assert.ThrowsAsync<RedisServerException>(() => cache.RemoveAsync("perm:test"));
    }

    private async Task<Result<string>> AuthorizeAsync(bool allowed)
    {
        var role = new Role("Cashier");
        var employee = new Employee("Demo", "demo", "unused", "unused", role.Id);
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.EmployeeId.Returns(employee.Id);
        var employees = Substitute.For<IEmployeeRepository>();
        employees.GetByIdAsync(employee.Id, Arg.Any<CancellationToken>()).Returns(employee);
        var permissions = Substitute.For<IPermissionRepository>();
        permissions.GetPermissionCodesAsync(role.Id, Arg.Any<CancellationToken>())
            .Returns(allowed ? new[] { "store_layouts:read" } : Array.Empty<string>());
        var services = Substitute.For<IServiceProvider>();
        services.GetService(typeof(ICacheService)).Returns(cache);
        services.GetService(typeof(IEmployeeRepository)).Returns(employees);
        services.GetService(typeof(IPermissionRepository)).Returns(permissions);
        var called = false;
        var result = await new AuthorizationBehavior<ReadLayout, Result<string>>(user, services).Handle(
            new ReadLayout(), () => { called = true; return Task.FromResult(Result<string>.Success("layout")); }, default);
        Assert.Equal(allowed, called);
        await permissions.Received(1).GetPermissionCodesAsync(role.Id, Arg.Any<CancellationToken>());
        return result;
    }

    private sealed record ReadLayout : IRequest<Result<string>>, IRequirePermission
    {
        public string RequiredPermission => "store_layouts:read";
    }
}
