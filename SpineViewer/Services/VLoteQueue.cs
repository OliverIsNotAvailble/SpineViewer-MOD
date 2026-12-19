using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Spine;

namespace SpineViewer.Services;

/// <summary>
/// VLote: a safe, resumable queue. Work items are Spine models; move units are
/// top-level subfolders of the chosen root, so a folder containing several
/// .skel files moves only when every model in it has a decision.
/// </summary>
public enum VLoteDecision { Pending, OK, Null, Hold }

public sealed class VLoteEntry
{
    public required string SkelPath { get; init; }
    public required string GroupPath { get; init; }
    public VLoteDecision Decision { get; set; }
    public string Name => Path.GetFileName(SkelPath);
}

public sealed class VLoteQueue
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;
    private const string StateName = ".vlote-progress.json";
    private readonly List<VLoteEntry> _entries = [];
    private readonly Dictionary<string, VLoteDecision> _saved = new(PathComparer);

    public string Root { get; }
    public IReadOnlyList<VLoteEntry> Entries => _entries;
    public int Total => _entries.Count;
    public int Finished => _entries.Count(e => e.Decision != VLoteDecision.Pending);
    public int Remaining => Total - Finished;
    public VLoteEntry? Current => _entries.FirstOrDefault(e => e.Decision == VLoteDecision.Pending);
    public string Progress => $"{Finished}/{Total} finalizados  •  {Remaining} restantes";

    public VLoteQueue(string root)
    {
        Root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!Directory.Exists(Root))
            throw new DirectoryNotFoundException(Root);
        LoadProgress();

        // Exclude all completed source buckets, as well as older _OK folders, even when nested.
        foreach (var group in Directory.EnumerateDirectories(Root).OrderBy(p => p, PathComparer))
        {
            var name = Path.GetFileName(group);
            if (IsExcludedFolder(name) || IsReparsePoint(group))
                continue;
            EnumerateModels(group, group);
        }

        _entries.Sort((a, b) =>
            PathComparer.Compare(Path.GetRelativePath(Root, a.SkelPath),
                                 Path.GetRelativePath(Root, b.SkelPath)));
    }

    // Exports are kept OUTSIDE the _Done/_Null source asset folders.
    // Example: root/_EXT/Chibi_A/character.skel/idle.mp4
    // The model's relative filename is preserved to distinguish two
    // .skel files (or nested models) inside the same source group.
    public string ExportDirectoryFor(VLoteEntry entry)
    {
        if (!_entries.Contains(entry))
            throw new ArgumentException("Model does not belong to this queue.", nameof(entry));

        var relative = Path.GetRelativePath(entry.GroupPath, entry.SkelPath);
        var id = relative.Replace(Path.DirectorySeparatorChar, '_')
                         .Replace(Path.AltDirectorySeparatorChar, '_');
        foreach (var character in Path.GetInvalidFileNameChars())
            id = id.Replace(character, '_');
        return Path.Combine(Root, "_EXT", Path.GetFileName(entry.GroupPath), id);
    }

    // Render to a unique staging folder first; do not expose half-encoded
    // videos as complete output in _EXT if FFmpeg fails midway.
    public string CreateExportStage()
    {
        var root = Path.Combine(Root, "_EXT");
        Directory.CreateDirectory(root);
        var stage = Path.Combine(root, ".vlote-stage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        return stage;
    }

    public string PublishExport(VLoteEntry entry, string stage)
    {
        var source = Path.GetFullPath(stage);
        var stageRoot = Path.Combine(Root, "_EXT");
        if (!PathComparer.Equals(Path.GetDirectoryName(source), stageRoot) ||
            !Path.GetFileName(source).StartsWith(".vlote-stage-", StringComparison.Ordinal) ||
            !Directory.Exists(source))
            throw new IOException("Invalid VLote staging directory.");

        var output = ExportDirectoryFor(entry);
        var parent = Path.GetDirectoryName(output)!;
        Directory.CreateDirectory(parent);
        var destination = UniqueTarget(parent, Path.GetFileName(output));
        Directory.Move(source, destination);
        return destination;
    }

    public void DiscardExportStage(string? stage)
    {
        if (string.IsNullOrWhiteSpace(stage)) return;
        var path = Path.GetFullPath(stage);
        if (PathComparer.Equals(Path.GetDirectoryName(path),
                Path.Combine(Root, "_EXT")) &&
            Path.GetFileName(path).StartsWith(".vlote-stage-", StringComparison.Ordinal) &&
            Directory.Exists(path))
            Directory.Delete(path, recursive: true);
    }

    private static bool IsExcludedFolder(string name) =>
        name.Equals("_OK", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("_Done", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("_Null", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("_Hold", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("_VLote_Exports", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("_EXT", StringComparison.OrdinalIgnoreCase);

    private static bool IsReparsePoint(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private void EnumerateModels(string folder, string group)
    {
        foreach (var file in Directory.EnumerateFiles(folder).OrderBy(p => p, PathComparer))
        {
            if (IsReparsePoint(file))
                continue;
            var skel = file.EndsWith(".skel", StringComparison.OrdinalIgnoreCase) ||
                       file.EndsWith(".skel.bytes", StringComparison.OrdinalIgnoreCase);
            var json = file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                && File.Exists(Path.ChangeExtension(file, ".atlas"));
            if (!skel && !json)
                continue;

            var relative = Path.GetRelativePath(Root, file);
            _entries.Add(new VLoteEntry
            {
                SkelPath = file,
                GroupPath = group,
                Decision = _saved.GetValueOrDefault(relative, VLoteDecision.Pending)
            });
        }

        foreach (var child in Directory.EnumerateDirectories(folder).OrderBy(p => p, PathComparer))
        {
            if (!IsExcludedFolder(Path.GetFileName(child)) && !IsReparsePoint(child))
                EnumerateModels(child, group);
        }
    }

    public string Complete(VLoteEntry entry, VLoteDecision decision)
    {
        if (decision == VLoteDecision.Pending)
            throw new ArgumentException("A decision must be OK, Null or Hold.", nameof(decision));
        if (!_entries.Contains(entry) || entry.Decision != VLoteDecision.Pending)
            throw new InvalidOperationException("This model has already been classified.");

        entry.Decision = decision;
        SaveProgress();

        var group = _entries.Where(e => PathComparer.Equals(e.GroupPath, entry.GroupPath)).ToArray();
        if (group.Any(e => e.Decision == VLoteDecision.Pending))
            return $"Modelo marcado {decision}; pasta aguardando os outros {group.Count(e => e.Decision == VLoteDecision.Pending)} modelo(s).";

        try
        {
            var target = MoveCompletedGroup(entry.GroupPath, group);
            foreach (var item in group)
                _saved.Remove(Path.GetRelativePath(Root, item.SkelPath));
            SaveProgress();
            return $"Pasta finalizada → {target}";
        }
        catch
        {
            // Preserve the source AND allow the last item to be retried.
            entry.Decision = VLoteDecision.Pending;
            SaveProgress();
            throw;
        }
    }

    private string MoveCompletedGroup(string groupSource, VLoteEntry[] group)
    {
        if (!Directory.Exists(groupSource))
            throw new DirectoryNotFoundException(groupSource);

        // A uniform decision moves the entire original directory as-is.
        // In particular HOLD must never delete skeletons, atlases, images
        // or other files: it is a reversible manual-review bucket.
        var allOk = group.All(e => e.Decision == VLoteDecision.OK);
        var allNull = group.All(e => e.Decision == VLoteDecision.Null);
        var allHold = group.All(e => e.Decision == VLoteDecision.Hold);
        if (allOk || allNull || allHold)
        {
            var root = Path.Combine(Root, allOk ? "_Done" : allNull ? "_Null" : "_Hold");
            var dest = UniqueTarget(root, Path.GetFileName(groupSource));
            Directory.CreateDirectory(root);
            Directory.Move(groupSource, dest);
            return dest;
        }

        // Mixed decisions: stage separate directories for OK and NULL, and
        // optionally HOLD. HOLD receives the COMPLETE unmodified source tree
        // so it can be opened/re-exported later, even when other models in
        // this group were classified differently.
        var buckets = group.Select(e => e.Decision).Distinct().ToArray();
        var staged = new List<(VLoteDecision Decision, string Target, string Stage)>();
        var published = new List<string>();
        try
        {
            foreach (var decision in buckets)
            {
                var folder = decision switch
                {
                    VLoteDecision.OK => "_Done",
                    VLoteDecision.Null => "_Null",
                    VLoteDecision.Hold => "_Hold",
                    _ => throw new InvalidOperationException("Pending model in completed group.")
                };
                var target = UniqueTarget(Path.Combine(Root, folder), Path.GetFileName(groupSource));
                var stage = target + ".vlote-stage-" + Guid.NewGuid().ToString("N");
                staged.Add((decision, target, stage));
                CopyTree(groupSource, stage);

                if (decision == VLoteDecision.Hold)
                    continue; // Never alter or prune the HOLD copy.

                // OK/NULL copies contain only their matching skeletons,
                // retaining textures and atlases shared by matching models.
                foreach (var entry in group.Where(e => e.Decision != decision))
                {
                    var relative = Path.GetRelativePath(groupSource, entry.SkelPath);
                    var foreignSkel = Path.Combine(stage, relative);
                    if (File.Exists(foreignSkel))
                        File.Delete(foreignSkel);

                    var atlas = MatchingAtlas(entry.SkelPath);
                    if (atlas is not null && File.Exists(atlas) &&
                        !group.Any(other => other.Decision == decision &&
                            PathComparer.Equals(MatchingAtlas(other.SkelPath), atlas)))
                    {
                        var foreignAtlas = Path.Combine(stage, Path.GetRelativePath(groupSource, atlas));
                        if (File.Exists(foreignAtlas))
                            File.Delete(foreignAtlas);
                    }
                }
            }

            // All copies must exist before touching the source.
            foreach (var item in staged)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(item.Target)!);
                Directory.Move(item.Stage, item.Target);
                published.Add(item.Target);
            }
            Directory.Delete(groupSource, recursive: true);
            return string.Join(" + ", published) + " (pasta mista)";
        }
        catch
        {
            // An error must leave the original directory available.
            foreach (var item in staged)
                if (Directory.Exists(item.Stage))
                    Directory.Delete(item.Stage, recursive: true);
            // Do not remove already-published copies: deleting the original
            // may have failed halfway, and the published HOLD copy is the
            // recovery path. Extra copies are safer than missing assets.
            // UniqueTarget prevents overwrites on the next attempt.
            throw;
        }
    }

    private static string? MatchingAtlas(string skel)
    {
        foreach (var suffix in SpineObject.PossibleSuffixMapping)
        {
            if (skel.EndsWith(suffix.Key, StringComparison.OrdinalIgnoreCase))
                return skel[..^suffix.Key.Length] + suffix.Value;
        }
        return null;
    }

    private static string UniqueTarget(string parent, string name)
    {
        var target = Path.Combine(parent, name);
        for (var i = 1; Directory.Exists(target) || File.Exists(target); i++)
            target = Path.Combine(parent, $"{name} ({i})");
        return target;
    }

    private static void CopyTree(string source, string destination)
    {
        if (IsReparsePoint(source))
            throw new IOException("Symbolic links/junctions cannot be copied by VLote.");
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            if (IsReparsePoint(file))
                throw new IOException($"Unsafe symlink: {file}");
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), false);
        }
        foreach (var sub in Directory.EnumerateDirectories(source))
            CopyTree(sub, Path.Combine(destination, Path.GetFileName(sub)));
    }

    private void LoadProgress()
    {
        var file = Path.Combine(Root, StateName);
        if (!File.Exists(file)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file));
            if (saved is null) return;
            foreach (var item in saved)
                if (Enum.TryParse<VLoteDecision>(item.Value, true, out var value))
                    _saved[item.Key] = value;
        }
        catch (Exception ex)
        {
            throw new IOException($"Failed to read VLote progress file: {file}", ex);
        }
    }

    private void SaveProgress()
    {
        var state = _entries.Where(e => e.Decision != VLoteDecision.Pending &&
                                         File.Exists(e.SkelPath))
            .ToDictionary(e => Path.GetRelativePath(Root, e.SkelPath),
                          e => e.Decision.ToString(), PathComparer);
        var file = Path.Combine(Root, StateName);
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state,
            new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, file, true);
    }
}
