using System.IO.Compression;
using System.Text.Json.Nodes;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Engine.Actions;
using MixonTweaks.Core.Platform;
using Xunit;

namespace MixonTweaks.Tests;

public sealed class RestoreSystemTests
{
    private const string Key = @"Software\MixonRestore";

    private static TweakDefinition Tweak(string id, params TweakAction[] actions) => new()
    {
        Id = id,
        Name = id,
        Description = "test",
        Category = TweakCategory.Privacy,
        Group = "Test",
        Actions = actions,
    };

    private static RegistryValueAction Reg(string name, long value) => new(RegHive.CurrentUser, Key, name, RegValue.DWord(value), RegValue.DWord(99));

    private static RegValue? Get(TestRig rig, string name) => rig.Registry.GetValue(RegHive.CurrentUser, Key, name);

    [Fact]
    public async Task ApplyRecordsTheOriginalOnceAndRevertRestoresTheExactPreviousValue()
    {
        var a = Tweak("a", Reg("V", 1));
        using var rig = new TestRig(new[] { a });
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "V", RegValue.DWord(7));

        await rig.Engine.ApplyAsync(a, default);
        Assert.Equal(RegValue.DWord(1), Get(rig, "V"));
        var original = rig.Engine.Original.Find(a.Actions[0].Signature);
        Assert.NotNull(original);
        Assert.Contains("7", original!.Summary, StringComparison.Ordinal);
        Assert.Contains(a.Actions[0].Signature, rig.Engine.Original.Touched);

        // A second apply must not replace the recorded original with the applied value.
        await rig.Engine.ApplyAsync(a, default);
        Assert.Contains("7", rig.Engine.Original.Find(a.Actions[0].Signature)!.Summary, StringComparison.Ordinal);

        var result = await rig.Engine.RevertAsync(a, default);
        Assert.Equal(OperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(RegValue.DWord(7), Get(rig, "V"));
        Assert.Empty(result.NotStuck);
        Assert.True(File.Exists(rig.Engine.Original.FilePath));
    }

    [Fact]
    public async Task RevertDeletesAValueThatDidNotExistInsteadOfWritingADefault()
    {
        var a = Tweak("a", Reg("Missing", 1));
        using var rig = new TestRig(new[] { a });
        await rig.Engine.ApplyAsync(a, default);
        await rig.Engine.RevertAsync(a, default);
        Assert.Null(Get(rig, "Missing"));
        Assert.False(rig.Registry.KeyExists(RegHive.CurrentUser, Key));
    }

    [Fact]
    public async Task RevertWithoutBackupUsesTheRecordedOriginalState()
    {
        var a = Tweak("a", Reg("V", 1));
        using var rig = new TestRig(new[] { a });
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "V", RegValue.DWord(3));
        await rig.Engine.CaptureOriginalStateAsync(null, default);
        Assert.True(rig.Engine.Original.IsComplete);

        // Changed by something else (another tool, or an older build whose backups were lost).
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "V", RegValue.DWord(1));
        var result = await rig.Engine.RevertAsync(a, default);
        Assert.Equal(OperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(RegValue.DWord(3), Get(rig, "V"));
    }

    [Fact]
    public async Task RevertReportsWhenTheOriginalWasAlreadyTheAppliedValue()
    {
        var a = Tweak("a", Reg("V", 1));
        using var rig = new TestRig(new[] { a });
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "V", RegValue.DWord(1));
        await rig.Engine.CaptureOriginalStateAsync(null, default);

        var result = await rig.Engine.RevertAsync(a, default);
        Assert.Equal(OperationOutcome.Skipped, result.Outcome);
        Assert.Equal(RegValue.DWord(1), Get(rig, "V"));
    }

    [Fact]
    public async Task OriginalStateCaptureUsesOlderBackupsFirstAndNeverReplacesEntries()
    {
        var a = Tweak("a", Reg("V", 1));
        var b = Tweak("b", Reg("W", 1));
        using var rig = new TestRig(new[] { a, b });
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "V", RegValue.DWord(5));
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "W", RegValue.DWord(6));

        // Simulates a backup written by an older build before original-state.json existed.
        rig.Backups.Save(new TweakBackup
        {
            TweakId = "a",
            TweakName = "a",
            CreatedUtc = DateTime.UtcNow.AddDays(-3),
            OsBuild = 19045,
            Actions = { await a.Actions[0].CaptureAsync(rig.Context()) },
        });
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "V", RegValue.DWord(1));

        await rig.Engine.CaptureOriginalStateAsync(null, default);
        Assert.Contains("5", rig.Engine.Original.Find(a.Actions[0].Signature)!.Summary, StringComparison.Ordinal);
        Assert.Contains("6", rig.Engine.Original.Find(b.Actions[0].Signature)!.Summary, StringComparison.Ordinal);

        rig.Registry.SetValue(RegHive.CurrentUser, Key, "W", RegValue.DWord(8));
        await rig.Engine.CaptureOriginalStateAsync(null, default);
        Assert.Contains("6", rig.Engine.Original.Find(b.Actions[0].Signature)!.Summary, StringComparison.Ordinal);

        var reloaded = new OriginalStateStore(rig.Backups.Directory, rig.Log);
        Assert.True(reloaded.IsComplete);
        Assert.Contains("6", reloaded.Find(b.Actions[0].Signature)!.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RestoreOriginalStateWorksEvenWhenPerTweakBackupsAreGone()
    {
        var a = Tweak("a", Reg("V", 1), Reg("Missing", 1));
        var untouched = Tweak("u", Reg("U", 1));
        using var rig = new TestRig(new[] { a, untouched });
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "V", RegValue.DWord(2));
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "U", RegValue.DWord(4));
        await rig.Engine.CaptureOriginalStateAsync(null, default);
        await rig.Engine.ApplyAsync(a, default);

        // The user changes a setting MixonTweaks never touched; restoring the original must leave it alone.
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "U", RegValue.DWord(9));
        rig.Backups.Remove("a");

        var results = await rig.Engine.RestoreTouchedOriginalsAsync(default);
        Assert.All(results, r => Assert.Equal(OperationOutcome.Succeeded, r.Outcome));
        Assert.Equal(RegValue.DWord(2), Get(rig, "V"));
        Assert.Null(Get(rig, "Missing"));
        Assert.Equal(RegValue.DWord(9), Get(rig, "U"));
        Assert.Empty(await rig.Engine.CompareWithOriginalAsync(true, default));
    }

    [Fact]
    public async Task InterruptedApplyBatchIsRolledBackOnTheNextStart()
    {
        var a = Tweak("a", Reg("A", 1));
        var b = Tweak("b", Reg("B", 1));
        var c = Tweak("c", Reg("C", 1));
        using var rig = new TestRig(new[] { a, b, c });
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "A", RegValue.DWord(10));
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "B", RegValue.DWord(20));

        // Batch a, b, c: a finished, b was being applied when the PC lost power.
        var journal = rig.Backups.Journal;
        var record = journal.Begin(BatchKind.Apply, new[] { "a", "b", "c" });
        journal.Starting(record, "a");
        await rig.Engine.ApplyAsync(a, default);
        journal.Finished(record, "a", true);
        journal.Starting(record, "b");
        await rig.Engine.ApplyAsync(b, default);

        // Next start: a new store reads the journal from disk.
        var store = new BackupStore(rig.Backups.Directory, rig.Log);
        Assert.NotNull(store.Journal.Interrupted);
        Assert.Equal("b", store.Journal.Interrupted!.Current);
        var engine = new TweakEngine(rig.Platform, store, new[] { a, b, c }, rig.Profile, rig.Options, rig.Log);
        var runner = new BatchRunner(engine, rig.Log);

        var summary = await runner.RecoverAsync(true, null, default);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(RegValue.DWord(10), Get(rig, "A"));
        Assert.Equal(RegValue.DWord(20), Get(rig, "B"));
        Assert.Null(Get(rig, "C"));
        Assert.Null(store.Journal.Interrupted);
        // The roll back ran as its own journaled revert batch, which finished.
        var last = new BatchJournal(store.Directory, rig.Log).Last!;
        Assert.Equal(BatchKind.Revert, last.Kind);
        Assert.Equal(JournalState.Completed, last.State);
        Assert.Equal(new[] { "a" }, last.Completed);
    }

    [Fact]
    public async Task InterruptedApplyBatchCanBeFinishedInstead()
    {
        var a = Tweak("a", Reg("A", 1));
        var b = Tweak("b", Reg("B", 1));
        var c = Tweak("c", Reg("C", 1));
        using var rig = new TestRig(new[] { a, b, c });
        var journal = rig.Backups.Journal;
        var record = journal.Begin(BatchKind.Apply, new[] { "a", "b", "c" });
        await rig.Engine.ApplyAsync(a, default);
        journal.Finished(record, "a", true);
        journal.Starting(record, "b");

        var summary = await rig.Batch().RecoverAsync(false, null, default);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(RegValue.DWord(1), Get(rig, "A"));
        Assert.Null(Get(rig, "B"));
        Assert.Equal(RegValue.DWord(1), Get(rig, "C"));
    }

    [Fact]
    public async Task RevertLastBatchListsTheTweaksOfTheLastApply()
    {
        var a = Tweak("a", Reg("A", 1));
        var b = Tweak("b", Reg("B", 1));
        using var rig = new TestRig(new[] { a, b });
        var runner = rig.Batch();
        await runner.RunAsync(new[] { a, b }, BatchKind.Apply, null, default);
        Assert.Equal(new[] { "b", "a" }, runner.LastBatchToRevert().Select(t => t.Id));

        await runner.RunAsync(runner.LastBatchToRevert(), BatchKind.Revert, null, default);
        Assert.Null(Get(rig, "A"));
        Assert.Empty(runner.LastBatchToRevert());
    }

    [Fact]
    public async Task DryRunChangesNothingAndWritesNoBackup()
    {
        var a = Tweak("a", Reg("V", 1));
        using var rig = new TestRig(new[] { a });
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "V", RegValue.DWord(4));
        rig.Options.DryRun = true;

        var summary = await rig.Batch().RunAsync(new[] { a }, BatchKind.Apply, null, default);
        var result = Assert.Single(summary.Results);
        Assert.Equal(OperationOutcome.Skipped, result.Outcome);
        Assert.Single(result.Planned);
        Assert.Equal(RegValue.DWord(4), Get(rig, "V"));
        Assert.False(rig.Backups.Has("a"));
        Assert.Null(rig.Backups.Journal.Last);
        Assert.Equal(0, rig.Engine.Original.Count);

        rig.Options.DryRun = false;
        await rig.Engine.ApplyAsync(a, default);
        rig.Options.DryRun = true;
        var revert = await rig.Engine.RevertAsync(a, default);
        Assert.Single(revert.Planned);
        Assert.Equal(RegValue.DWord(1), Get(rig, "V"));
        Assert.True(rig.Backups.Has("a"));
    }

    [Fact]
    public async Task SettingsThatDoNotStickAreReported()
    {
        var stubborn = new CustomAction
        {
            Key = "stubborn",
            Label = "Test",
            Description = "A setting that a policy keeps resetting",
            RevertDescription = "-",
            Detect = _ => Task.FromResult(ActionState.NotApplied),
            Capture = _ => Task.FromResult(("stubborn: off", new JsonObject { ["on"] = false })),
            Apply = _ => Task.CompletedTask,
            Restore = (_, _) => Task.CompletedTask,
            Default = _ => Task.CompletedTask,
        };
        var a = Tweak("a", Reg("V", 1), stubborn);
        using var rig = new TestRig(new[] { a });
        var result = await rig.Engine.ApplyAsync(a, default);
        Assert.Equal(OperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(new[] { stubborn.Describe() }, result.NotStuck);
        Assert.Contains("did not stick", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BackupsInTheOldFormatAreStillRead()
    {
        var v1 = JsonNode.Parse("""
            {"tweakId":"old","tweakName":"Old","createdUtc":"2026-01-02T03:04:05.0000000Z","osBuild":19045,
             "actions":[{"signature":"reg|currentuser|software\\x|v","summary":"V = 1","data":{"existed":true,"value":{"kind":"DWord","number":1}}}]}
            """)!;
        var backup = TweakBackup.FromJson(v1);
        Assert.Equal("old", backup.TweakId);
        Assert.Single(backup.Actions);
        Assert.Equal(TweakBackup.FormatVersion, backup.ToJson()["formatVersion"]!.GetValue<int>());

        var roundTrip = TweakBackup.FromJson(JsonNode.Parse(backup.ToJson().ToJsonString())!);
        Assert.Equal(backup.CreatedUtc, roundTrip.CreatedUtc);
        Assert.Equal(backup.Actions[0].Data.ToJsonString(), roundTrip.Actions[0].Data.ToJsonString());

        var future = JsonNode.Parse("""{"formatVersion":99,"tweakId":"x","createdUtc":"2026-01-02T03:04:05Z","actions":[]}""")!;
        Assert.Throws<FormatException>(() => TweakBackup.FromJson(future));
    }

    [Fact]
    public async Task BackupsCanBeExportedAndImportedIntoAFreshInstallation()
    {
        var a = Tweak("a", Reg("V", 1));
        using var rig = new TestRig(new[] { a });
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "V", RegValue.DWord(6));
        await rig.Engine.ApplyAsync(a, default);
        var zip = Path.Combine(rig.Root, "backup.zip");
        Assert.True(BackupArchive.Export(rig.Backups.Directory, zip, 22631) >= 2);

        var freshDir = Path.Combine(rig.Root, "Fresh");
        var fresh = new BackupStore(freshDir, rig.Log);
        var imported = BackupArchive.Import(zip, freshDir, fresh.Original);
        fresh.Reload();
        Assert.True(imported.Added >= 1);
        Assert.True(imported.OriginalEntries >= 1);
        Assert.True(fresh.Has("a"));

        var engine = new TweakEngine(rig.Platform, fresh, new[] { a }, rig.Profile, rig.Options, rig.Log);
        await engine.RevertAsync(a, default);
        Assert.Equal(RegValue.DWord(6), Get(rig, "V"));
    }

    [Fact]
    public async Task ImportKeepsTheOlderOriginalAndRejectsForeignOrUnsafeFiles()
    {
        var a = Tweak("a", Reg("V", 1));
        using var rig = new TestRig(new[] { a });
        rig.Registry.SetValue(RegHive.CurrentUser, Key, "V", RegValue.DWord(6));
        await rig.Engine.ApplyAsync(a, default);
        var zip = Path.Combine(rig.Root, "old.zip");
        BackupArchive.Export(rig.Backups.Directory, zip, 22631);

        // A newer backup of the same tweak exists in the target: the imported, older one wins.
        var target = Path.Combine(rig.Root, "Target");
        var store = new BackupStore(target, rig.Log);
        store.Save(new TweakBackup { TweakId = "a", TweakName = "a", CreatedUtc = DateTime.UtcNow.AddDays(1), OsBuild = 22631 });
        var result = BackupArchive.Import(zip, target, store.Original);
        Assert.Equal(1, result.Replaced);
        store.Reload();
        Assert.Single(store.Get("a")!.Actions);

        var foreign = Path.Combine(rig.Root, "foreign.zip");
        using (var archive = ZipFile.Open(foreign, ZipArchiveMode.Create))
        {
            archive.CreateEntry("something.json");
        }

        Assert.Throws<InvalidDataException>(() => BackupArchive.Import(foreign, target, store.Original));

        var unsafeZip = Path.Combine(rig.Root, "unsafe.zip");
        using (var archive = ZipFile.Open(unsafeZip, ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open()))
            {
                writer.Write("""{"app":"MixonTweaks","formatVersion":1}""");
            }

            archive.CreateEntry("../../evil.txt");
        }

        Assert.Throws<InvalidDataException>(() => BackupArchive.Import(unsafeZip, target, store.Original));
        Assert.False(File.Exists(Path.Combine(rig.Root, "evil.txt")));
    }

    [Fact]
    public void ADamagedOriginalStateFileIsKeptAndNotOverwritten()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mixontweaks-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, OriginalStateStore.FileName), "{ not json");
            var log = new Core.Logging.MemoryLogger();
            var store = new OriginalStateStore(dir, log);
            Assert.Equal(0, store.Count);
            Assert.Single(Directory.GetFiles(dir, OriginalStateStore.FileName + ".damaged-*"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
