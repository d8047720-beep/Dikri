using ListAgent;

var fixture = Directory.CreateTempSubdirectory("dikri-checks-");
var root = Directory.CreateDirectory(Path.Combine(fixture.FullName, "workspace")).FullName;
var storage = Directory.CreateDirectory(Path.Combine(fixture.FullName, "state")).FullName;
var checks = 0;

void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    ++checks;
    Console.WriteLine("OK " + message);
}

void Reject<T>(Action action, string message) where T : Exception
{
    try { action(); }
    catch (T) { Check(true, message); return; }
    Check(false, message);
}

string Write(string relative, string text = "sample")
{
    var file = Path.Combine(root, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllText(file, text);
    return Path.GetFullPath(file);
}

try
{
    var primary = Write("src/Widget.cs", "first version");
    Write("docs/Widget.md");
    Write("src/other.txt", "Widget");
    Write(".git/Widget.txt");
    Write("src/obj/Widget.txt");
    Write(".env.Widget", "synthetic placeholder");
    var outside = Path.Combine(fixture.FullName, "unrelated.txt");
    File.WriteAllText(outside, "outside fixture");

    var files = new FileService(root, storage);
    Check(files.Resolve("src/Widget.cs") == primary && files.Relative(primary) == "src/Widget.cs",
        "workspace paths round-trip as relative paths");
    Reject<IOException>(() => files.Resolve(outside), "path to an unrelated file is rejected");
    Reject<IOException>(() => files.Resolve(".env.Widget"), "protected file is not addressable");
    Check(files.List("").All(entry => entry.Name != ".git" && entry.Name != ".env.Widget"),
        "protected entries are omitted from workspace listings");
    var delta = files.Prepare("src/Widget.cs", "proposed text", files.Read("src/Widget.cs").Hash);
    Check(File.ReadAllText(primary) == "first version", "preparing a change leaves the file untouched");
    File.WriteAllText(primary, "newer version");
    Reject<IOException>(() => files.Apply(Guid.NewGuid(), delta), "stale prepared write is rejected");
    Check(File.ReadAllText(primary) == "newer version", "rejection leaves the newer contents intact");

    var readOnly = new AgentOptions { Mode = "readonly" };
    Check(readOnly.Permits("find_project_files") && !readOnly.Permits("run_command") &&
          !readOnly.Permits("write_file") && !readOnly.Permits("edit_file"),
        "read-only mode permits path lookup but not commands or edits");

    var expected = new[] { "docs/Widget.md", "src/Widget.cs" };
    var exact = ProjectFileSearch.Scan(root, "wIdGeT", expected.Length);
    Check(exact.Paths.SequenceEqual(expected),
        "search is case-insensitive, matches paths only and omits protected files and artifacts");
    Check(!exact.Truncated && exact.Scanned >= exact.Paths.Count,
        "search does not mark an exact result count as truncated");
    Check(ProjectFileSearch.Find(root, @"src\widget").SequenceEqual(new[] { "src/Widget.cs" }),
        "search accepts Windows path separators and returns normalized paths");
    var limited = ProjectFileSearch.Scan(root, "widget", 1);
    Check(limited.Truncated && limited.Paths.Count == 1 && expected.Contains(limited.Paths[0]),
        "search marks results as truncated when a match is omitted");
    for (var index = 0; index < 120; index++) Write($"many/case-{index:000}.txt");
    Check(ProjectFileSearch.Find(root, "case-", 999).Count == 100,
        "search never returns more than the maximum number of results");
    Check(ProjectFileSearch.Find(root, " ").Count == 0, "blank query returns no results");
    Check(ProjectFileSearch.Find(root, "fixture-does-not-exist").Count == 0,
        "search returns no results for an absent path");
    Reject<IOException>(() => ProjectFileSearch.Find(Path.Combine(root, ".git"), "widget"),
        "a protected directory cannot be selected as the search root");
    Reject<ArgumentException>(() => ProjectFileSearch.Find(root, new string('x', 241)),
        "search rejects queries exceeding the query budget");
    var linked = false;
    try
    {
        Directory.CreateSymbolicLink(Path.Combine(root, "widget-alias"), Path.Combine(root, "src"));
        linked = true;
    }
    catch (Exception ex) when (OperatingSystem.IsWindows() && ex is IOException or UnauthorizedAccessException)
    {
        Console.WriteLine("SKIP directory link check (the Windows account cannot create a symlink)");
    }
    if (linked)
        Check(ProjectFileSearch.Find(root, "widget-alias").Count == 0,
            "search does not traverse a directory link");
    using var canceled = new CancellationTokenSource();
    canceled.Cancel();
    Reject<OperationCanceledException>(() => ProjectFileSearch.Find(root, "widget", 50, canceled.Token),
        "search honors a canceled token");
    var shortLog = new CommandOutput(keepTail: true);
    shortLog.Append("first");
    shortLog.Append(" second");
    Check(shortLog.ToString() == "first second" && !shortLog.Truncated, "short command output is preserved verbatim");
    var longLog = new CommandOutput(keepTail: true);
    longLog.Append("build start");
    longLog.Append(new string('x', 30_000));
    longLog.Append("test summary");
    var output = longLog.ToString();
    Check(longLog.Truncated && output.Length <= 16_000 && output.StartsWith("build start") &&
          output.EndsWith("test summary") && output.Contains("пропущена"),
        "long command output includes both start and final summary with an omission marker");
    var structuredLog = new CommandOutput(keepTail: false);
    structuredLog.Append(new string('x', 20_000));
    structuredLog.Append("unread suffix");
    Check(structuredLog.Truncated && structuredLog.ToString() == new string('x', 16_000),
        "structured process output retains its existing prefix-only format");
    if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("DIKRI_ONEDRIVE_TEST_ROOT") is string cloudRoot)
    {
        Check(ProjectFileSearch.Find(cloudRoot, "README.md").Contains("README.md"),
            "path lookup works in the existing OneDrive workspace without reading contents");
    }
    Console.WriteLine($"Passed {checks} portable checks.");
}
finally { fixture.Delete(recursive: true); }
