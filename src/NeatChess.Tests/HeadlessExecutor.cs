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
    static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    public ValueTask ExecuteTest(TestContext context, Func<ValueTask> action) =>
        new(Session.Dispatch(async () =>
        {
            await action();
            return true;
        }, context.Execution.CancellationToken));
}

sealed class TestApp : Application
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
