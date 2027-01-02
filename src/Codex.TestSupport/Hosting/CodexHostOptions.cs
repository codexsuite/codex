using Codex.Application.Features.Print.Render;

namespace Codex.TestSupport.Hosting;

// What a test can choose about a CodexHost. The defaults are one process that does both halves, over folders of its own.
// Two hosts of one test that share saved backup settings need the same KeyFolder (or BlobRoot), and the one disposed
// first must not delete it: set DeletesFolders false on that one.
public sealed record CodexHostOptions
{
    // CODEX_ROLE.
    public string Role { get; init; } = CodexRole.All;

    // Null: a new empty folder.
    public string? BlobRoot { get; init; }

    // CODEX_DATA_PROTECTION_DIR. Null: "data-protection" under the blob folder.
    public string? KeyFolder { get; init; }

    // False: CODEX_DATA_PROTECTION_DIR is unset.
    public bool HasKeyFolder { get; init; } = true;

    // Replaces TimeProvider. Null: the system clock.
    public TimeProvider? Clock { get; init; }

    // Whether dispose deletes the blob folder and the key folder.
    public bool DeletesFolders { get; init; } = true;
}
