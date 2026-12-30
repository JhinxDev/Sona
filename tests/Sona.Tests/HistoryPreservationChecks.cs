using Sona.Core;

internal static class HistoryPreservationChecks
{
    public static void Run(Action<bool, string> check)
    {
        var directory = Path.Combine(Path.GetTempPath(), "sona-history-preservation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "saved-drafts.json");
        var draft = new HistoryItem(Guid.NewGuid(), DateTimeOffset.Now, "Synthetic original", "Keep this synthetic draft", Saved: true);
        try
        {
            foreach (var damaged in new[]
            {
                "{damaged after load", "null", "{\"unexpected\":true}", "[null]",
                System.Text.Json.JsonSerializer.Serialize(new[] { draft with { Id = Guid.Empty } }),
                System.Text.Json.JsonSerializer.Serialize(new[] { draft with { Draft = "" } })
            })
            {
                File.Delete(path);
                HistoryStore.Save(path, [draft]);
                var loaded = HistoryStore.Load(path);
                File.WriteAllText(path, damaged);
                var before = File.ReadAllBytes(path);
                var refused = false;
                try { HistoryStore.Save(path, loaded); }
                catch (IOException) { refused = true; }
                check(refused && File.ReadAllBytes(path).SequenceEqual(before), "A history save preserves an existing file damaged after startup: " + damaged[..Math.Min(12, damaged.Length)]);
                check(loaded.Single() == draft && Directory.GetFiles(directory, "*.tmp").Length == 0, "A refused history save retains session records and removes its temporary file");
            }
            File.Delete(path);
            using (var oversized = File.Create(path)) oversized.SetLength(16L * 1024 * 1024 + 1);
            var refusedSize = false;
            try { HistoryStore.Save(path, [draft]); }
            catch (IOException) { refusedSize = true; }
            check(refusedSize && new FileInfo(path).Length == 16L * 1024 * 1024 + 1, "Saving cannot replace an oversized existing history file");
            File.Delete(path);
            HistoryStore.Save(path, [draft]);
            var updated = draft with { Draft = "An intentional synthetic correction" };
            HistoryStore.Save(path, [updated]);
            check(HistoryStore.Load(path).Single() == updated, "An intact history file still accepts an intentional update");
            using (var held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Exception? failure = null;
                try { HistoryStore.Save(path, [draft]); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failure = ex; }
                check(failure != null && failure is not HistoryUnreadableException, "A briefly locked history file is a failed write, not a broken file");
            }
            using (var reading = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Exception? failure = null;
                try { HistoryStore.Save(path, [draft]); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failure = ex; }
                check(failure != null && failure is not HistoryUnreadableException, "A refused replacement is a failed write, not a broken file");
            }
            HistoryStore.Save(path, [draft]);
            check(HistoryStore.Load(path).Single() == draft, "The same records save once the lock is released");
            var whole = File.ReadAllBytes(path);
            File.WriteAllText(path, "{broken");
            var broken = false;
            try { HistoryStore.Save(path, [draft]); } catch (HistoryUnreadableException) { broken = true; }
            check(broken, "A broken history file is reported as one, so saving can stop");
            File.WriteAllBytes(path, whole);
            HistoryStore.Save(path, [updated]);
            var longDraft = draft with { Original = new string('a', 24000), Draft = new string('b', 24100), Generated = new string('c', 24100) };
            HistoryStore.Save(path, [longDraft]);
            check(HistoryStore.Load(path).SequenceEqual([longDraft]), "History reloads the full long recognition result and formatted draft");
            var priorBytes = File.ReadAllBytes(path);
            var denseText = new string('語', DraftLimits.MaximumCharacters);
            var oversizedHistory = Enumerable.Range(0, HistoryStore.Capacity)
                .Select(_ => longDraft with { Id = Guid.NewGuid(), Original = denseText, Draft = denseText, Generated = denseText });
            var refusedBudget = false;
            try { HistoryStore.Save(path, oversizedHistory); }
            catch (IOException ex) when (ex.Message.Contains("16 MiB", StringComparison.Ordinal)) { refusedBudget = true; }
            check(refusedBudget && File.ReadAllBytes(path).SequenceEqual(priorBytes), "Oversized UTF-8 history cannot replace a readable file");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(directory)) File.Delete(file);
            Directory.Delete(directory);
        }
    }
}
