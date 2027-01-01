using System.Text.Json.Nodes;

namespace Codex.Application.Features.Import;

// What a Codex book export holds, read from the zip (SourceArchiveParser) for SourceArchiveImporter. Book, Structure, KnowledgeBase,
// References and Labels are the JSON files; Bodies maps a scene's `file` to its prose as stored. Words, Sources,
// CitedSources and LabelCount are for the preview and the banner.
public sealed record SourceArchiveData(
    JsonObject Book,
    JsonObject Structure,
    JsonObject KnowledgeBase,
    JsonObject References,
    JsonObject Labels,
    IReadOnlyDictionary<string, string> Bodies,
    int Words,
    int Sources,
    int CitedSources,
    int LabelCount);
