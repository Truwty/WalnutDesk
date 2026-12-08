using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;

namespace WalnutDesk.Core.Data;

public enum LetterKind { Info, Warning, Error }

/// <summary>One letter in the post box: a message from this program itself (never from another program).</summary>
public sealed record Letter(string Id, DateTimeOffset Time, string Source, string Title, string Body, LetterKind Kind, bool Read, int Count = 1, string Group = "");

public sealed class PostFileData
{
    public int Version { get; set; } = 1;
    public List<Letter> Letters { get; set; } = new();
}

/// <summary>
/// The post box. It holds the desk's own messages: that a hot key could not be taken, that a calendar reminder is due, that the graphics were reduced. It does not read
/// Windows' notifications (Windows does not let an ordinary program read other programs' notifications, and this one does not try). Repeated letters about the same thing
/// are grouped into one with a count.
/// </summary>
public sealed class PostBox : IDisposable
{
    public const int TitleLength = 120;
    public const int BodyLength = 2000;

    private readonly DataFile<PostFileData> _file;
    private readonly IScheduler _scheduler;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeSpan _delay;
    private List<Letter> _letters = new();      // newest first
    private IDisposable? _pending;
    private bool _dirty;

    public PostBox(string path, IScheduler scheduler, ILog? log = null, Func<DateTimeOffset>? clock = null, TimeSpan? saveDelay = null)
    {
        _file = new DataFile<PostFileData>(path, log);
        _scheduler = scheduler;
        _clock = clock ?? (() => DateTimeOffset.Now);
        _delay = saveDelay ?? TimeSpan.FromMilliseconds(500);
    }

    /// <summary>When false, letters are not accepted (the person turned the post box off).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How many letters are kept; the oldest read ones go first.</summary>
    public int MaxLetters { get; set; } = 100;

    public IReadOnlyList<Letter> Letters => _letters;
    public int Unread => _letters.Count(l => !l.Read);

    /// <summary>A letter arrived (or an unread one was updated); for the little toast and the sound.</summary>
    public event Action<Letter>? Arrived;
    public event Action? Changed;

    public LoadOutcome Load()
    {
        var data = _file.Load(out var outcome);
        _letters = (data?.Letters ?? new List<Letter>()).Where(l => l is not null).Select(Sanitise).Where(l => l.Title.Length > 0).Take(1000).ToList();
        return outcome;
    }

    private static Letter Sanitise(Letter l) => l with
    {
        Id = Clean.Line(l.Id, 64).Length == 0 ? Clean.NewId() : Clean.Line(l.Id, 64),
        Source = Clean.Line(l.Source, 60),
        Title = Clean.Line(l.Title, TitleLength),
        Body = Clean.Block(l.Body, BodyLength),
        Group = Clean.Line(l.Group, 100),
        Count = Math.Clamp(l.Count, 1, 9999),
        Kind = Enum.IsDefined(l.Kind) ? l.Kind : LetterKind.Info,
    };

    /// <summary>
    /// Puts a letter in the box. A letter with the same <paramref name="group"/> as one already there is not added again: that one's count goes up, its text and time are
    /// brought up to date, and it becomes unread. Returns the letter, or null when the post box is off.
    /// </summary>
    public Letter? Add(string source, string title, string body = "", LetterKind kind = LetterKind.Info, string? group = null)
    {
        if (!Enabled) return null;
        var clean = Sanitise(new Letter(Clean.NewId(), _clock(), source, title, body, kind, false, 1, group ?? string.Empty));
        if (clean.Title.Length == 0) return null;

        Letter result;
        var existing = clean.Group.Length == 0 ? -1 : _letters.FindIndex(l => l.Group == clean.Group);
        if (existing >= 0)
        {
            var old = _letters[existing];
            result = old with { Time = clean.Time, Title = clean.Title, Body = clean.Body, Kind = clean.Kind, Read = false, Count = Math.Min(9999, old.Count + 1) };
            _letters.RemoveAt(existing);
            _letters.Insert(0, result);
        }
        else
        {
            result = clean;
            _letters.Insert(0, result);
            Trim();
        }
        Touched();
        Arrived?.Invoke(result);
        return result;
    }

    private void Trim()
    {
        var max = Math.Clamp(MaxLetters, 1, 1000);
        while (_letters.Count > max)
        {
            var i = _letters.FindLastIndex(l => l.Read);
            _letters.RemoveAt(i >= 0 ? i : _letters.Count - 1);
        }
    }

    public bool MarkRead(string id)
    {
        var i = _letters.FindIndex(l => l.Id == id);
        if (i < 0 || _letters[i].Read) return false;
        _letters[i] = _letters[i] with { Read = true };
        Touched();
        return true;
    }

    /// <summary>Puts a letter back to "new" (to be dealt with later: it counts in the unread number again).</summary>
    public bool MarkUnread(string id)
    {
        var i = _letters.FindIndex(l => l.Id == id);
        if (i < 0 || !_letters[i].Read) return false;
        _letters[i] = _letters[i] with { Read = false };
        Touched();
        return true;
    }

    public bool MarkAllRead()
    {
        var any = false;
        for (var i = 0; i < _letters.Count; i++)
            if (!_letters[i].Read) { _letters[i] = _letters[i] with { Read = true }; any = true; }
        if (any) Touched();
        return any;
    }

    public bool Dismiss(string id)
    {
        var removed = _letters.RemoveAll(l => l.Id == id) > 0;
        if (removed) Touched();
        return removed;
    }

    public void DismissAll()
    {
        if (_letters.Count == 0) return;
        _letters.Clear();
        Touched();
    }

    private void Touched()
    {
        _dirty = true;
        _pending?.Dispose();
        _pending = _scheduler.After(_delay, Flush);
        Changed?.Invoke();
    }

    public void Flush()
    {
        _pending?.Dispose();
        _pending = null;
        if (!_dirty) return;
        if (_file.TrySave(new PostFileData { Letters = _letters.ToList() })) _dirty = false;
        else _pending = _scheduler.After(TimeSpan.FromSeconds(10), Flush);
    }

    public void Dispose() => Flush();
}
