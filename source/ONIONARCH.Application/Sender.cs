//#if (SourceGenerators)
//~using ONIONARCH.Application.Abstractions;
//~using Vercuski.BuildingBlocks.Generators;

//~namespace ONIONARCH.Application;

//~/// <summary>
//~/// In-process replacement for MediatR's Mediator class, dispatching through a table that the
//~/// Vercuski.BuildingBlocks.Generators source generator writes at compile time: one route per request type
//~/// with a handler in this assembly, so there is no MakeGenericType, no <see langword="dynamic"/> and nothing
//~/// for trimming or native AOT to lose. Each route resolves the request's
//~/// <see cref="IRequestHandler{TRequest,TResponse}"/>, then threads the call through every registered
//~/// <see cref="IPipelineBehavior{TRequest,TResponse}"/> in registration order (outermost first), mirroring
//~/// the behavior chain MediatR's AddOpenBehavior used to build.
//~/// </summary>
//~/// <param name="provider">The scoped service provider used to resolve handlers and behaviors.</param>
//~internal sealed partial class Sender(IServiceProvider provider) : ISender
//~{
//~    /// <inheritdoc />
//~    public Task<TResponse> Send<TResponse>(IAppRequest<TResponse> request, CancellationToken cancellationToken = default)
//~    {
//~        ArgumentNullException.ThrowIfNull(request);
//~        return Dispatch(provider, request, cancellationToken);
//~    }

//~    /// <summary>
//~    /// Routes <paramref name="request"/> to its handler and behaviors. The generator writes the body; a request
//~    /// type with no handler is reported at compile time (VBB0102), and sending one throws.
//~    /// </summary>
//~    /// <typeparam name="TResponse">The response type.</typeparam>
//~    /// <param name="services">The service provider to resolve the handler and behaviors from.</param>
//~    /// <param name="request">The request.</param>
//~    /// <param name="cancellationToken">Cancels the request.</param>
//~    /// <returns>The handler's response.</returns>
//~    [GenerateDispatch(typeof(IRequestHandler<,>), BehaviorType = typeof(IPipelineBehavior<,>))]
//~    private static partial Task<TResponse> Dispatch<TResponse>(IServiceProvider services, IAppRequest<TResponse> request, CancellationToken cancellationToken);
//~}
//#else
using Microsoft.Extensions.DependencyInjection;
using ONIONARCH.Application.Abstractions;

namespace ONIONARCH.Application;

/// <summary>
/// Reflection-based, in-process replacement for MediatR's Mediator class. Deliberately small: it
/// resolves the single closed <see cref="IRequestHandler{TRequest,TResponse}"/> for whatever
/// concrete request type was sent, then threads that call through every registered
/// <see cref="IPipelineBehavior{TRequest,TResponse}"/> in registration order (outermost first),
/// mirroring the behavior chain MediatR's AddOpenBehavior used to build.
/// </summary>
/// <param name="provider">The scoped service provider used to resolve handlers and behaviors.</param>
internal sealed class Sender(IServiceProvider provider) : ISender
{
    /// <inheritdoc />
    /// <remarks>
    /// The handler and behaviors are closed over the request's <em>runtime</em> type and invoked via
    /// <see langword="dynamic"/>, because <typeparamref name="TResponse"/> is the only generic
    /// argument known at compile time.
    /// </remarks>
    public Task<TResponse> Send<TResponse>(IAppRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        var requestType = request.GetType();

        var handlerType = typeof(IRequestHandler<,>).MakeGenericType(requestType, typeof(TResponse));
        dynamic handler = provider.GetRequiredService(handlerType);

        Func<Task<TResponse>> pipeline = () => handler.Handle((dynamic)request, cancellationToken);

        var behaviorType = typeof(IPipelineBehavior<,>).MakeGenericType(requestType, typeof(TResponse));
        var behaviors = (IEnumerable<object>)provider.GetServices(behaviorType)!;

        // Reverse so the first-registered behavior ends up as the outermost wrapper — same
        // ordering semantics as MediatR's AddOpenBehavior.
        foreach (var behavior in behaviors.Reverse())
        {
            var next = pipeline;
            dynamic currentBehavior = behavior;
            pipeline = () => currentBehavior.Handle((dynamic)request, next, cancellationToken);
        }

        return pipeline();
    }
}
//#endif
