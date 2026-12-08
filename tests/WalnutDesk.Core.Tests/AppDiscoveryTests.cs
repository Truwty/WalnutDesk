using WalnutDesk.Components.Apps;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

/// <summary>The binders on the bookshelf, in the order and under the names the brief lists, and how a name is turned into one of them.</summary>
public class AppCategoryTests
{
    [Fact]
    public void The_nine_binders_are_the_ones_in_the_brief_in_the_same_order()
    {
        var titles = AppCategories.InShelfOrder.Select(AppCategories.Title).ToArray();
        Assert.Equal(new[] { "Accessories", "Development", "Internet", "Multimedia", "Productivity", "System Tools", "Utilities", "Games", "Other" }, titles);
    }

    [Theory]
    [InlineData("Accessories", AppCategory.Accessories)]
    [InlineData("development", AppCategory.Development)]
    [InlineData("INTERNET", AppCategory.Internet)]
    [InlineData("Multimedia", AppCategory.Multimedia)]
    [InlineData("Productivity", AppCategory.Productivity)]
    [InlineData("System Tools", AppCategory.SystemTools)]
    [InlineData("system-tools", AppCategory.SystemTools)]
    [InlineData("SystemTools", AppCategory.SystemTools)]
    [InlineData("Utilities", AppCategory.Utilities)]
    [InlineData("Games", AppCategory.Games)]
    [InlineData("Other", AppCategory.Other)]
    [InlineData("  games  ", AppCategory.Games)]
    public void A_binder_is_found_by_its_title_in_any_case_and_spacing(string name, AppCategory expected)
    {
        Assert.Equal(expected, AppCategories.FromName(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Nonsense")]
    [InlineData("Games and more")]
    public void A_name_that_is_not_a_binder_files_the_program_in_Other(string? name)
    {
        Assert.Equal(AppCategory.Other, AppCategories.FromName(name));
    }

    [Fact]
    public void Every_binder_title_leads_back_to_its_binder()
    {
        foreach (var category in AppCategories.InShelfOrder)
            Assert.Equal(category, AppCategories.FromName(AppCategories.Title(category)));
    }
}

public class AppCategorizerTests
{
    private static AppEntry App(string name, string? target = null, string folder = "") =>
        new(name, name, target ?? $@"C:\Apps\{name}.exe", AppKind.Shortcut, folder);

    [Theory]
    [InlineData("Google Chrome", AppCategory.Internet)]
    [InlineData("Mozilla Firefox", AppCategory.Internet)]
    [InlineData("Visual Studio Code", AppCategory.Development)]
    [InlineData("Windows PowerShell", AppCategory.Development)]
    [InlineData("Calculator", AppCategory.Accessories)]
    [InlineData("Notepad", AppCategory.Accessories)]
    [InlineData("Steam", AppCategory.Games)]
    [InlineData("VLC media player", AppCategory.Multimedia)]
    [InlineData("Spotify", AppCategory.Multimedia)]
    [InlineData("Task Manager", AppCategory.SystemTools)]
    [InlineData("Device Manager", AppCategory.SystemTools)]
    [InlineData("7-Zip File Manager", AppCategory.Utilities)]
    [InlineData("Microsoft Excel", AppCategory.Productivity)]
    [InlineData("Microsoft Word", AppCategory.Productivity)]
    public void Well_known_programs_are_filed_by_the_words_in_their_names(string name, AppCategory expected)
    {
        Assert.Equal(expected, AppCategorizer.Default.Categorize(App(name)));
    }

    [Fact]
    public void A_program_nothing_describes_goes_in_Other_and_is_never_dropped()
    {
        Assert.Equal(AppCategory.Other, AppCategorizer.Default.Categorize(App("Quillfeather Brevity")));
    }

    [Fact]
    public void Words_are_matched_as_words_so_a_name_that_merely_contains_letters_is_not_misfiled()
    {
        // "git" is inside "digital" and "code" inside "barcode scanner" is a word, but "git" in "digital" is not
        Assert.Equal(AppCategory.Other, AppCategorizer.Default.Categorize(App("Digital Quillfeather")));
    }

    [Fact]
    public void The_name_of_the_start_menu_folder_comes_before_the_words_in_the_name()
    {
        Assert.Equal(AppCategory.Games, AppCategorizer.Default.Categorize(App("Notepad", folder: "Games")));
        Assert.Equal(AppCategory.Accessories, AppCategorizer.Default.Categorize(App("Google Chrome", folder: @"Windows Accessories")));
        Assert.Equal(AppCategory.SystemTools, AppCategorizer.Default.Categorize(App("Anything", folder: @"Windows Tools\More")));
    }

    [Fact]
    public void The_startup_folder_says_nothing_about_what_a_program_is()
    {
        Assert.Equal(AppCategory.Internet, AppCategorizer.Default.Categorize(App("Google Chrome", folder: "Startup")));
    }

    [Fact]
    public void The_persons_own_filing_by_name_comes_before_everything()
    {
        var categorizer = new AppCategorizer(new Dictionary<string, string> { ["Google Chrome"] = "Games" });
        Assert.Equal(AppCategory.Games, categorizer.Categorize(App("Google Chrome", folder: "Windows Accessories")));
        Assert.Equal(AppCategory.Internet, categorizer.Categorize(App("Mozilla Firefox")));
    }

    [Fact]
    public void The_persons_own_filing_can_name_the_file_a_program_runs_and_ignores_case_and_accents()
    {
        var categorizer = new AppCategorizer(new Dictionary<string, string> { ["CHROME.EXE"] = "Utilities", ["Café"] = "Games" });
        Assert.Equal(AppCategory.Utilities, categorizer.Categorize(App("Google Chrome", @"C:\Program Files\Google\Chrome\chrome.exe")));
        Assert.Equal(AppCategory.Games, categorizer.Categorize(App("CAFE")));
    }

    [Fact]
    public void A_binder_the_person_names_that_does_not_exist_files_the_program_in_Other()
    {
        var categorizer = new AppCategorizer(new Dictionary<string, string> { ["Notepad"] = "Workshop" });
        Assert.Equal(AppCategory.Other, categorizer.Categorize(App("Notepad")));
    }

    [Fact]
    public void Words_the_person_adds_for_a_binder_work_before_the_built_in_ones()
    {
        var categorizer = new AppCategorizer(keywords: new Dictionary<string, List<string>> { ["Games"] = new() { "emulator", "  " }, ["Utilities"] = new() { "notepad" } });
        Assert.Equal(AppCategory.Games, categorizer.Categorize(App("Retro Emulator")));
        Assert.Equal(AppCategory.Utilities, categorizer.Categorize(App("Notepad")));
        Assert.Equal(AppCategory.Accessories, AppCategorizer.Default.Categorize(App("Notepad")));
    }
}

public class AppIndexTests
{
    private static AppEntry App(string name, string? target = null, string id = "", string folder = "") =>
        new(string.IsNullOrEmpty(id) ? name : id, name, target ?? $@"C:\Apps\{name}.exe", AppKind.Shortcut, folder);

    [Fact]
    public void A_program_listed_in_both_start_menu_folders_is_one_program()
    {
        var index = new AppIndex(new[] { App("Notepad", id: "user"), App("Notepad", id: "common"), App("Paint") });
        Assert.Equal(2, index.Count);
        Assert.Equal("user", index.All.Single(a => a.Name == "Notepad").Id);
    }

    [Fact]
    public void An_entry_without_a_name_or_without_a_target_is_not_a_program()
    {
        var index = new AppIndex(new[] { App(""), App("   "), App("Real", target: ""), App("Fine") });
        Assert.Equal(new[] { "Fine" }, index.All.Select(a => a.Name).ToArray());
    }

    [Fact]
    public void Programs_are_ordered_A_to_Z_without_regard_to_case_or_accents_with_numbers_first()
    {
        var index = new AppIndex(new[] { App("Zebra"), App("apple"), App("Émile"), App("1Password"), App("Banana") });
        Assert.Equal(new[] { "1Password", "apple", "Banana", "Émile", "Zebra" }, index.All.Select(a => a.Name).ToArray());
    }

    [Fact]
    public void The_alphabetical_index_has_a_group_for_each_letter_in_use_and_puts_numbers_and_symbols_last()
    {
        var index = new AppIndex(new[] { App("Zebra"), App("apple"), App("Émile"), App("1Password"), App("((("), App("Avocado") });
        var groups = index.Alphabetical();
        Assert.Equal(new[] { 'A', 'E', 'Z', '#' }, groups.Select(g => g.Letter).ToArray());
        Assert.Equal(new[] { "apple", "Avocado" }, groups[0].Apps.Select(a => a.Name).ToArray());
        Assert.Equal(2, groups[3].Apps.Count);
    }

    [Fact]
    public void Letters_that_are_not_Latin_are_filed_under_the_hash()
    {
        Assert.Equal('#', NameText.IndexLetter("Ωmega"));
        Assert.Equal('#', NameText.IndexLetter("日本語"));
        Assert.Equal('E', NameText.IndexLetter("Élan"));
        Assert.Equal('#', NameText.IndexLetter(""));
    }

    [Fact]
    public void Each_binder_lists_only_its_programs_and_the_empty_ones_are_left_off_the_shelf()
    {
        var index = new AppIndex(new[] { App("Google Chrome"), App("Mozilla Firefox"), App("Notepad"), App("Quillfeather") });
        var binders = index.Binders();
        Assert.Equal(new[] { AppCategory.Accessories, AppCategory.Internet, AppCategory.Other }, binders.Select(b => b.Category).ToArray());
        Assert.Equal(2, index.In(AppCategory.Internet).Count);
        Assert.Empty(index.In(AppCategory.Games));
    }

    [Fact]
    public void The_persons_own_filing_decides_the_binder_in_an_index()
    {
        var categorizer = new AppCategorizer(new Dictionary<string, string> { ["Notepad"] = "Games" });
        var index = new AppIndex(new[] { App("Notepad") }, categorizer);
        Assert.Equal(AppCategory.Games, index.CategoryOf(index.All[0]));
    }

    [Fact]
    public void A_search_ranks_a_name_that_begins_with_it_before_a_word_that_does_and_before_any_other_place()
    {
        var index = new AppIndex(new[] { App("Keypad Tool"), App("Pad Maker"), App("Super Pad"), App("Notepad") });
        var found = index.Search("pad").Select(a => a.Name).ToArray();
        Assert.Equal("Pad Maker", found[0]);
        Assert.Equal("Super Pad", found[1]);
        Assert.Equal(new[] { "Keypad Tool", "Notepad" }, found.Skip(2).OrderBy(n => n, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void Every_word_typed_has_to_be_found_and_case_and_accents_do_not_matter()
    {
        var index = new AppIndex(new[] { App("Media Player"), App("Media Center"), App("Émile's Notes") });
        Assert.Equal(new[] { "Media Player" }, index.Search("MEDIA pl").Select(a => a.Name).ToArray());
        Assert.Equal(new[] { "Émile's Notes" }, index.Search("emile").Select(a => a.Name).ToArray());
    }

    [Fact]
    public void An_empty_search_shows_every_program_and_a_search_nothing_matches_shows_none()
    {
        var index = new AppIndex(new[] { App("Alpha"), App("Beta") });
        Assert.Equal(2, index.Search("").Count);
        Assert.Equal(2, index.Search(null).Count);
        Assert.Equal(2, index.Search("   ").Count);
        Assert.Empty(index.Search("zzzz"));
    }
}

public class AppCatalogTests
{
    private sealed class Rig
    {
        public readonly FakeAppSource Source = new();
        public readonly FakeScheduler Clock = new();
        public BookshelfSettings Settings = new();
        public readonly AppCatalog Catalog;
        public int Changes;
        public int IconArrivals;

        public Rig()
        {
            Catalog = new AppCatalog(Source, Clock, () => Settings, background: work => work());
            Catalog.Changed += () => Changes++;
            Catalog.IconsChanged += () => IconArrivals++;
        }

        public void Settle(double ms = 100) => Clock.Advance(ms);
    }

    [Fact]
    public void Nothing_is_looked_for_until_asked_and_the_first_look_fills_the_index_and_says_so_once()
    {
        var r = new Rig();
        r.Source.Add("Notepad");
        r.Source.Add("Paint");
        Assert.False(r.Catalog.HasLoaded, "not looked yet");
        Assert.Equal(0, r.Source.Discoveries);

        r.Catalog.Refresh();
        Assert.True(r.Catalog.IsLoading, "looking");
        r.Settle();

        Assert.False(r.Catalog.IsLoading, "done");
        Assert.True(r.Catalog.HasLoaded, "looked");
        Assert.False(r.Catalog.Failed, "and fine");
        Assert.Equal(2, r.Catalog.Index.Count);
        Assert.Equal(1, r.Changes);
    }

    [Fact]
    public void A_second_ask_while_the_first_is_still_looking_does_not_look_twice()
    {
        var r = new Rig();
        r.Source.Add("Notepad");
        r.Catalog.Refresh();
        r.Catalog.Refresh();
        r.Catalog.Refresh();
        r.Settle();
        Assert.Equal(1, r.Source.Discoveries);
    }

    [Fact]
    public void A_start_menu_that_cannot_be_read_is_reported_and_the_earlier_list_stays_on_show()
    {
        var r = new Rig();
        r.Source.Add("Notepad");
        r.Catalog.Refresh();
        r.Settle();
        Assert.Equal(1, r.Catalog.Index.Count);

        r.Source.ThrowOnDiscover = true;
        r.Catalog.Refresh();
        r.Settle();

        Assert.True(r.Catalog.Failed, "the last look failed");
        Assert.True(r.Catalog.HasLoaded, "it did look");
        Assert.Equal(1, r.Catalog.Index.Count);
        Assert.Equal(2, r.Changes);

        r.Source.ThrowOnDiscover = false;
        r.Catalog.Refresh();
        r.Settle();
        Assert.False(r.Catalog.Failed, "recovered");
    }

    [Fact]
    public void A_start_menu_that_is_unreadable_the_first_time_is_still_a_finished_look_with_nothing_on_the_shelves()
    {
        var r = new Rig();
        r.Source.ThrowOnDiscover = true;
        r.Catalog.Refresh();
        r.Settle();
        Assert.True(r.Catalog.HasLoaded && r.Catalog.Failed, "looked, and failed");
        Assert.Equal(0, r.Catalog.Index.Count);
    }

    [Fact]
    public void Filing_again_after_the_person_changes_the_binders_needs_no_new_look()
    {
        var r = new Rig();
        r.Source.Add("Notepad");
        r.Catalog.Refresh();
        r.Settle();
        Assert.Equal(AppCategory.Accessories, r.Catalog.Index.CategoryOf(r.Catalog.Index.All[0]));

        r.Settings = new BookshelfSettings { CategoryOverrides = new() { ["Notepad"] = "Games" } };
        r.Catalog.Refile();

        Assert.Equal(AppCategory.Games, r.Catalog.Index.CategoryOf(r.Catalog.Index.All[0]));
        Assert.Equal(1, r.Source.Discoveries);
    }

    [Fact]
    public void An_icon_is_asked_for_once_arrives_later_and_is_then_kept()
    {
        var r = new Rig();
        var app = r.Source.Add("Notepad");

        Assert.Null(r.Catalog.Icon(app, 32));
        Assert.Null(r.Catalog.Icon(app, 32));
        r.Settle();

        var icon = r.Catalog.Icon(app, 32);
        Assert.NotNull(icon);
        Assert.Equal(32, icon!.Width);
        Assert.Equal(1, r.Source.IconLoads);
        Assert.Equal(1, r.IconArrivals);
    }

    [Fact]
    public void Many_icons_arriving_together_are_announced_once()
    {
        var r = new Rig();
        for (var i = 0; i < 20; i++) r.Catalog.Icon(r.Source.Add("App " + i), 24);
        r.Settle();
        Assert.Equal(20, r.Source.IconLoads);
        Assert.Equal(1, r.IconArrivals);
    }

    [Fact]
    public void A_program_with_no_icon_is_not_asked_again_and_no_arrival_is_announced()
    {
        var r = new Rig();
        var app = r.Source.Add("Plain");
        r.Source.NoIcon.Add("Plain");
        r.Catalog.Icon(app, 32);
        r.Settle();
        Assert.Null(r.Catalog.Icon(app, 32));
        Assert.Equal(1, r.Source.IconLoads);
        Assert.Equal(0, r.IconArrivals);
    }

    [Fact]
    public void No_program_and_no_size_means_no_icon_and_no_work()
    {
        var r = new Rig();
        Assert.Null(r.Catalog.Icon(null, 32));
        Assert.Null(r.Catalog.Icon(r.Source.Add("X"), 0));
        Assert.Equal(0, r.Source.IconLoads);
    }

    [Fact]
    public void Only_the_newest_icons_are_kept_so_a_long_session_does_not_grow_without_end()
    {
        var r = new Rig();
        var app = r.Source.Add("Notepad");
        for (var size = 1; size <= 810; size++) r.Catalog.Icon(app, size);
        r.Settle();
        Assert.Equal(810, r.Source.IconLoads);

        // the oldest were let go: asking for one starts a new load, and a recent one is still there
        Assert.Null(r.Catalog.Icon(app, 1));
        Assert.NotNull(r.Catalog.Icon(app, 810));
        r.Settle();
        Assert.Equal(811, r.Source.IconLoads);
    }

    [Fact]
    public void Watching_the_start_menu_looks_again_two_seconds_after_the_last_change()
    {
        var r = new Rig();
        r.Source.Add("Notepad");
        r.Catalog.Watch(true);
        Assert.True(r.Source.Watching, "watching");

        r.Source.Add("Paint");
        r.Source.RaiseChanged();
        r.Settle(1000);
        r.Source.RaiseChanged();           // another change: the wait starts over
        r.Settle(1500);
        Assert.Equal(0, r.Source.Discoveries);

        r.Settle(600);
        Assert.Equal(1, r.Source.Discoveries);
        Assert.Equal(2, r.Catalog.Index.Count);
    }

    [Fact]
    public void Turning_watching_off_or_closing_the_catalog_stops_it()
    {
        var r = new Rig();
        r.Catalog.Watch(true);
        r.Catalog.Watch(false);
        Assert.False(r.Source.Watching, "no longer watching");

        r.Catalog.Watch(true);
        r.Catalog.Dispose();
        Assert.False(r.Source.Watching, "closed");
        r.Catalog.Refresh();
        r.Settle();
        Assert.Equal(0, r.Source.Discoveries);
    }
}
