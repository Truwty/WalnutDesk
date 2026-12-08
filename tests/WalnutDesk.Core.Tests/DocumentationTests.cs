using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WalnutDesk.Core.Tests;

/// <summary>
/// Checks on the documentation as files: the documents the program and the package scripts name are there, the links between them lead somewhere, the tests they name
/// exist, the number of tests they report is the number there are, and nothing was left half written. They cannot say that a sentence is true; they can say that it points at something real, which is where a document most
/// often goes wrong when the code moves.
/// </summary>
public class DocumentationTests
{
    private static readonly string[] Required =
    {
        "README.md", "LICENSE", "NOTICE.md", "LICENSES/DEsk-MIT.txt", "Branding.props", "assets/README.md",
        "docs/INSTALLATION.md", "docs/TROUBLESHOOTING.md", "docs/WINDOWS_LIMITATIONS.md", "docs/ARCHITECTURE.md", "docs/TESTING.md",
    };

    /// <summary>Everything a Markdown file points at: its [text](target) links and pictures, and the href and src of the HTML that GitHub also shows in a README.</summary>
    private static IEnumerable<string> Targets(string file)
    {
        var prose = Prose(file);
        foreach (Match link in Regex.Matches(prose, @"\[[^\]\n]*\]\(([^)\s]+)\)")) yield return link.Groups[1].Value;
        foreach (Match attribute in Regex.Matches(prose, "\\b(?:href|src)=\"([^\"]+)\"", RegexOptions.IgnoreCase)) yield return attribute.Groups[1].Value;
    }

    private static IReadOnlyList<string> MarkdownFiles()
    {
        var files = new List<string> { "README.md", "NOTICE.md", "assets/README.md" };
        files.AddRange(Directory.GetFiles(RepositoryFiles.Path_("docs"), "*.md").Select(p => "docs/" + Path.GetFileName(p)).OrderBy(p => p, StringComparer.Ordinal));
        return files;
    }

    /// <summary>The text of a Markdown file without its fenced code blocks (examples are not claims, and may hold brackets that only look like links).</summary>
    private static string Prose(string relative)
    {
        var kept = new StringBuilder();
        var inFence = false;
        foreach (var line in RepositoryFiles.Read(relative).Split('\n'))
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal)) { inFence = !inFence; continue; }
            if (!inFence) kept.Append(line).Append('\n');
        }
        return kept.ToString();
    }

    /// <summary>The names a heading can be linked to: GitHub's form of each heading, and every anchor the file makes by hand.</summary>
    private static HashSet<string> Anchors(string relative)
    {
        var anchors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in Prose(relative).Split('\n'))
        {
            var heading = Regex.Match(line, @"^#{1,6}\s+(.*?)\s*#*\s*$");
            if (heading.Success) anchors.Add(Slug(heading.Groups[1].Value));
            foreach (Match a in Regex.Matches(line, "<a\\s+(?:id|name)=\"([^\"]+)\"")) anchors.Add(a.Groups[1].Value);
        }
        return anchors;
    }

    private static string Slug(string heading)
    {
        var slug = new StringBuilder();
        foreach (var c in heading.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == '-' || c == '_') slug.Append(c);
            else if (c == ' ') slug.Append('-');
        }
        return slug.ToString();
    }

    [Fact]
    public void The_documents_the_readme_the_notice_and_the_package_script_name_are_there()
    {
        var missing = Required.Where(p => !RepositoryFiles.Exists(p)).ToList();
        Assert.True(missing.Count == 0, "Missing: " + string.Join(", ", missing));

        // the files the package script puts beside the program (it copies only what exists, so a missing one would go unnoticed)
        var script = RepositoryFiles.Read("scripts/package.ps1");
        var list = Regex.Match(script, @"\$documents\s*=\s*@\(([^)]*)\)");
        Assert.True(list.Success, "package.ps1 no longer has a $documents list; this test needs to follow it.");
        var named = Regex.Matches(list.Groups[1].Value, "'([^']+)'").Select(m => m.Groups[1].Value.Replace('\\', '/')).ToList();
        Assert.True(named.Count >= 5, "The package script names too few documents: " + string.Join(", ", named));
        // it names files and folders (the licences and the pictures the readme shows are folders)
        foreach (var document in named) Assert.True(RepositoryFiles.Present(document), $"package.ps1 names {document}, which does not exist.");
        foreach (var essential in new[] { "LICENSE", "NOTICE.md", "LICENSES", "README.md", "docs/media" })
            Assert.True(named.Contains(essential), $"package.ps1 no longer puts {essential} beside the program.");

        // and the notice and the scripts that point at the testing guide point at one that is there
        Assert.Contains("docs\\TESTING.md", script);
        Assert.True(RepositoryFiles.Exists("docs/TESTING.md"));
    }

    [Fact]
    public void Every_link_that_points_into_the_repository_leads_to_a_file_and_to_a_heading_that_exist()
    {
        var problems = new List<string>();
        var checkedLinks = 0;
        foreach (var file in MarkdownFiles())
        {
            var folder = Path.GetDirectoryName(file)?.Replace('\\', '/') ?? "";
            foreach (var target in Targets(file))
            {
                if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) continue;
                checkedLinks++;
                var hash = target.IndexOf('#');
                var pathPart = hash < 0 ? target : target[..hash];
                var anchor = hash < 0 ? "" : target[(hash + 1)..];
                var resolved = pathPart.Length == 0 ? file : Path.GetFullPath(Path.Combine(RepositoryFiles.Root, folder, pathPart));
                var relative = pathPart.Length == 0 ? file : Path.GetRelativePath(RepositoryFiles.Root, resolved).Replace('\\', '/');
                if (!File.Exists(RepositoryFiles.Path_(relative)) && !Directory.Exists(RepositoryFiles.Path_(relative)))
                {
                    problems.Add($"{file}: the link to {target} leads nowhere");
                    continue;
                }
                if (anchor.Length > 0 && relative.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && !Anchors(relative).Contains(anchor))
                    problems.Add($"{file}: {relative} has no heading or anchor called #{anchor}");
            }
        }
        Assert.True(checkedLinks >= 15, "Only " + checkedLinks + " links were found; the test may have stopped seeing them.");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void The_pictures_and_videos_the_readme_shows_are_real_files_of_the_kind_their_names_say_and_none_is_left_unused()
    {
        var folder = RepositoryFiles.Path_("docs/media");
        Assert.True(Directory.Exists(folder), "docs/media is missing: the readme shows the pictures and videos that are kept there");
        var readme = Prose("README.md");
        var problems = new List<string>();
        var files = Directory.GetFiles(folder).OrderBy(p => p, StringComparer.Ordinal).ToList();
        Assert.True(files.Count >= 15, "Only " + files.Count + " files are in docs/media.");

        foreach (var path in files)
        {
            var name = Path.GetFileName(path);
            var bytes = File.ReadAllBytes(path);
            var extension = Path.GetExtension(path).ToLowerInvariant();
            var genuine = extension switch
            {
                ".png" => bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == (byte)'P' && bytes[2] == (byte)'N' && bytes[3] == (byte)'G',
                ".jpg" => bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
                ".gif" => bytes.Length > 6 && Encoding.ASCII.GetString(bytes, 0, 4) == "GIF8",
                ".mp4" => bytes.Length > 12 && Encoding.ASCII.GetString(bytes, 4, 4) == "ftyp",
                _ => false,
            };
            if (!genuine) problems.Add($"docs/media/{name} is not a real {extension.TrimStart('.')} file");
            if (bytes.Length < 2_000) problems.Add($"docs/media/{name} is only {bytes.Length} bytes");
            if (bytes.Length > 10_000_000) problems.Add($"docs/media/{name} is {bytes.Length / 1_000_000} MB; GitHub shows files that big badly, and its web upload takes at most 25 MB");
            if (!readme.Contains("docs/media/" + name, StringComparison.Ordinal)) problems.Add($"README.md never names docs/media/{name}");
        }

        // what the page shows: each picture it puts in is a file, and it shows enough of them
        var shown = Regex.Matches(readme, "<img\\b[^>]*\\bsrc=\"([^\"]+)\"", RegexOptions.IgnoreCase).Select(m => m.Groups[1].Value)
            .Where(s => !s.StartsWith("http", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.True(shown.Count >= 12, "The readme puts only " + shown.Count + " pictures of its own on the page.");
        foreach (var picture in shown) if (!RepositoryFiles.Exists(picture)) problems.Add($"README.md shows {picture}, which is not there");
        // every picture has words for someone who cannot see it
        foreach (Match tag in Regex.Matches(readme, "<img\\b[^>]*>", RegexOptions.IgnoreCase))
            if (!Regex.IsMatch(tag.Value, "\\balt=\"[^\"]{12,}\"", RegexOptions.IgnoreCase)) problems.Add("a picture in README.md has no description: " + tag.Value);
        // and the videos can be played
        foreach (var video in new[] { "tour", "depth", "corner" })
            if (!readme.Contains($"href=\"docs/media/{video}.mp4\"", StringComparison.Ordinal)) problems.Add($"README.md does not link the {video} video");

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void DEsks_licence_notice_is_kept_word_for_word_and_goes_with_every_package()
    {
        Assert.True(RepositoryFiles.Exists("LICENSES/DEsk-MIT.txt"), "LICENSES/DEsk-MIT.txt is missing");
        var licence = RepositoryFiles.Read("LICENSES/DEsk-MIT.txt").Replace("\r\n", "\n").Trim();
        Assert.StartsWith("MIT License", licence);
        Assert.Contains("Copyright (c) 2026 The DEsk authors", licence);
        Assert.Contains("Permission is hereby granted, free of charge", licence);
        Assert.Contains("The above copyright notice and this permission notice shall be included in all", licence);
        Assert.Contains("THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND", licence);

        // the notice repeats it, so that it can be read without opening another file
        Assert.True(RepositoryFiles.Read("NOTICE.md").Replace("\r\n", "\n").Contains(licence, StringComparison.Ordinal), "NOTICE.md no longer holds the licence text of LICENSES/DEsk-MIT.txt, word for word");

        // the pages that credit DEsk say who it is by, where it is, and where its licence is kept
        foreach (var file in new[] { "README.md", "NOTICE.md" })
        {
            var text = RepositoryFiles.Read(file);
            Assert.Contains("github.com/fyzugx/DEsk", text);
            Assert.Contains("LICENSES/DEsk-MIT.txt", text);
            Assert.Contains("The DEsk authors", text);
        }

        // every package the scripts make carries it: the zips of package.ps1, the installer's folder, and the test build
        Assert.Contains("'LICENSES'", RepositoryFiles.Read("scripts/package.ps1"));
        Assert.Contains("recursesubdirs", RepositoryFiles.Read("installer/WalnutDesk.iss"));
        var testBuild = RepositoryFiles.Read("tools/WalnutDesk.Launcher/make-test-build.sh");
        Assert.Contains("LICENSES/DEsk-MIT.txt", testBuild);
        Assert.Contains("LICENSES", RepositoryFiles.Read("tools/WalnutDesk.Launcher/READ-ME-FIRST.txt.in"));

        // and the check that nothing of DEsk's was copied in is there to be run again
        Assert.True(RepositoryFiles.Exists("tools/audit-desk-notice.py"));
    }

    [Fact]
    public void Every_test_the_documents_name_exists()
    {
        var classes = new HashSet<string>(StringComparer.Ordinal);
        var methods = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(RepositoryFiles.Path_("tests"), "*.cs", SearchOption.AllDirectories))
        {
            var normalised = file.Replace('\\', '/');
            if (normalised.Contains("/obj/") || normalised.Contains("/bin/")) continue;
            var text = File.ReadAllText(file);
            var declared = Regex.Matches(text, @"(?m)^(?:public |internal )?(?:sealed |static )?class (\w+)").ToList();
            for (var i = 0; i < declared.Count; i++)
            {
                var name = declared[i].Groups[1].Value;
                classes.Add(name);
                var end = i + 1 < declared.Count ? declared[i + 1].Index : text.Length;
                if (!methods.TryGetValue(name, out var set)) methods[name] = set = new HashSet<string>(StringComparer.Ordinal);
                foreach (Match m in Regex.Matches(text[declared[i].Index..end], @"public (?:async )?(?:void|Task) (\w+)\(")) set.Add(m.Groups[1].Value);
            }
        }
        var everyMethod = new HashSet<string>(methods.Values.SelectMany(s => s), StringComparer.Ordinal);

        var problems = new List<string>();
        var named = 0;
        foreach (var file in MarkdownFiles())
        {
            var prose = Prose(file);

            // Class.Method, however it is set in type
            var qualifiedSeen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(prose, @"\b([A-Z][A-Za-z0-9]*)\.([A-Z][a-z][A-Za-z0-9]*(?:_[A-Za-z0-9]+){2,})\b"))
            {
                named++;
                var (cls, method) = (m.Groups[1].Value, m.Groups[2].Value);
                qualifiedSeen.Add(method);
                if (!methods.TryGetValue(cls, out var own)) problems.Add($"{file}: {cls} (in {m.Value}) is not a class in tests\\");
                else if (!own.Contains(method)) problems.Add($"{file}: {cls} has no test called {method}");
            }

            // a test named on its own (after a class was named earlier in the sentence, or after an ellipsis)
            foreach (Match m in Regex.Matches(prose, @"\b[A-Z][a-z][A-Za-z0-9]*(?:_[A-Za-z0-9]+){3,}\b"))
            {
                if (qualifiedSeen.Contains(m.Value)) continue;
                named++;
                if (!everyMethod.Contains(m.Value)) problems.Add($"{file}: no test is called {m.Value}");
            }

            // a class named in code type: it must be a class that is there
            foreach (Match token in Regex.Matches(prose, @"`([A-Z][A-Za-z0-9]*Tests)`"))
            {
                named++;
                if (!classes.Contains(token.Groups[1].Value)) problems.Add($"{file}: {token.Groups[1].Value} is not a test class (a file name is not a class name)");
            }
        }
        Assert.True(named >= 60, "Only " + named + " test names were found in the documents; the test may have stopped seeing them.");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void No_document_has_a_placeholder_or_a_marker_left_in_it()
    {
        var problems = new List<string>();
        foreach (var file in MarkdownFiles())
        {
            var text = RepositoryFiles.Read(file);
            foreach (var marker in new[] { "@@", "{{", "}}", "TBD", "FIXME", "lorem ipsum", "<fill", "[insert", "(insert" })
                if (text.Contains(marker, StringComparison.OrdinalIgnoreCase)) problems.Add($"{file} contains {marker}");
            if (text.Length < 400) problems.Add($"{file} is only {text.Length} characters long");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void The_number_of_tests_the_documents_report_is_the_number_of_tests_there_are()
    {
        // counted the way the runners count: a [Fact] is one test, and a [Theory] is one test for each of its [InlineData] rows
        static int Count(string project)
        {
            var total = 0;
            foreach (var file in Directory.GetFiles(RepositoryFiles.Path_("tests/" + project), "*.cs", SearchOption.AllDirectories))
            {
                var normalised = file.Replace('\\', '/');
                if (normalised.Contains("/obj/") || normalised.Contains("/bin/")) continue;
                var text = File.ReadAllText(file);
                total += Regex.Matches(text, @"(?m)^\s*\[Fact[\](]").Count + Regex.Matches(text, @"(?m)^\s*\[InlineData\(").Count;
            }
            return total;
        }

        var actual = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Core"] = Count("WalnutDesk.Core.Tests"),
            ["Integration"] = Count("WalnutDesk.Integration.Tests"),
            ["WindowsInterop"] = Count("WalnutDesk.WindowsInterop.Tests"),
        };
        Assert.True(actual.Values.All(n => n >= 20) && actual.Values.Sum() >= 1000, "Too few tests were counted (" + string.Join(", ", actual.Select(p => p.Key + " " + p.Value)) + "); the test may have stopped seeing them.");

        var problems = new List<string>();
        static int Number(string text) => int.Parse(text.Replace(",", ""), CultureInfo.InvariantCulture);

        // the testing guide: one row for each test project, and the total
        var guide = RepositoryFiles.Read("docs/TESTING.md");
        var rows = Regex.Matches(guide, @"(?m)^\|\s*`tests/WalnutDesk\.(Core|Integration|WindowsInterop)\.Tests`.*\|\s*([\d,]+)\s*\|\s*$");
        if (rows.Count != 3) problems.Add($"docs/TESTING.md has {rows.Count} rows that give a number of tests; there should be one for each of the three test projects");
        foreach (Match row in rows)
            if (Number(row.Groups[2].Value) != actual[row.Groups[1].Value]) problems.Add($"docs/TESTING.md says {row.Groups[1].Value}.Tests has {Number(row.Groups[2].Value)} tests; there are {actual[row.Groups[1].Value]}");
        var total = Regex.Match(guide, @"Total: \*\*([\d,]+)\*\* tests");
        if (!total.Success) problems.Add("docs/TESTING.md no longer gives a total in the form \"Total: **N** tests\"");
        else if (Number(total.Groups[1].Value) != actual.Values.Sum()) problems.Add($"docs/TESTING.md gives a total of {Number(total.Groups[1].Value)} tests; there are {actual.Values.Sum()}");

        // the front page: "N automated tests" is the total, to the test
        var front = Regex.Match(RepositoryFiles.Read("README.md"), @"([\d,]+) automated tests");
        if (!front.Success) problems.Add("README.md no longer says how many automated tests there are, in the form \"N automated tests\"");
        else if (Number(front.Groups[1].Value) != actual.Values.Sum()) problems.Add($"README.md says there are {Number(front.Groups[1].Value)} automated tests; there are {actual.Values.Sum()}");

        // the verification matrix in the architecture document: what ran, and how many passed
        var matrix = RepositoryFiles.Read("docs/ARCHITECTURE.md");
        var results = Regex.Matches(matrix, @"(?m)^\|\s*`(Core|Integration|WindowsInterop)\.Tests`[^|]*\|[^|]*\|\s*(\d+) passed, 0 failed");
        if (results.Count != 3) problems.Add($"docs/ARCHITECTURE.md has {results.Count} rows that give a result for a test project; there should be three");
        foreach (Match result in results)
            if (Number(result.Groups[2].Value) != actual[result.Groups[1].Value]) problems.Add($"docs/ARCHITECTURE.md says {result.Groups[1].Value}.Tests had {Number(result.Groups[2].Value)} tests pass; there are {actual[result.Groups[1].Value]}");

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void The_documents_that_claim_what_was_run_say_that_nothing_was_run_on_Windows()
    {
        // a document that reports results must not read as if they came from Windows
        foreach (var file in new[] { "README.md", "docs/TESTING.md", "docs/ARCHITECTURE.md", "docs/TROUBLESHOOTING.md" })
        {
            var text = RepositoryFiles.Read(file);
            Assert.True(
                Regex.IsMatch(text, @"never (?:been )?run on Windows|has not been run on Windows|ever been run on Windows|not run on Windows|Did not run|What never ran|not been executed|no Windows machine", RegexOptions.IgnoreCase),
                $"{file} reports results but does not say that nothing was run on Windows.");
        }
        // and none of them says a thing was tested "on Windows" without the word "not" or "never" nearby
        foreach (var file in MarkdownFiles())
        {
            foreach (var line in RepositoryFiles.Read(file).Split('\n'))
            {
                if (!Regex.IsMatch(line, @"tested on Windows|tests? passed on Windows|verified on Windows|works on Windows", RegexOptions.IgnoreCase)) continue;
                Assert.True(Regex.IsMatch(line, @"\b(?:not|never|nor|no|unverified|until|if|has not|have not)\b", RegexOptions.IgnoreCase), $"{file}: \"{line.Trim()}\" reads as a claim that something was tested on Windows.");
            }
        }
    }
}
