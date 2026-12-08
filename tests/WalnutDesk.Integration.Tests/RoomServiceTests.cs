using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Rendering.Room;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

public class RoomSpecTests
{
    private static readonly SizeI Hd = new(1920, 1080);
    private static RoomSpec Make(DeskSettings? s = null, QualityMode mode = QualityMode.High, SizeI? screen = null) =>
        RoomSpec.From(s ?? DeskSettings.Defaults, QualityProfile.For(mode), screen ?? Hd);

    [Fact]
    public void The_default_settings_at_high_quality_draw_the_usual_room()
    {
        Assert.Equal(new RoomLook(), Make().Look);
    }

    [Fact]
    public void The_number_of_planks_sets_how_wide_each_one_is()
    {
        float Width(int planks) => Make(DeskSettings.Defaults with { Room = new RoomSettings { PlankCount = planks } }).Look.PlankWidthCm;
        Assert.True(Width(3) > Width(7) && Width(7) > Width(14), "More planks should be narrower planks.");
        Assert.True(Math.Abs(Width(7) - 17f) < 0.01f, "Seven planks is the usual desk, with planks 17 cm wide.");
        Assert.True(Math.Abs(Width(14) * 14 - RoomSpec.DeskWidthCm) < 0.01f, "Whatever the count, the planks together are as wide as the desk.");
    }

    [Fact]
    public void The_lamp_and_wood_settings_reach_the_room()
    {
        var s = DeskSettings.Defaults with
        {
            Room = new RoomSettings { WoodTone = 0.9, Grain = 1.4, StainRings = false, Seed = 77 },
            Lighting = new LightingSettings { LampIntensity = 1.6, LampWarmth = 0.8, LampSide = LampSide.LowerLeft, Ambient = 0.2, ShadowSoftness = 0.25 },
        };
        var look = Make(s).Look;
        Assert.Equal(77, look.Seed);
        Assert.True(Math.Abs(look.WoodTone - 0.9f) < 1e-5f && Math.Abs(look.Grain - 1.4f) < 1e-5f, "wood tone and grain");
        Assert.False(look.StainRings, "stain rings");
        Assert.True(Math.Abs(look.LampIntensity - 1.6f) < 1e-5f && Math.Abs(look.LampWarmth - 0.8f) < 1e-5f && Math.Abs(look.Ambient - 0.2f) < 1e-5f, "lamp numbers");
        Assert.False(look.LampOnRight, "the lamp stands at the lower left");
        Assert.True(Math.Abs(look.ShadowSoftness - 0.25f) < 1e-5f, "shadow softness");
    }

    [Fact]
    public void Quality_decides_how_much_care_is_taken()
    {
        var ultra = Make(mode: QualityMode.Ultra).Look;
        var high = Make(mode: QualityMode.High).Look;
        var low = Make(mode: QualityMode.Low).Look;
        var plain = Make(mode: QualityMode.Compatibility).Look;
        Assert.True(ultra.ShadowSteps > high.ShadowSteps && high.ShadowSteps > low.ShadowSteps && low.ShadowSteps > plain.ShadowSteps, "Fewer shadow steps at lower quality.");
        Assert.True(high.SoftShadows && high.FineDetail && high.Antialias, "High keeps every refinement.");
        Assert.False(plain.SoftShadows || plain.FineDetail || plain.Antialias, "Compatibility keeps none.");
        Assert.False(low.FineDetail, "Low leaves out the fine fibres of the wood.");
    }

    [Fact]
    public void The_picture_is_drawn_at_the_size_the_quality_asks_for()
    {
        Assert.Equal(new SizeI(1920, 1080), Make(mode: QualityMode.Ultra).RenderSize);
        Assert.Equal(new SizeI(1440, 810), Make(mode: QualityMode.High).RenderSize);
        Assert.Equal(new SizeI(480, 270), Make(mode: QualityMode.Compatibility).RenderSize);
        var tiny = Make(mode: QualityMode.Compatibility, screen: new SizeI(100, 50)).RenderSize;
        Assert.True(tiny.Width >= 48 && tiny.Height >= 32, "A picture is never smaller than a few dozen pixels.");
    }

    [Fact]
    public void The_view_shows_the_same_part_of_the_desk_at_any_quality()
    {
        var full = Make(mode: QualityMode.Ultra).View;
        var coarse = Make(mode: QualityMode.Low).View;
        Assert.True(Math.Abs(full.WidthCm - coarse.WidthCm) < 0.2f && Math.Abs(full.HeightCm - coarse.HeightCm) < 0.2f, "The desk shown should not change with quality.");
    }

    [Fact]
    public void A_draft_is_small_and_plain_but_shows_the_same_room()
    {
        var spec = Make(DeskSettings.Defaults with { Room = new RoomSettings { Seed = 5 } });
        var draft = spec.Draft();
        Assert.Equal(spec.Screen, draft.Screen);
        Assert.Equal(5, draft.Look.Seed);
        Assert.False(draft.Look.SoftShadows);
        Assert.True(draft.RenderSize.Width < spec.RenderSize.Width, "A draft is drawn smaller.");
        Assert.NotEqual(draft.Key("x"), spec.Key("x"));
    }

    [Fact]
    public void The_name_of_a_kept_picture_changes_with_anything_that_changes_the_picture()
    {
        var baseKey = Make().Key("fonts");
        Assert.Equal(baseKey, Make().Key("fonts"));
        Assert.Equal(16, baseKey.Length);
        var others = new List<string>
        {
            Make().Key("other fonts"),
            Make(screen: new SizeI(1921, 1080)).Key("fonts"),
            Make(mode: QualityMode.Medium).Key("fonts"),
            Make(DeskSettings.Defaults with { Room = new RoomSettings { Seed = 1 } }).Key("fonts"),
            Make(DeskSettings.Defaults with { Room = new RoomSettings { WoodTone = 0.46 } }).Key("fonts"),
            Make(DeskSettings.Defaults with { Room = new RoomSettings { PlankCount = 8 } }).Key("fonts"),
            Make(DeskSettings.Defaults with { Room = new RoomSettings { StainRings = false } }).Key("fonts"),
            Make(DeskSettings.Defaults with { Lighting = new LightingSettings { LampSide = LampSide.LowerLeft } }).Key("fonts"),
            Make(DeskSettings.Defaults with { Lighting = new LightingSettings { LampWarmth = 0.43 } }).Key("fonts"),
            Make(DeskSettings.Defaults with { Lighting = new LightingSettings { ShadowSoftness = 0.61 } }).Key("fonts"),
            Make(DeskSettings.Defaults with { Lighting = new LightingSettings { Ambient = 0.36 } }).Key("fonts"),
            Make(DeskSettings.Defaults with { Lighting = new LightingSettings { LampIntensity = 1.01 } }).Key("fonts"),
        };
        Assert.Equal(others.Count, others.Distinct().Count());
        Assert.True(others.All(k => k != baseKey), "Each change should name another picture.");
    }

    [Fact]
    public void Settings_that_do_not_change_the_room_keep_its_name()
    {
        var changed = DeskSettings.Defaults with { Audio = new AudioSettings { Enabled = true }, Hotkeys = new HotkeySettings { Drawer = "Ctrl+Alt+K" }, Paper = new PaperSettings { PaperWarmth = 0.9 } };
        Assert.Equal(Make().Key("f"), Make(changed).Key("f"));
    }

    [Fact]
    public void Softer_shadows_fade_more_slowly()
    {
        Assert.True(RoomTracer.SharpnessFor(0f) > RoomTracer.SharpnessFor(0.3f) && RoomTracer.SharpnessFor(0.3f) > RoomTracer.SharpnessFor(0.6f) && RoomTracer.SharpnessFor(0.6f) > RoomTracer.SharpnessFor(1f),
            "A higher softness should give a lower sharpness.");
        Assert.True(Math.Abs(RoomTracer.SharpnessFor(0.6f) - 4.5f) < 0.001f, "The usual softness keeps the usual shadow.");
        Assert.True(Math.Abs(RoomTracer.SharpnessFor(float.NaN) - 4.5f) < 0.001f, "A number that is not a number gives the usual shadow.");
        Assert.True(RoomTracer.SharpnessFor(-4f) <= 60f && RoomTracer.SharpnessFor(40f) >= 1.2f, "Out-of-range values stay in range.");
    }
}

public class RoomServiceTests : IDisposable
{
    private static readonly SizeI Small = new(480, 300);
    private readonly TempFolder _dir = new();

    public void Dispose() => _dir.Dispose();

    private static RoomSpec Spec(int seed = 1, SizeI? screen = null, QualityMode mode = QualityMode.High) =>
        RoomSpec.From(DeskSettings.Defaults with { Room = new RoomSettings { Seed = seed } }, QualityProfile.For(mode), screen ?? Small);

    private static ConsoleReading Reading(int minute = 41, int second = 20, int volume = 60, bool muted = false) => new(21, minute, second, true, volume, muted);

    /// <summary>Work for another thread, held until the test lets it run (so a test decides what happens in between).</summary>
    private sealed class Deferred
    {
        public readonly Queue<Action> Work = new();
        public void Run(Action a) => Work.Enqueue(a);
        public void RunAll() { while (Work.Count > 0) Work.Dequeue()(); }
    }

    private sealed class Rig : IDisposable
    {
        public readonly FakeScheduler Clock = new();
        public readonly MemoryLog Log = new();
        public readonly List<RoomFrame> Frames = new();
        public readonly List<string> Failures = new();
        public readonly List<(RoomFrame Frame, RectI Area)> ConsoleDraws = new();
        public readonly Deferred Later = new();
        public readonly RoomService Service;

        public Rig(string? cache, bool deferred = false, TimeSpan? settle = null)
        {
            Service = new RoomService(Clock, TestFonts.Get(), cache, Log, deferred ? Later.Run : work => work(), settle ?? TimeSpan.FromMilliseconds(400), cacheLimit: 3, threads: 2);
            Service.Ready += Frames.Add;
            Service.Failed += (slot, ex) => Failures.Add(slot + ": " + ex.Message);
            Service.ConsoleDrawn += (f, a) => ConsoleDraws.Add((f, a));
        }

        public int Drawn => Log.Snapshot().Count(e => e.Event == "room.drawn");
        public void Settle()
        {
            for (var guard = 0; guard < 50; guard++)
            {
                Later.RunAll();
                Clock.Drain();
                if (Later.Work.Count == 0) return;
            }
        }
        public void Dispose() => Service.Dispose();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the first picture

    [Fact]
    public void The_first_picture_is_a_quick_draft_followed_by_the_real_one()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(), Reading());
        rig.Clock.Drain();
        Assert.Equal(2, rig.Frames.Count);
        Assert.True(rig.Frames[0].IsDraft && !rig.Frames[1].IsDraft, "A draft first, then the picture.");
        Assert.True(rig.Frames[0].Image.Width < rig.Frames[1].Image.Width, "The draft is coarser.");
        Assert.Equal(Small, rig.Frames[0].Screen);
        Assert.Equal(Small, rig.Frames[1].Screen);
        Assert.Equal(rig.Service.Current("A"), rig.Frames[1]);
        Assert.False(rig.Service.IsBusy);
    }

    [Fact]
    public void A_picture_is_drawn_at_the_size_of_its_quality_and_shows_every_object()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(), Reading());
        rig.Clock.Drain();
        var frame = rig.Frames[^1];
        Assert.Equal(new SizeI(360, 225), new SizeI(frame.Image.Width, frame.Image.Height));
        foreach (var o in new[] { RoomObject.Console, RoomObject.ControlPanel, RoomObject.PostBox, RoomObject.AllAppsPlate, RoomObject.DrawerHandle })
            Assert.True(!frame.BoundsOf(o).IsEmpty, $"{o} should be in the picture.");
        Assert.True(frame.RenderTime > TimeSpan.Zero, "Drawing takes some time.");
    }

    [Fact]
    public void Nothing_is_drawn_for_a_draft_when_the_quality_is_already_coarse()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(mode: QualityMode.Compatibility), Reading());
        rig.Clock.Drain();
        Assert.Single(rig.Frames);
        Assert.False(rig.Frames[0].IsDraft);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- kept pictures

    [Fact]
    public void A_picture_kept_on_disk_is_used_next_time_without_drawing()
    {
        var folder = _dir.File("cache");
        RoomFrame first;
        using (var rig = new Rig(folder))
        {
            rig.Service.Request("A", Spec(), Reading());
            rig.Clock.Drain();
            first = rig.Frames[^1];
            Assert.True(File.Exists(rig.Service.CachePathFor(Spec())!), "The picture should have been kept.");
        }
        using var again = new Rig(folder);
        again.Service.Request("A", Spec(), Reading());
        again.Clock.Drain();
        Assert.Single(again.Frames);
        var kept = again.Frames[0];
        Assert.True(kept.FromCache && !kept.IsDraft, "Read from disk, and not a draft.");
        Assert.Equal(0, again.Drawn);
        Assert.True(kept.Image.Picture.Pixels.AsSpan().SequenceEqual(first.Image.Picture.Pixels), "The kept picture is the one that was drawn.");
        Assert.True(kept.Image.Owners.AsSpan().SequenceEqual(first.Image.Owners), "So is the map of what is where.");
        Assert.Equal(first.BoundsOf(RoomObject.PostBox), kept.BoundsOf(RoomObject.PostBox));
        Assert.Equal(first.FaceRect(RoomTextures.ConsoleDisplay), kept.FaceRect(RoomTextures.ConsoleDisplay));
    }

    [Fact]
    public void Nothing_is_kept_when_there_is_no_folder()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(), Reading());
        rig.Clock.Drain();
        Assert.Null(rig.Service.CachePathFor(Spec()));
        using var again = new Rig(null);
        again.Service.Request("A", Spec(), Reading());
        again.Clock.Drain();
        Assert.True(again.Drawn > 0, "Without a kept copy the room is drawn again.");
    }

    [Fact]
    public void A_damaged_kept_picture_is_thrown_away_and_the_room_drawn_again()
    {
        var folder = _dir.File("cache");
        string path;
        using (var rig = new Rig(folder))
        {
            rig.Service.Request("A", Spec(), Reading());
            rig.Clock.Drain();
            path = rig.Service.CachePathFor(Spec())!;
        }
        var bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, bytes.Take(bytes.Length / 2).ToArray());   // cut short
        using (var damaged = new Rig(folder))
        {
            damaged.Service.Request("A", Spec(), Reading());
            damaged.Clock.Drain();
            Assert.True(damaged.Log.Has("Room", "cache.unusable"), "The damage should be logged.");
            Assert.True(damaged.Drawn > 0, "The room is drawn instead.");
            Assert.False(damaged.Frames[^1].FromCache);
            Assert.Empty(damaged.Failures);
        }
        using var healed = new Rig(folder);
        healed.Service.Request("A", Spec(), Reading());
        healed.Clock.Drain();
        Assert.True(healed.Frames[^1].FromCache, "The picture drawn in its place is kept for next time.");
    }

    [Fact]
    public void Garbage_where_a_picture_should_be_does_no_harm()
    {
        var folder = _dir.File("cache");
        Directory.CreateDirectory(folder);
        using var rig = new Rig(folder);
        File.WriteAllText(rig.Service.CachePathFor(Spec())!, "this is not a picture");
        rig.Service.Request("A", Spec(), Reading());
        rig.Clock.Drain();
        Assert.True(rig.Log.Has("Room", "cache.unusable"));
        Assert.False(rig.Frames[^1].FromCache);
        Assert.Empty(rig.Failures);
    }

    [Fact]
    public void A_kept_picture_for_another_size_is_refused()
    {
        var folder = _dir.File("cache");
        var spec = Spec();
        string path;
        using (var rig = new Rig(folder))
        {
            rig.Service.Request("A", spec, Reading());
            rig.Clock.Drain();
            path = rig.Service.CachePathFor(spec)!;
        }
        var bigger = Spec(screen: new SizeI(640, 400));
        Assert.Throws<InvalidDataException>(() => RoomCache.Load(path, Path.GetFileNameWithoutExtension(path)["room-".Length..], bigger));
        Assert.Throws<InvalidDataException>(() => RoomCache.Load(path, "0000000000000000", spec));
    }

    [Fact]
    public void Only_the_newest_few_pictures_are_kept()
    {
        var folder = _dir.File("cache");
        using var rig = new Rig(folder);
        for (var seed = 1; seed <= 5; seed++)
        {
            rig.Service.Request("A", Spec(seed, mode: QualityMode.Compatibility), Reading());
            rig.Clock.Advance(TimeSpan.FromSeconds(1));
            rig.Clock.Drain();
            var path = rig.Service.CachePathFor(Spec(seed, mode: QualityMode.Compatibility))!;
            if (File.Exists(path)) File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, seed, 0, 0, 0, DateTimeKind.Utc));
        }
        var files = Directory.GetFiles(folder, "room-*" + RoomCache.Extension);
        Assert.True(files.Length <= 3, $"The limit is three; {files.Length} are kept.");
        Assert.True(File.Exists(rig.Service.CachePathFor(Spec(5, mode: QualityMode.Compatibility))!), "The newest one is always kept.");
    }

    [Fact]
    public void A_folder_that_cannot_be_written_costs_nothing_but_the_copy()
    {
        var blocked = _dir.File("not-a-folder");
        File.WriteAllText(blocked, "a file where the folder should be");
        using var rig = new Rig(blocked);
        rig.Service.Request("A", Spec(), Reading());
        rig.Clock.Drain();
        Assert.True(rig.Frames[^1] is { IsDraft: false }, "The room is still shown.");
        Assert.True(rig.Log.Has("Room", "cache.write.failed"), "The failure to keep it is logged.");
        Assert.Empty(rig.Failures);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- changing the room

    [Fact]
    public void Only_the_newest_request_is_shown()
    {
        using var rig = new Rig(null, deferred: true);
        rig.Service.Request("A", Spec(1), Reading());
        rig.Service.Request("A", Spec(2), Reading());
        rig.Settle();
        Assert.True(rig.Frames.Count > 0, "Something should be shown.");
        Assert.True(rig.Frames.All(f => f.Spec.Look.Seed == 2), "A picture for a request that was replaced must never be shown.");
        Assert.False(rig.Frames[^1].IsDraft);
    }

    [Fact]
    public void A_change_to_a_picture_already_shown_waits_for_the_person_to_stop_adjusting()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(1), Reading());
        rig.Clock.Drain();
        var drawn = rig.Drawn;

        rig.Service.Request("A", Spec(2), Reading());
        rig.Clock.Advance(TimeSpan.FromMilliseconds(300));
        rig.Service.Request("A", Spec(3), Reading());
        rig.Clock.Advance(TimeSpan.FromMilliseconds(399));
        Assert.Equal(drawn, rig.Drawn);
        Assert.True(rig.Service.IsBusy, "It is waiting.");
        rig.Clock.Advance(TimeSpan.FromMilliseconds(2));
        rig.Clock.Drain();
        Assert.Equal(drawn + 1, rig.Drawn);
        Assert.Equal(3, rig.Frames[^1].Spec.Look.Seed);
        Assert.False(rig.Service.IsBusy);
    }

    [Fact]
    public void Asking_again_for_what_is_already_shown_does_nothing()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(), Reading());
        rig.Clock.Drain();
        var drawn = rig.Drawn;
        var frames = rig.Frames.Count;
        rig.Service.Request("A", Spec(), Reading(minute: 50));
        Assert.False(rig.Service.IsBusy);
        rig.Clock.Advance(TimeSpan.FromSeconds(5));
        rig.Clock.Drain();
        Assert.Equal(drawn, rig.Drawn);
        Assert.Equal(frames, rig.Frames.Count);
    }

    [Fact]
    public void Going_back_before_the_wait_ends_keeps_the_picture_that_is_shown()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(1), Reading());
        rig.Clock.Drain();
        var drawn = rig.Drawn;
        rig.Service.Request("A", Spec(2), Reading());
        rig.Service.Request("A", Spec(1), Reading());
        rig.Clock.Advance(TimeSpan.FromSeconds(2));
        rig.Clock.Drain();
        Assert.Equal(drawn, rig.Drawn);
        Assert.False(rig.Service.IsBusy);
        Assert.Equal(1, rig.Service.Current("A")!.Spec.Look.Seed);
    }

    [Fact]
    public void A_new_screen_size_is_drawn_at_once_with_a_draft()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(), Reading());
        rig.Clock.Drain();
        rig.Frames.Clear();
        var bigger = new SizeI(640, 400);
        rig.Service.Request("A", Spec(screen: bigger), Reading());
        rig.Clock.Drain();      // no waiting: the clock was not moved
        Assert.Equal(2, rig.Frames.Count);
        Assert.True(rig.Frames[0].IsDraft && !rig.Frames[1].IsDraft);
        Assert.Equal(bigger, rig.Frames[1].Screen);
    }

    [Fact]
    public void A_change_keeps_the_old_picture_until_the_new_one_is_ready()
    {
        using var rig = new Rig(null, deferred: true);
        rig.Service.Request("A", Spec(1), Reading());
        rig.Settle();
        var first = rig.Service.Current("A");
        rig.Service.Request("A", Spec(2), Reading());
        rig.Clock.Advance(TimeSpan.FromSeconds(1));      // the wait is over, the drawing is queued but has not run
        Assert.Equal(first, rig.Service.Current("A"));
        Assert.True(rig.Service.IsBusy);
        rig.Settle();
        Assert.Equal(2, rig.Service.Current("A")!.Spec.Look.Seed);
    }

    [Fact]
    public void Each_screen_has_its_own_picture()
    {
        using var rig = new Rig(null);
        rig.Service.Request("left", Spec(1, Small), Reading());
        rig.Service.Request("right", Spec(1, new SizeI(640, 360)), Reading());
        rig.Clock.Drain();
        Assert.Equal(Small, rig.Service.Current("left")!.Screen);
        Assert.Equal(new SizeI(640, 360), rig.Service.Current("right")!.Screen);
        rig.Service.Forget("right");
        Assert.Null(rig.Service.Current("right"));
        Assert.NotNull(rig.Service.Current("left"));
    }

    [Fact]
    public void A_screen_that_is_forgotten_gets_nothing_from_work_in_flight()
    {
        using var rig = new Rig(null, deferred: true);
        rig.Service.Request("A", Spec(), Reading());
        rig.Service.Forget("A");
        rig.Settle();
        Assert.Empty(rig.Frames);
        Assert.False(rig.Service.IsBusy);
    }

    [Fact]
    public void Nothing_is_shown_after_the_service_is_disposed()
    {
        var rig = new Rig(null, deferred: true);
        rig.Service.Request("A", Spec(), Reading());
        rig.Service.Dispose();
        rig.Settle();
        Assert.Empty(rig.Frames);
        rig.Service.Request("A", Spec(), Reading());      // asking afterwards is ignored, not an error
        rig.Settle();
        Assert.Empty(rig.Frames);
        rig.Service.Dispose();                             // twice is harmless
    }

    [Fact]
    public void A_picture_that_cannot_be_drawn_is_reported_and_the_screen_keeps_what_it_had()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(1), Reading());
        rig.Clock.Drain();
        var shown = rig.Service.Current("A");
        // far too large a picture: the drawing refuses it
        rig.Service.Request("A", Spec(2, new SizeI(120000, 80000), QualityMode.Compatibility), Reading());
        rig.Clock.Drain();
        Assert.Single(rig.Failures);
        Assert.Equal(shown, rig.Service.Current("A"));
        Assert.True(rig.Log.Has("Room", "draw.failed"));
        Assert.False(rig.Service.IsBusy);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the console's clock

    private static long Sum(RoomFrame f, RectI area)
    {
        long sum = 0;
        var a = area.Intersect(f.Image.Picture.Bounds);
        for (var y = a.Top; y < a.Bottom; y++)
            for (var x = a.Left; x < a.Right; x++) sum += f.Image.Picture.Pixels[y * f.Image.Width + x] & 0xFFFFFF;
        return sum;
    }

    [Fact]
    public void A_new_reading_draws_only_the_console_display_again()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(), Reading(minute: 41, second: 20));
        rig.Clock.Drain();
        var frame = rig.Frames[^1];
        var before = frame.Image.Picture.Clone();
        var face = frame.FaceRect(RoomTextures.ConsoleDisplay);
        Assert.False(face.IsEmpty);

        rig.Service.UpdateConsole(frame, Reading(minute: 58, second: 3, volume: 10));
        rig.Clock.Drain();

        Assert.Single(rig.ConsoleDraws);
        var area = rig.ConsoleDraws[0].Area;
        Assert.True(area.Contains(face.Outer()), "The area told to the screen covers the display.");
        Assert.True(frame.Revision == 1, "The picture says it changed.");
        var changed = 0;
        var changedOutside = 0;
        var scaled = new RectI((int)(area.X * frame.ScaleX) - 4, (int)(area.Y * frame.ScaleY) - 4, (int)(area.Width * frame.ScaleX) + 8, (int)(area.Height * frame.ScaleY) + 8);
        for (var y = 0; y < before.Height; y++)
            for (var x = 0; x < before.Width; x++)
                if (before.Pixels[y * before.Width + x] != frame.Image.Picture.Pixels[y * before.Width + x])
                {
                    changed++;
                    if (!scaled.Contains(x, y)) changedOutside++;
                }
        Assert.True(changed > 20, "The digits should have changed.");
        Assert.Equal(0, changedOutside);
    }

    [Fact]
    public void The_same_reading_twice_draws_nothing()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(), Reading());
        rig.Clock.Drain();
        var frame = rig.Frames[^1];
        rig.Service.UpdateConsole(frame, Reading());       // what the picture was drawn with
        rig.Clock.Drain();
        Assert.Empty(rig.ConsoleDraws);
        rig.Service.UpdateConsole(frame, Reading(minute: 59));
        rig.Clock.Drain();
        rig.Service.UpdateConsole(frame, Reading(minute: 59));
        rig.Clock.Drain();
        Assert.Single(rig.ConsoleDraws);
    }

    [Fact]
    public void Readings_that_arrive_while_one_is_drawn_are_held_and_the_newest_is_drawn_next()
    {
        using var rig = new Rig(null, deferred: true);
        rig.Service.Request("A", Spec(), Reading());
        rig.Settle();
        var frame = rig.Frames[^1];
        rig.Service.UpdateConsole(frame, Reading(minute: 1));
        rig.Service.UpdateConsole(frame, Reading(minute: 2));
        rig.Service.UpdateConsole(frame, Reading(minute: 3));
        rig.Service.UpdateConsole(frame, Reading(minute: 4));
        Assert.Equal(1, rig.Later.Work.Count);
        rig.Settle();
        Assert.Equal(2, rig.ConsoleDraws.Count);
        Assert.Equal(4, frame.LastConsole!.Value.Minute);
        Assert.Equal(2, frame.Revision);
    }

    [Fact]
    public void A_picture_read_from_disk_gets_its_clock_drawn_too()
    {
        var folder = _dir.File("cache");
        using (var first = new Rig(folder))
        {
            first.Service.Request("A", Spec(), Reading(minute: 41));
            first.Clock.Drain();
        }
        using var rig = new Rig(folder);
        rig.Service.Request("A", Spec(), Reading(minute: 41));
        rig.Clock.Drain();
        var frame = rig.Frames[^1];
        Assert.True(frame.FromCache);
        var before = frame.Image.Picture.Clone();
        rig.Service.UpdateConsole(frame, Reading(minute: 12, second: 59));
        rig.Clock.Drain();
        Assert.Single(rig.ConsoleDraws);
        Assert.False(before.Pixels.AsSpan().SequenceEqual(frame.Image.Picture.Pixels), "The display should show the new time.");
    }

    [Fact]
    public void The_clock_is_left_alone_while_a_room_is_being_drawn()
    {
        using var rig = new Rig(null, deferred: true);
        rig.Service.Request("A", Spec(1), Reading());
        rig.Settle();
        var frame = rig.Frames[^1];
        rig.Service.Request("A", Spec(2), Reading());
        rig.Clock.Advance(TimeSpan.FromSeconds(1));      // the new picture is queued
        rig.Service.UpdateConsole(frame, Reading(minute: 5));
        Assert.Equal(1, rig.Later.Work.Count);            // only the room: the clock of a picture about to be replaced is not drawn
        rig.Settle();
        Assert.Empty(rig.ConsoleDraws);
    }

    [Fact]
    public void A_draft_has_no_live_clock()
    {
        using var rig = new Rig(null, deferred: true);
        rig.Service.Request("A", Spec(), Reading());
        rig.Later.Work.Dequeue()();      // draws the draft and the picture; the delivery is not run yet
        rig.Clock.Drain();
        var draft = rig.Frames.First(f => f.IsDraft);
        rig.Service.UpdateConsole(draft, Reading(minute: 5));
        Assert.Equal(0, rig.Later.Work.Count);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- where things are

    [Fact]
    public void The_middle_of_each_object_hits_that_object()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(mode: QualityMode.Ultra, screen: new SizeI(640, 400)), Reading());
        rig.Clock.Drain();
        var frame = rig.Frames[^1];
        foreach (var o in new[] { RoomObject.Console, RoomObject.PostBox, RoomObject.AllAppsPlate })
        {
            var r = frame.BoundsOf(o);
            Assert.Equal(o, frame.ObjectAt(r.Center.X, r.Center.Y));
        }
        Assert.Equal(RoomObject.Desk, frame.ObjectAt(frame.Screen.Width / 2f, frame.Screen.Height / 2f + 20));
        Assert.Equal(RoomObject.Desk, frame.ObjectAt(-5, -5));
        Assert.Equal(RoomObject.Desk, frame.ObjectAt(100000, 100000));
        Assert.Equal(RoomObject.Desk, frame.ObjectAt(float.NaN, 3));
    }

    [Fact]
    public void The_four_console_buttons_are_in_order_apart_and_on_the_console()
    {
        using var rig = new Rig(null);
        rig.Service.Request("A", Spec(mode: QualityMode.Ultra, screen: new SizeI(960, 600)), Reading());
        rig.Clock.Drain();
        var frame = rig.Frames[^1];
        var buttons = Enumerable.Range(0, 4).Select(frame.ConsoleButtonRect).ToArray();
        Assert.True(buttons.All(b => !b.IsEmpty), "All four are in the picture.");
        Assert.True(buttons[0].X < buttons[1].X && buttons[2].X < buttons[3].X, "Clock and memo are left of day and power.");
        Assert.True(buttons[0].Y < buttons[2].Y && buttons[1].Y < buttons[3].Y, "Clock and day are above memo and power.");
        for (var i = 0; i < 4; i++)
        {
            for (var j = i + 1; j < 4; j++)
                Assert.False(Overlaps(buttons[i], buttons[j]), $"Buttons {i} and {j} overlap.");
            Assert.Equal(RoomObject.Console, frame.ObjectAt(buttons[i].Center.X, buttons[i].Center.Y));
            Assert.True(frame.BoundsOf(RoomObject.Console).Inflate(1).Contains(buttons[i].Center), $"Button {i} is on the console.");
        }
    }

    private static bool Overlaps(RectF a, RectF b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    [Fact]
    public void Things_are_in_the_same_place_on_the_screen_whatever_the_quality()
    {
        using var rig = new Rig(null);
        var screen = new SizeI(960, 600);
        rig.Service.Request("fine", Spec(1, screen, QualityMode.Ultra), Reading());
        rig.Service.Request("coarse", Spec(1, screen, QualityMode.Low), Reading());
        rig.Clock.Drain();
        var fine = rig.Service.Current("fine")!;
        var coarse = rig.Service.Current("coarse")!;
        Assert.True(coarse.Image.Width < fine.Image.Width);
        foreach (var o in new[] { RoomObject.Console, RoomObject.PostBox, RoomObject.ControlPanel })
        {
            var a = fine.BoundsOf(o);
            var b = coarse.BoundsOf(o);
            Assert.True(Math.Abs(a.X - b.X) < 6 && Math.Abs(a.Y - b.Y) < 6 && Math.Abs(a.Width - b.Width) < 8 && Math.Abs(a.Height - b.Height) < 8, $"{o}: {a} against {b}");
        }
    }

    [Fact]
    public void The_console_reading_for_a_twelve_hour_clock_shows_one_to_twelve()
    {
        Assert.Equal(12, ConsoleReading.At(new DateTime(2026, 1, 1, 0, 5, 0), false, 50, false).Hour);
        Assert.Equal(12, ConsoleReading.At(new DateTime(2026, 1, 1, 12, 5, 0), false, 50, false).Hour);
        Assert.Equal(9, ConsoleReading.At(new DateTime(2026, 1, 1, 21, 5, 0), false, 50, false).Hour);
        Assert.Equal(21, ConsoleReading.At(new DateTime(2026, 1, 1, 21, 5, 0), true, 50, false).Hour);
        Assert.Equal(0, ConsoleReading.At(new DateTime(2026, 1, 1, 0, 5, 0), true, 50, false).Hour);
        Assert.Equal(100, ConsoleReading.At(DateTime.Now, true, 400, false).VolumePercent);
        Assert.Equal(0, ConsoleReading.At(DateTime.Now, true, -3, false).VolumePercent);
        Assert.True(ConsoleReading.At(new DateTime(2026, 1, 1, 1, 1, 2), true, 1, false).Colon != ConsoleReading.At(new DateTime(2026, 1, 1, 1, 1, 3), true, 1, false).Colon, "The colon blinks.");
    }
}
