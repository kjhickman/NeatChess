namespace NeatChess.Tests;

public class AnalysisSetupTests
{
    [Test]
    public async Task Edit_WhatTheDialogDoesNotOffer_IsRefused()
    {
        using var folder = new TestFolder();
        var setup = new AnalysisSetup(TestEngines.Named(folder, "First"), AppSettings.Load(folder.SettingsFile));
        var stranger = TestEngines.Entry("Stranger", FakeEngine.Launch());

        using (Assert.Multiple())
        {
            await Assert.That(() => setup.Edit(setup.Draft with { Lines = 6 })).Throws<ArgumentException>();
            await Assert.That(() => setup.Edit(setup.Draft with { Engine = stranger })).Throws<ArgumentException>();
            await Assert.That((setup.Draft.Engine?.Name, setup.Draft.Lines)).IsEqualTo(("First", 3));
        }
    }
}
