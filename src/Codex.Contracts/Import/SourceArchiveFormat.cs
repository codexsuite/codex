namespace Codex.Contracts.Import;

// The Codex book export .zip (the source export in Settings → Archive & export, read by Library → Import → Codex book).
// Version is written to book.json as formatVersion; an export with a higher one was made by a newer Codex.
public static class SourceArchiveFormat
{
    public const int Version = 1;
}
