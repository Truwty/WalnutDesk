using System.Numerics;
using WalnutDesk.Components.Furniture;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Rendering.Stage;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

/// <summary>
/// The studio that draws the 3D furniture off the interface thread and keeps the pictures. Drawing a piece takes a second or two, so what matters here is not the picture
/// but the manners: nothing is drawn twice, a panel that was resized does not wait for a picture it no longer wants, the panel being looked at goes before one being
/// got ready, a scene that cannot be drawn is given up on, and nothing arrives after the studio has been shut.
/// </summary>
public class FurnitureStudioTests
{
    /// <summary>A studio whose "drawing" is a stand-in that notes what it was asked to draw, with the other thread either immediate or held back until a test lets it run.</summary>
    private sealed class Rig
    {
        public readonly FakeScheduler Scheduler = new();
        public readonly MemoryLog Log = new();
        public readonly List<string> Attempts = new();    // every scene the stand-in was handed
        public readonly List<string> Drawn = new();       // the ones it finished
        public readonly List<int> Threads = new();
        public Action? Waiting;                           // the work handed to the "other thread" and not yet run
        public Action? DuringDrawing;                     // something to do while a picture is being drawn
        public int Raised;
        public readonly FurnitureStudio Studio;

        public Rig(bool immediate, int keep = 10, int threads = 3, string? failing = null)
        {
            Studio = new FurnitureStudio(Scheduler, Log, immediate ? work => work() : work => Waiting = work, threads, keep, (scene, cancel, count) =>
            {
                var key = scene.Bodies[0].Name;       // each scene holds one body, named after the picture it is for
                Attempts.Add(key);
                if (key == failing) throw new InvalidOperationException("this scene cannot be drawn");
                DuringDrawing?.Invoke();
                cancel.ThrowIfCancellationRequested();
                Drawn.Add(key);
                Threads.Add(count);
                var picture = new PixelBuffer(4, 3);
                picture.Clear(0xFF112233u);
                return picture;
            });
            Studio.Ready += () => Raised++;
        }

        public static StageScene Scene(string key)
        {
            var scene = new StageScene(new StageCamera(4, 3, new Vector3(2f, 3f, 10f)), new StageLook());
            scene.Body(key);
            return scene;
        }

        public FurnitureShot? Ask(string slot, string key) => Studio.Get(slot, key, () => Scene(key));

        /// <summary>Lets the held-back work run, as the other thread would.</summary>
        public void RunTheOtherThread()
        {
            var work = Waiting;
            Waiting = null;
            work?.Invoke();
        }
    }

    [Fact]
    public void A_picture_is_drawn_once_kept_and_announced_on_the_interface_thread()
    {
        var rig = new Rig(immediate: true, threads: 3);
        var shot = rig.Ask("drawer", "k1");

        Assert.NotNull(shot);
        Assert.Equal("k1", shot!.Key);
        Assert.Equal(4, shot.Picture.Width);
        Assert.Equal(1, rig.Drawn.Count);
        Assert.Equal(3, rig.Threads[0]);
        Assert.Equal(0, rig.Raised);          // the news waits for the interface thread...
        rig.Scheduler.Drain();
        Assert.Equal(1, rig.Raised);          // ...and comes once

        // asking again gives the same picture and draws nothing
        Assert.Same(shot, rig.Ask("drawer", "k1"));
        Assert.Same(shot, rig.Studio.Peek("k1"));
        Assert.Equal(1, rig.Attempts.Count);
        Assert.Equal(1, rig.Studio.Count);
        Assert.Equal(0, rig.Studio.Pending);
        Assert.True(rig.Log.Has("furniture", "drawn"));
        rig.Scheduler.Drain();
        Assert.Equal(1, rig.Raised);
    }

    [Fact]
    public void A_picture_that_is_not_ready_is_null_and_the_scene_is_built_only_on_the_drawing_thread()
    {
        var rig = new Rig(immediate: false);
        var built = false;
        Assert.Null(rig.Studio.Get("post", "k1", () => { built = true; return Rig.Scene("k1"); }));
        Assert.False(built);                       // asking costs the interface thread nothing
        Assert.Null(rig.Studio.Peek("k1"));
        Assert.True(rig.Studio.Pending > 0);
        Assert.NotNull(rig.Waiting);

        rig.RunTheOtherThread();
        Assert.True(built);
        Assert.Equal(new[] { "k1" }, rig.Drawn);
        Assert.NotNull(rig.Studio.Peek("k1"));
        Assert.NotNull(rig.Ask("post", "k1"));
        Assert.Equal(0, rig.Studio.Pending);
        rig.Scheduler.Drain();
        Assert.Equal(1, rig.Raised);
    }

    [Fact]
    public void A_newer_request_from_the_same_panel_replaces_an_older_one_that_has_not_been_drawn()
    {
        var rig = new Rig(immediate: false);
        Assert.Null(rig.Ask("control", "before-resize"));
        Assert.Null(rig.Ask("control", "after-resize"));

        rig.RunTheOtherThread();
        Assert.Equal(new[] { "after-resize" }, rig.Drawn);     // the old one was never drawn
        Assert.Equal(1, rig.Attempts.Count);
        Assert.Null(rig.Studio.Peek("before-resize"));
        Assert.NotNull(rig.Studio.Peek("after-resize"));
    }

    [Fact]
    public void A_newer_request_stops_an_older_one_that_is_being_drawn_and_its_picture_is_not_kept()
    {
        var rig = new Rig(immediate: true);
        // while the first picture is being drawn the panel is resized and asks for another: the first is cancelled, the second is drawn next
        rig.DuringDrawing = () =>
        {
            if (rig.Attempts.Count != 1) return;
            Assert.Null(rig.Ask("control", "after-resize"));
        };
        Assert.Null(rig.Ask("control", "before-resize"));   // null: it was cancelled while it was drawn

        Assert.Equal(new[] { "before-resize", "after-resize" }, rig.Attempts);
        Assert.Equal(new[] { "after-resize" }, rig.Drawn);
        Assert.Null(rig.Studio.Peek("before-resize"));
        Assert.NotNull(rig.Studio.Peek("after-resize"));
        Assert.Equal(1, rig.Studio.Count);
    }

    [Fact]
    public void A_request_that_is_asked_for_again_goes_to_the_front_so_the_panel_in_view_is_drawn_first()
    {
        var held = new Rig(immediate: false);
        held.Ask("a", "ka");
        held.Ask("b", "kb");
        held.Ask("c", "kc");
        held.RunTheOtherThread();
        Assert.Equal(new[] { "kc", "kb", "ka" }, held.Drawn);       // the newest first

        var asked = new Rig(immediate: false);
        asked.Ask("a", "ka");
        asked.Ask("b", "kb");
        asked.Ask("c", "kc");
        asked.Ask("a", "ka");                                       // the person goes back to the first one
        asked.RunTheOtherThread();
        Assert.Equal(new[] { "ka", "kc", "kb" }, asked.Drawn);
    }

    [Fact]
    public void Only_the_pictures_most_recently_wanted_are_kept()
    {
        var rig = new Rig(immediate: true, keep: 2);
        rig.Ask("s", "k1");
        rig.Ask("s", "k2");
        rig.Ask("s", "k3");
        Assert.Equal(2, rig.Studio.Count);
        Assert.Null(rig.Studio.Peek("k1"));                          // the oldest went
        Assert.NotNull(rig.Studio.Peek("k2"));
        Assert.NotNull(rig.Studio.Peek("k3"));

        rig.Ask("s", "k2");                                          // wanted again: it is now the freshest
        rig.Ask("s", "k4");
        Assert.Equal(2, rig.Studio.Count);
        Assert.NotNull(rig.Studio.Peek("k2"));
        Assert.Null(rig.Studio.Peek("k3"));
        Assert.NotNull(rig.Studio.Peek("k4"));
        Assert.Equal(new[] { "k1", "k2", "k3", "k4" }, rig.Drawn);   // k2 was not drawn a second time
    }

    [Fact]
    public void Nothing_is_drawn_and_nothing_is_shown_when_the_computer_says_to_keep_the_flat_drawings()
    {
        var rig = new Rig(immediate: true);
        var shot = rig.Ask("s", "k1");
        Assert.NotNull(shot);

        rig.Studio.Allowed = () => false;
        Assert.Null(rig.Ask("s", "k1"));                             // not even the picture that is already there
        Assert.Null(rig.Ask("s", "k2"));
        Assert.Equal(1, rig.Attempts.Count);
        Assert.Equal(0, rig.Studio.Pending);

        rig.Studio.Allowed = () => true;
        Assert.Same(shot, rig.Ask("s", "k1"));
        Assert.NotNull(rig.Ask("s", "k2"));
        Assert.Equal(2, rig.Attempts.Count);
    }

    [Fact]
    public void A_scene_that_cannot_be_drawn_is_given_up_on_without_trying_again_and_the_others_still_are()
    {
        var rig = new Rig(immediate: true, failing: "bad");
        Assert.Null(rig.Ask("s", "bad"));
        Assert.True(rig.Log.Snapshot().Any(e => e.Level == LogLevel.Warn && e.Area == "furniture" && e.Event == "failed"), "the failure is in the log");
        Assert.Null(rig.Ask("s", "bad"));
        Assert.Null(rig.Ask("s", "bad"));
        Assert.Equal(1, rig.Attempts.Count);                         // asked three times, tried once
        Assert.NotNull(rig.Ask("s", "good"));
        Assert.Equal(0, rig.Studio.Pending);

        // a scene that cannot even be built is treated the same way
        Assert.Null(rig.Studio.Get("s", "unbuildable", () => throw new InvalidOperationException("no scene")));
        Assert.Null(rig.Studio.Get("s", "unbuildable", () => throw new InvalidOperationException("no scene")));
        Assert.NotNull(rig.Ask("s", "after"));
    }

    [Fact]
    public void Nothing_is_kept_or_announced_once_the_studio_has_been_shut()
    {
        // shut while the work is waiting for its thread
        var waiting = new Rig(immediate: false);
        waiting.Ask("s", "k1");
        waiting.Studio.Dispose();
        waiting.RunTheOtherThread();
        Assert.Equal(0, waiting.Attempts.Count);
        Assert.Equal(0, waiting.Studio.Count);
        Assert.Null(waiting.Ask("s", "k2"));

        // shut while a picture is being drawn
        var drawing = new Rig(immediate: true);
        drawing.DuringDrawing = () => drawing.Studio.Dispose();
        Assert.Null(drawing.Ask("s", "k1"));
        Assert.Equal(0, drawing.Studio.Count);
        drawing.Scheduler.Drain();
        Assert.Equal(0, drawing.Raised);

        // shut after a picture was announced but before the interface thread heard of it
        var late = new Rig(immediate: true);
        Assert.NotNull(late.Ask("s", "k1"));
        late.Studio.Dispose();
        late.Scheduler.Drain();
        Assert.Equal(0, late.Raised);
        late.Studio.Dispose();                                       // shutting twice is harmless
    }

    [Fact]
    public void The_studio_counts_what_it_has_drawn_and_what_it_could_not_for_the_diagnostics_page()
    {
        var rig = new Rig(immediate: true, failing: "bad");
        Assert.Equal(0, rig.Studio.Statistics.Drawn);
        Assert.Equal(0L, rig.Studio.Statistics.LastMilliseconds);
        Assert.Equal(0, rig.Studio.Statistics.Failed);

        Assert.NotNull(rig.Ask("a", "k1"));
        Assert.NotNull(rig.Ask("b", "k2"));
        Assert.NotNull(rig.Ask("a", "k1"));                          // asking again for a picture that is kept draws nothing and counts nothing
        Assert.Null(rig.Ask("c", "bad"));
        Assert.Null(rig.Ask("c", "bad"));                            // and a scene given up on is counted once

        var (drawn, last, failed) = rig.Studio.Statistics;
        Assert.Equal(2, drawn);
        Assert.True(last >= 0L, "the time of the last picture is known");
        Assert.Equal(1, failed);
    }

    [Fact]
    public void Without_a_stand_in_the_real_renderer_draws_the_scene_at_the_size_of_its_camera()
    {
        var scheduler = new FakeScheduler();
        using var studio = new FurnitureStudio(scheduler, null, work => work(), threads: 2);
        var camera = new StageCamera(60, 40, new Vector3(28.8f, 53.6f, 97.2f));
        StageScene Build()
        {
            var scene = new StageScene(camera, new StageLook { UnitsPerCm = 3f });
            var wood = scene.Material(new StageMaterial { Albedo = new Vector3(0.45f, 0.22f, 0.10f) });
            var (centre, half) = camera.FrontBox(new RectF(15f, 10f, 30f, 20f), 10f, 15f);
            scene.Body("block").Box(centre, half, 0f, wood);
            return scene;
        }

        var shot = studio.Get("s", "real", Build);
        Assert.NotNull(shot);
        Assert.Equal(60, shot!.Picture.Width);
        Assert.Equal(40, shot.Picture.Height);
        Assert.Equal(255u, shot.Picture[30, 20] >> 24);              // the block is solid in the middle
        Assert.Equal(0u, shot.Picture[1, 1] >> 24);                  // and the rest of the picture is see-through
        Assert.True(shot.Milliseconds >= 0);
    }
}
