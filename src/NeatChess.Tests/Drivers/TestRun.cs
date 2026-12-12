namespace NeatChess.Tests;

static class TestRun
{
    [Before(HookType.TestDiscovery)]
    public static void WriteNoReportFiles(BeforeTestDiscoveryContext context)
    {
        context.Settings.Reporting.HtmlReportEnabled = false;
        context.Settings.Reporting.JsonReportEnabled = false;
    }
}
