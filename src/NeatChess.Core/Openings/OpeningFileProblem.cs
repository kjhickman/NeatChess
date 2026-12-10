enum OpeningFileProblem : byte
{
    Missing,

    /// <summary>The file couldn't be opened or read, as when the path is a folder.</summary>
    Unreadable,

    /// <summary>A suite with no game or position that parses, or a path whose length is zero.</summary>
    Empty,
}
