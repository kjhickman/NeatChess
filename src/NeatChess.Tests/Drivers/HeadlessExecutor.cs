using Avalonia;
using Avalonia.Headless;
using NeatChess.Tests;
using TUnit.Core.Executors;
using TUnit.Core.Interfaces;

[assembly: NotInParallel]
[assembly: TestExecutor<HeadlessExecutor>]

namespace NeatChess.Tests;

sealed class HeadlessExecutor : ITestExecutor
{
    static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));

    public ValueTask ExecuteTest(TestContext context, Func<ValueTask> action) =>
        new(Session.Dispatch(async () =>
        {
            await action();
            return true;
        }, context.Execution.CancellationToken));
}

static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
