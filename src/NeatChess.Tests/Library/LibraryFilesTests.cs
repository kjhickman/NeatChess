using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class LibraryFilesTests
{
    [Test]
    public async Task Load_MissingFile_ListsNothing()
    {
        using var folder = new TestFolder();

        var files = LibraryFiles.Load(Path.Combine(folder.Path, "library.json"));

        using (Assert.Multiple())
        {
            await Assert.That(files.Paths).IsEmpty();
            await Assert.That(files.Problem).IsEqualTo(SavedFileProblem.None);
        }
    }

    [Test]
    public async Task Add_ListsEachNewPathOnceAsAFullPath_AfterThoseListed_AndReturnsEveryGivenOne()
    {
        using var folder = new TestFolder();
        var (one, two, three) = (Path.Combine(folder.Path, "one.pgn"), Path.Combine(folder.Path, "two.pgn"), Path.Combine(folder.Path, "three.pgn"));
        var files = LibraryFiles.Load(Path.Combine(folder.Path, "library.json"));
        files.Add([two]);

        var given = files.Add([Path.GetRelativePath(Environment.CurrentDirectory, three), one, two, three]);

        using (Assert.Multiple())
        {
            await Assert.That(given).IsEquivalentTo([three, one, two], CollectionOrdering.Matching);
            await Assert.That(files.Paths).IsEquivalentTo([two, three, one], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Add_SavesOnceForManyNewPaths_AndNotAtAllForListedOnes()
    {
        using var folder = new TestFolder();
        var files = LibraryFiles.Load(Path.Combine(folder.Path, "library.json"));
        var saves = 0;
        files.Changed += () => saves++;

        files.Add([Path.Combine(folder.Path, "one.pgn"), Path.Combine(folder.Path, "two.pgn")]);
        var afterNew = saves;
        files.Add([Path.Combine(folder.Path, "two.pgn")]);

        await Assert.That((afterNew, saves)).IsEqualTo((1, 1));
    }

    [Test]
    public async Task Load_AfterAdd_ListsTheSavedPathsInOrder()
    {
        using var folder = new TestFolder();
        var saved = Path.Combine(folder.Path, "library.json");
        string[] paths = [Path.Combine(folder.Path, "b.pgn"), Path.Combine(folder.Path, "a.pgn")];
        LibraryFiles.Load(saved).Add(paths);

        var reloaded = LibraryFiles.Load(saved);

        using (Assert.Multiple())
        {
            await Assert.That(reloaded.Paths).IsEquivalentTo(paths, CollectionOrdering.Matching);
            await Assert.That(reloaded.Problem).IsEqualTo(SavedFileProblem.None);
        }
    }

    [Test]
    public async Task Remove_DropsListedPathAndSavesOnce_AndIgnoresAbsentPaths()
    {
        using var folder = new TestFolder();
        var saved = Path.Combine(folder.Path, "library.json");
        var (one, two) = (Path.Combine(folder.Path, "one.pgn"), Path.Combine(folder.Path, "two.pgn"));
        var files = LibraryFiles.Load(saved);
        files.Add([one, two]);
        var saves = 0;
        files.Changed += () => saves++;

        files.Remove(Path.GetRelativePath(Environment.CurrentDirectory, one));
        files.Remove(one);

        using (Assert.Multiple())
        {
            await Assert.That(saves).IsEqualTo(1);
            await Assert.That(files.Paths).IsEquivalentTo([two], CollectionOrdering.Matching);
            await Assert.That(LibraryFiles.Load(saved).Paths).IsEquivalentTo([two], CollectionOrdering.Matching);
        }
    }
}
