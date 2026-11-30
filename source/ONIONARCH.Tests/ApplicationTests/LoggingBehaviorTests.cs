using Microsoft.Extensions.Logging;
using ONIONARCH.Application.Abstractions;
using ONIONARCH.Application.Behaviors;
using ONIONARCH.Tests.TestSupport;

namespace ONIONARCH.Tests.ApplicationTests;

/// <summary>
/// Unit tests for <see cref="LoggingBehavior{TRequest,TResponse}"/>, the pipeline behavior that logs
/// the start, completion, and failure of every request.
/// </summary>
[TestFixture]
public class LoggingBehaviorTests
{
    /// <summary>
    /// Verifies that a successful request is logged on entry and on completion, and that the inner
    /// pipeline's response is returned unchanged.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Handle_Should_LogEntryAndCompletion_AndReturnTheResponse()
    {
        var logger = new CapturingLogger<LoggingBehavior<PingRequest, int>>();
        var behavior = new LoggingBehavior<PingRequest, int>(logger);

        int response = await behavior.Handle(new PingRequest(), () => Task.FromResult(42), CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response, Is.EqualTo(42));
            Assert.That(logger.Entries.Select(e => (e.Level, e.Message)), Is.EqualTo(new[]
            {
                (LogLevel.Information, $"Handling {nameof(PingRequest)}"),
                (LogLevel.Information, $"Handled {nameof(PingRequest)}")
            }));
        }
    }

    /// <summary>
    /// Verifies that a failing request is logged at error level with the exception, and that the
    /// exception is rethrown unchanged so the global exception handler still sees it.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Handle_Should_LogErrorAndRethrow_WhenTheInnerPipelineThrows()
    {
        var logger = new CapturingLogger<LoggingBehavior<PingRequest, int>>();
        var behavior = new LoggingBehavior<PingRequest, int>(logger);
        var failure = new InvalidOperationException("boom");

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => behavior.Handle(new PingRequest(), () => throw failure, CancellationToken.None));

        var error = logger.Entries.Single(e => e.Level == LogLevel.Error);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(thrown, Is.SameAs(failure));
            Assert.That(error.Message, Is.EqualTo($"{nameof(PingRequest)} failed"));
            Assert.That(error.Exception, Is.SameAs(failure));
            Assert.That(logger.Entries.Any(e => e.Message.StartsWith("Handled ", StringComparison.Ordinal)), Is.False);
        }
    }

    /// <summary>A minimal request type for driving the behavior directly.</summary>
    public sealed record PingRequest : IAppRequest<int>;
}
