using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class AnalysisSetupTests
{
    static EngineList Engines(TestFolder folder, params string[] names) =>
        TestEngines.List(folder, [.. names.Select(name => (name, FakeEngine.Launch()))]);

    [Test]
    public async Task NothingRemembered_OpensOnTheFirstEngineAndThreeLines()
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "First", "Second");

        var setup = new AnalysisSetup(engines, AppSettings.Load(folder.SettingsFile));

        using (Assert.Multiple())
        {
            await Assert.That((setup.Draft.Engine?.Name, setup.Draft.Lines)).IsEqualTo(("First", 3));
            await Assert.That(setup.Engines.Select(engine => engine.Name)).IsEquivalentTo(["First", "Second"], CollectionOrdering.Matching);
            await Assert.That(AnalysisSetup.LineChoices).IsEquivalentTo([1, 2, 3, 4, 5], CollectionOrdering.Matching);
            await Assert.That((setup.CanStart, setup.Hint)).IsEqualTo((true, null));
        }
    }

    [Test]
    public async Task Begin_RemembersTheChoice_AndTheNextSetupOpensOnIt()
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "First", "Second");
        var setup = new AnalysisSetup(engines, AppSettings.Load(folder.SettingsFile));
        var changes = 0;
        setup.Changed += () => changes++;

        setup.Edit(setup.Draft with { Engine = engines.Entries[1], Lines = 5 });
        setup.Edit(setup.Draft);
        var choice = setup.Begin();
        var next = new AnalysisSetup(engines, AppSettings.Load(folder.SettingsFile));

        using (Assert.Multiple())
        {
            await Assert.That(changes).IsEqualTo(1);
            await Assert.That(choice).IsEqualTo(new AnalysisChoice(engines.Entries[1], 5));
            await Assert.That((next.Draft.Engine?.Name, next.Draft.Lines)).IsEqualTo(("Second", 5));
        }
    }

    [Test]
    [Arguments(0, 1)]
    [Arguments(-4, 1)]
    [Arguments(9, 5)]
    public async Task RememberedLinesItDoesNotOffer_OpenOnTheNearestItDoes(int remembered, int shown)
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "First");
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysis(engines.Entries[0].Id, remembered);

        await Assert.That(new AnalysisSetup(engines, settings).Draft.Lines).IsEqualTo(shown);
    }

    [Test]
    public async Task RememberedEngineNoLongerSaved_OpensOnTheFirst()
    {
        using var folder = new TestFolder();
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysis(Guid.NewGuid(), 2);

        var setup = new AnalysisSetup(Engines(folder, "First", "Second"), settings);

        await Assert.That((setup.Draft.Engine?.Name, setup.Draft.Lines)).IsEqualTo(("First", 2));
    }

    [Test]
    public async Task NoEngineSaved_HasAHintAndNothingToStart()
    {
        using var folder = new TestFolder();
        var settings = AppSettings.Load(folder.SettingsFile);

        var setup = new AnalysisSetup(Engines(folder), settings);
        var choice = setup.Begin();

        using (Assert.Multiple())
        {
            await Assert.That((setup.Draft.Engine, setup.CanStart, choice)).IsEqualTo((null, false, null));
            await Assert.That(setup.Hint).IsEqualTo("Add an engine with Engines… to analyze with it.");
            await Assert.That(settings.AnalysisLines).IsNull();
        }
    }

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
