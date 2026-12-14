namespace NeatChess.Tests;

public class AnalysisSetupTests
{
    static EngineList Engines(TestFolder folder, params string[] names) =>
        TestEngines.List(folder, [.. names.Select(name => (name, FakeEngine.Launch()))]);

    [Test]
    public async Task Edit_WhatTheDialogDoesNotOffer_IsRefused()
    {
        using var folder = new TestFolder();
        var setup = new AnalysisSetup(Engines(folder, "First"), AppSettings.Load(folder.SettingsFile));
        var stranger = TestEngines.Entry("Stranger", FakeEngine.Launch());

        using (Assert.Multiple())
        {
            await Assert.That(() => setup.Edit(setup.Draft with { Lines = 6 })).Throws<ArgumentException>();
            await Assert.That(() => setup.Edit(setup.Draft with { Engine = stranger })).Throws<ArgumentException>();
            await Assert.That((setup.Draft.Engine?.Name, setup.Draft.Lines)).IsEqualTo(("First", 3));
        }
    }
}
