using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;

namespace WalnutDesk.Core.Data;

public sealed record MemoPage(string Id, string Text, DateTimeOffset Modified);

public sealed class MemoFileData
{
    public int Version { get; set; } = 1;
    public int Current { get; set; }
    public List<MemoPage> Pages { get; set; } = new();
}

/// <summary>
/// The memo pad: a stack of pages of plain text. Every change is written to disk a moment after the last keystroke (and at once on <see cref="Flush"/>, which is
/// what closing the pad and exiting do), through a temporary file, so nothing typed is lost to a crash except the last moment.
/// </summary>
public sealed class MemoStore : IDisposable
{
    public const int MaxPages = 200;
    public const int MaxLength = 200_000;

    private readonly DataFile<MemoFileData> _file;
    private readonly IScheduler _scheduler;
    private readonly Func<DateTimeOffset> _clock;
    private List<MemoPage> _pages = new();
    private IDisposable? _pending;
    private bool _dirty;
    private TimeSpan _delay;

    public MemoStore(string path, IScheduler scheduler, ILog? log = null, Func<DateTimeOffset>? clock = null, TimeSpan? saveDelay = null)
    {
        _file = new DataFile<MemoFileData>(path, log);
        _scheduler = scheduler;
        _clock = clock ?? (() => DateTimeOffset.Now);
        _delay = saveDelay ?? TimeSpan.FromSeconds(2);
        _pages.Add(NewPage());
    }

    public IReadOnlyList<MemoPage> Pages => _pages;
    public int CurrentIndex { get; private set; }
    public MemoPage Current => _pages[CurrentIndex];

    /// <summary>How long after the last change the pad is written to disk.</summary>
    public TimeSpan SaveDelay { get => _delay; set => _delay = value < TimeSpan.FromMilliseconds(100) ? TimeSpan.FromMilliseconds(100) : value > TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : value; }

    public event Action? Changed;

    private MemoPage NewPage() => new(Clean.NewId(), string.Empty, _clock());

    public LoadOutcome Load()
    {
        var data = _file.Load(out var outcome);
        var pages = (data?.Pages ?? new List<MemoPage>()).Where(p => p is not null)
            .Select(p => p with { Id = Clean.Line(p.Id, 64).Length == 0 ? Clean.NewId() : Clean.Line(p.Id, 64), Text = Clean.Block(p.Text, MaxLength) })
            .Take(MaxPages).ToList();
        if (pages.Count == 0) pages.Add(NewPage());
        _pages = pages;
        CurrentIndex = Math.Clamp(data?.Current ?? 0, 0, pages.Count - 1);
        return outcome;
    }

    /// <summary>The page's name in the list of pages: its first line with something on it.</summary>
    public static string TitleOf(MemoPage page)
    {
        foreach (var line in page.Text.Split('\n'))
        {
            var t = Clean.Line(line, 40);
            if (t.Length > 0) return t;
        }
        return "Empty page";
    }

    public void Select(int index)
    {
        index = Math.Clamp(index, 0, _pages.Count - 1);
        if (index == CurrentIndex) return;
        CurrentIndex = index;
        Touched();
    }

    /// <summary>Replaces the text of the current page.</summary>
    public void SetText(string text)
    {
        var clean = Clean.Block(text, MaxLength);
        if (clean == Current.Text) return;
        _pages[CurrentIndex] = Current with { Text = clean, Modified = _clock() };
        Touched();
    }

    /// <summary>Adds an empty page after the current one and turns to it. False when there are as many pages as are allowed.</summary>
    public bool AddPage()
    {
        if (_pages.Count >= MaxPages) return false;
        _pages.Insert(CurrentIndex + 1, NewPage());
        CurrentIndex++;
        Touched();
        return true;
    }

    /// <summary>Removes a page. The pad always keeps at least one: removing the last one leaves it empty.</summary>
    public void DeletePage(int index)
    {
        if (index < 0 || index >= _pages.Count) return;
        if (_pages.Count == 1) _pages[0] = NewPage();
        else
        {
            _pages.RemoveAt(index);
            if (CurrentIndex > index || CurrentIndex >= _pages.Count) CurrentIndex = Math.Max(0, CurrentIndex - 1);
        }
        Touched();
    }

    private void Touched()
    {
        _dirty = true;
        _pending?.Dispose();
        _pending = _scheduler.After(_delay, Flush);
        Changed?.Invoke();
    }

    public bool HasUnsavedChanges => _dirty;

    public void Flush()
    {
        _pending?.Dispose();
        _pending = null;
        if (!_dirty) return;
        if (_file.TrySave(new MemoFileData { Current = CurrentIndex, Pages = _pages.ToList() })) _dirty = false;
        else _pending = _scheduler.After(TimeSpan.FromSeconds(5), Flush);          // the disk refused: the text stays in memory and is tried again
    }

    public void Dispose() => Flush();
}
