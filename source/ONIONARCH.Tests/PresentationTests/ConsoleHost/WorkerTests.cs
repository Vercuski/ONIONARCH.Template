using Microsoft.Extensions.Logging;
using ONIONARCH.Presentation.Console;
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.AspNetCore.Correlation;
//#endif
using ONIONARCH.Tests.TestSupport;

namespace ONIONARCH.Tests.PresentationTests.ConsoleHost;

/// <summary>
/// Tests for the console host's sample <see cref="Worker"/>: each loop iteration is a unit of work with
/// its own correlation ID, logged inside a correlation ID scope, until the host stops it.
/// </summary>
[TestFixture]
public class WorkerTests
{
    /// <summary>How long to wait for the worker to reach an expected state before failing.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Verifies that every heartbeat is logged inside a scope carrying a fresh correlation ID, and that
    /// the worker stops cleanly when the host stops it.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Worker_Should_LogEachHeartbeat_InsideItsOwnCorrelationIdScope()
    {
        var logger = new CapturingLogger<Worker>();
//#if (SharedPackages)
//~        using var worker = new Worker(logger, new CorrelationIdAccessor());
//#else
        using var worker = new Worker(logger);
//#endif

        await worker.StartAsync(CancellationToken.None);
        await WaitUntil(() => logger.Entries.Count >= 2);
        await worker.StopAsync(CancellationToken.None);

        var correlationIds = logger.Entries.Take(2).Select(CorrelationIdOf).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(logger.Entries, Has.All.Matches<CapturingLogger<Worker>.LogEntry>(
                e => e!.Level == LogLevel.Information && e.Message.StartsWith("Worker running at:", StringComparison.Ordinal)));
            Assert.That(correlationIds, Has.All.Matches<string>(id => Guid.TryParse(id, out _)));
            Assert.That(correlationIds, Is.Unique);
            Assert.That(worker.ExecuteTask, Is.Not.Null.And.Property(nameof(Task.IsCompleted)).True);
        }
    }

    /// <summary>Verifies that nothing is written when information logging is disabled.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Worker_Should_NotLog_WhenInformationIsDisabled()
    {
        var logger = new CapturingLogger<Worker>(LogLevel.Warning);
//#if (SharedPackages)
//~        using var worker = new Worker(logger, new CorrelationIdAccessor());
//#else
        using var worker = new Worker(logger);
//#endif

        await worker.StartAsync(CancellationToken.None);
        await worker.StopAsync(CancellationToken.None);

        Assert.That(logger.Entries, Is.Empty);
    }

    /// <summary>Reads the correlation ID from the scope an entry was logged in.</summary>
    /// <param name="entry">The log entry.</param>
    /// <returns>The correlation ID.</returns>
    private static string CorrelationIdOf(CapturingLogger<Worker>.LogEntry entry) =>
        (string)entry.Scopes.OfType<IReadOnlyDictionary<string, object>>().Single()["CorrelationId"];

    /// <summary>Polls <paramref name="condition"/> until it holds, failing the test after <see cref="Timeout"/>.</summary>
    /// <param name="condition">The condition to wait for.</param>
    /// <returns>A task that completes when the condition holds.</returns>
    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail("Timed out waiting for the worker.");
            }

            await Task.Delay(25);
        }
    }
}
