using Bunit;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using MudBlazor.Services;
using ONIONARCH.Presentation.Web.Components;
using ONIONARCH.Presentation.Web.Components.Pages;
using System.Diagnostics;

namespace ONIONARCH.Tests.PresentationTests.Web;

/// <summary>
/// bUnit tests for the Web host's Razor components, rendered in-process so their code-behind
/// (event handlers, initialization) runs without a browser.
/// </summary>
[TestFixture]
public class ComponentTests
{
    /// <summary>The bUnit context each test renders in.</summary>
    private BunitContext context = null!;

    /// <summary>Records what the components log.</summary>
    private RecordingLoggerProvider logs = null!;

    /// <summary>Creates a context with MudBlazor's services and a recording logger.</summary>
    [SetUp]
    public void SetUp()
    {
        logs = new RecordingLoggerProvider();
        context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddMudServices();
        context.Services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
    }

    /// <summary>Disposes the context.</summary>
    /// <returns>A task representing the asynchronous teardown.</returns>
    [TearDown]
    public async Task TearDown()
    {
        await context.DisposeAsync();
        logs.Dispose();
    }

    /// <summary>
    /// Verifies that each home page button writes one entry at its log level, and that the error button
    /// logs the caught exception.
    /// </summary>
    [Test]
    public void HomePage_Buttons_Should_EachLogAtTheirLevel()
    {
        var page = context.Render<Home>();

        int buttons = page.FindAll("button").Count;
        for (int i = 0; i < buttons; i++)
        {
            // Re-query each time: a click re-renders the page, which replaces the elements.
            page.FindAll("button")[i].Click();
        }

        // Only the page's own logger (ILogger<Program>); MudBlazor writes debug entries of its own.
        var pageEntries = logs.Entries.Where(e => e.Category == "Program").ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(pageEntries.Select(e => e.Level), Is.EqualTo(new[]
            {
                LogLevel.Information, LogLevel.Warning, LogLevel.Error, LogLevel.Debug, LogLevel.Critical, LogLevel.Trace
            }));
            Assert.That(pageEntries.Single(e => e.Level == LogLevel.Error).Exception, Is.TypeOf<DivideByZeroException>());
        }
    }

    /// <summary>Verifies that the providers component applies the app-wide snackbar defaults.</summary>
    [Test]
    public void MyMudProviders_Should_ConfigureTheSnackbarDefaults()
    {
        context.Render<MyMudProviders>();

        var configuration = context.Services.GetRequiredService<ISnackbar>().Configuration;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(configuration.PositionClass, Is.EqualTo(Defaults.Classes.Position.TopCenter));
            Assert.That(configuration.MaxDisplayedSnackbars, Is.EqualTo(5));
            Assert.That(configuration.SnackbarVariant, Is.EqualTo(Variant.Filled));
            Assert.That(configuration.PreventDuplicates, Is.True);
        }
    }

    /// <summary>Verifies that the theme uses the same primary and app bar colors in both palettes.</summary>
    [Test]
    public void MyMudThemeProvider_Should_RenderWithTheAppTheme()
    {
        context.Render<MyMudThemeProvider>();
        var theme = MyMudThemeProvider.MyTheme;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(theme.PaletteLight.Primary.ToString(), Is.EqualTo(theme.PaletteDark.Primary.ToString()));
            Assert.That(theme.PaletteLight.AppbarBackground.ToString(), Is.EqualTo(theme.PaletteDark.AppbarBackground.ToString()));
            Assert.That(MyMudThemeProvider.MyTheme, Is.Not.SameAs(theme), "A new theme instance is created on each access.");
        }
    }

    /// <summary>Verifies that the error page shows the HTTP context's trace identifier when there is no activity.</summary>
    [Test]
    public void ErrorPage_Should_ShowTheTraceIdentifier_WhenThereIsNoActivity()
    {
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            var httpContext = new DefaultHttpContext { TraceIdentifier = "trace-123" };

            var page = context.Render<Error>(parameters => parameters.AddCascadingValue<HttpContext>(httpContext));

            Assert.That(page.Find("code").TextContent, Is.EqualTo("trace-123"));
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    /// <summary>Verifies that the error page omits the request ID when none is available.</summary>
    [Test]
    public void ErrorPage_Should_OmitTheRequestId_WhenNoneIsAvailable()
    {
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            var page = context.Render<Error>();

            Assert.That(page.FindAll("code"), Is.Empty);
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    /// <summary>An <see cref="ILoggerProvider"/> that records every entry from every category.</summary>
    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        /// <summary>The recorded entries. Guarded by locking on itself.</summary>
        private readonly List<(string Category, LogLevel Level, string Message, Exception? Exception)> entries = [];

        /// <summary>Gets a snapshot of the recorded entries, in order.</summary>
        public IReadOnlyList<(string Category, LogLevel Level, string Message, Exception? Exception)> Entries
        {
            get
            {
                lock (entries)
                {
                    return [.. entries];
                }
            }
        }

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => new RecordingLogger(this, categoryName);

        /// <inheritdoc />
        public void Dispose()
        {
            // Nothing to release.
        }

        /// <summary>Records one entry.</summary>
        /// <param name="entry">The entry.</param>
        private void Add((string, LogLevel, string, Exception?) entry)
        {
            lock (entries)
            {
                entries.Add(entry);
            }
        }

        /// <summary>Forwards entries to the owning provider.</summary>
        /// <param name="owner">The provider that records entries.</param>
        /// <param name="category">The logger category.</param>
        private sealed class RecordingLogger(RecordingLoggerProvider owner, string category) : ILogger
        {
            /// <inheritdoc />
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            /// <inheritdoc />
            public bool IsEnabled(LogLevel logLevel) => true;

            /// <inheritdoc />
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                owner.Add((category, logLevel, formatter(state, exception), exception));
        }
    }
}
