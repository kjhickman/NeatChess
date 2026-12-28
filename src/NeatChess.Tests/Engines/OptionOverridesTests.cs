using ChessLite.Uci;

namespace NeatChess.Tests;

public class OptionOverridesTests
{
    static readonly UciOption.Spin Hash = new("Hash", 16, 1, 1024);

    static readonly UciOption.Combo Style = new("Style", "Normal", ["Solid", "Normal", "Risky"]);

    static EngineEntry Declaring(params UciOption[] options) => TestEngines.FakeEntry() with { Options = options };

    [Test]
    public async Task With_TheDefault_KeepsIt_SoTheEngineIsToldIt()
    {
        var engine = Declaring(Hash);

        var overrides = OptionOverrides.None.With(Hash, "16");

        using (Assert.Multiple())
        {
            await Assert.That(overrides).IsNotEqualTo(OptionOverrides.None);
            await Assert.That(overrides.AppliedTo(engine)).IsEquivalentTo(new Dictionary<string, string> { ["Hash"] = "16" });
            await Assert.That(overrides.Without(Hash)).IsEqualTo(OptionOverrides.None);
        }
    }

    [Test]
    [Arguments("0")]
    [Arguments("2048")]
    [Arguments("lots")]
    public async Task With_TextTheOptionRejects_ChangesNothing(string text)
    {
        var overrides = OptionOverrides.None.With(Hash, "64");

        var after = overrides.With(Hash, text);

        using (Assert.Multiple())
        {
            await Assert.That(after).IsEqualTo(overrides);
            await Assert.That(after.ValueOf(Declaring(Hash), Hash)).IsEqualTo("64");
        }
    }

    [Test]
    public async Task ValueOf_UnsetOption_IsTheSavedValue()
    {
        var engine = Declaring(Hash, Style).WithValue(Style, "Risky");

        var overrides = OptionOverrides.None.With(Hash, "64");

        await Assert.That((overrides.ValueOf(engine, Hash), overrides.ValueOf(engine, Style))).IsEqualTo(("64", "Risky"));
    }

    [Test]
    public async Task KeepingValid_DropsOptionsTheEngineNoLongerDeclaresOrAccepts_AndKeepsTheRest()
    {
        var overrides = OptionOverrides.None.With(Hash, "512").With(Style, "Risky");
        var smallerHash = new UciOption.Spin("Hash", 16, 1, 256);

        using (Assert.Multiple())
        {
            await Assert.That(overrides.KeepingValid(Declaring(Hash))).IsEqualTo(OptionOverrides.None.With(Hash, "512"));
            await Assert.That(overrides.KeepingValid(Declaring(smallerHash, Style))).IsEqualTo(OptionOverrides.None.With(Style, "Risky"));
            await Assert.That(overrides.KeepingValid(Declaring(Hash, Style))).IsEqualTo(overrides);
        }
    }

    [Test]
    public async Task AppliedTo_PutsTheseValuesOverTheSavedOnes_AndIsTheSavedValuesWhileEmpty()
    {
        var engine = Declaring(Hash, Style).WithValue(Hash, "64").WithValue(Style, "Risky");

        var applied = OptionOverrides.None.With(Hash, "128").AppliedTo(engine);

        using (Assert.Multiple())
        {
            await Assert.That(applied).IsEquivalentTo(new Dictionary<string, string> { ["Hash"] = "128", ["Style"] = "Risky" });
            await Assert.That(engine.Overrides).IsEquivalentTo(new Dictionary<string, string> { ["Hash"] = "64", ["Style"] = "Risky" });
            await Assert.That(OptionOverrides.None.AppliedTo(engine)).IsSameReferenceAs(engine.Overrides);
        }
    }

    [Test]
    public async Task Equals_SameValuesInAnyOrderAndAnyCase_AndDifferentValuesDiffer()
    {
        var lowerHash = new UciOption.Spin("hash", 16, 1, 1024);
        var one = OptionOverrides.None.With(Hash, "64").With(Style, "Risky");
        var other = OptionOverrides.None.With(Style, "Risky").With(lowerHash, "64");

        using (Assert.Multiple())
        {
            await Assert.That(one).IsEqualTo(other);
            await Assert.That(one.GetHashCode()).IsEqualTo(other.GetHashCode());
            await Assert.That(one).IsNotEqualTo(other.With(Hash, "128"));
            await Assert.That(one).IsNotEqualTo(other.Without(Style));
        }
    }
}
