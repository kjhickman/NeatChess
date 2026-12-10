enum OpeningFileProblem : byte
{
    Missing,

    /// <summary>The file couldn't be opened or read, as when the path is a folder.</summary>
    Unreadable,

    /// <summary>A suite with no game or position that parses, a book with no entries, or a path whose length is zero.</summary>
    Empty,

    /// <summary>The file's length isn't a whole number of Polyglot entries, or its keys aren't sorted.</summary>
    NotABook,
}
