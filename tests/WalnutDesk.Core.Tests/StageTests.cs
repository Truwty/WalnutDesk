using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Rendering.Stage;

namespace WalnutDesk.Core.Tests;

/// <summary>
/// The eye of the 3D furniture. The plane z = 0 is the face of the thing being looked at and a point on it lands on the pixel with the same coordinates, so a layout worked
/// out in pixels is also a layout in the scene. These are the numbers behind that promise, and behind the claim that what stands out in front of the face really has depth:
/// move the eye and a near thing moves against a far one.
/// </summary>
public class StageCameraTests
{
    private static StageCamera Camera() => new(200, 120, new Vector3(96f, 160.8f, 324f));

    private static void Near(float expected, float actual, string what, float tolerance = 0.01f) =>
        Assert.True(MathF.Abs(expected - actual) <= tolerance, $"{what}: expected {expected}, was {actual}");

    [Fact]
    public void A_point_on_the_face_plane_lands_on_the_pixel_with_the_same_coordinates()
    {
        var camera = Camera();
        foreach (var (x, y) in new[] { (0f, 0f), (40f, 100f), (199f, 5f), (96f, 160.8f), (-30f, 250f) })
        {
            var p = camera.Project(new Vector3(x, y, 0f));
            Near(x, p.X, "x of " + x + "," + y);
            Near(camera.Height - y, p.Y, "y of " + x + "," + y);
        }
        Near(1f, camera.Scale(0f), "scale on the face");
    }

    [Fact]
    public void What_is_nearer_the_eye_looks_bigger_and_what_is_behind_the_face_looks_smaller()
    {
        var camera = Camera();
        Assert.True(camera.Scale(50f) > 1f, "nearer: bigger");
        Assert.True(camera.Scale(-50f) < 1f, "behind: smaller");
        Assert.True(camera.Scale(100f) > camera.Scale(50f), "the nearer, the bigger");
        Assert.True(camera.Scale(-100f) < camera.Scale(-50f), "the farther, the smaller");
    }

    [Fact]
    public void Project_and_Place_are_each_others_opposite_at_any_depth()
    {
        var camera = Camera();
        foreach (var z in new[] { -120f, -40f, 0f, 18f, 90f, 200f })
            foreach (var (px, py) in new[] { (0f, 0f), (17.5f, 99f), (100f, 60f), (199f, 119f) })
            {
                var at = camera.Place(px, py, z);
                var back = camera.Project(new Vector3(at.X, at.Y, z));
                Near(px, back.X, $"x at depth {z}");
                Near(py, back.Y, $"y at depth {z}");
            }
    }

    [Fact]
    public void The_front_face_of_a_FrontBox_lands_exactly_on_the_rectangle_it_was_made_for()
    {
        var camera = Camera();
        foreach (var front in new[] { 6f, 20f, 48f })
            foreach (var rect in new[] { new RectF(30f, 20f, 60f, 40f), new RectF(0f, 0f, 200f, 120f), new RectF(120.5f, 70.25f, 33f, 12f) })
            {
                var (centre, half) = camera.FrontBox(rect, front, 30f);
                Near(front, centre.Z + half.Z, "the front of the box is at the depth asked for");
                var topLeft = camera.Project(new Vector3(centre.X - half.X, centre.Y + half.Y, front));
                var bottomRight = camera.Project(new Vector3(centre.X + half.X, centre.Y - half.Y, front));
                Near(rect.X, topLeft.X, "left edge");
                Near(rect.Y, topLeft.Y, "top edge");
                Near(rect.Right, bottomRight.X, "right edge");
                Near(rect.Bottom, bottomRight.Y, "bottom edge");
            }
    }

    [Fact]
    public void Cover_is_where_a_flat_thing_at_some_depth_lands_on_the_picture()
    {
        var camera = Camera();
        var face = new RectF(40f, 30f, 80f, 20f);
        var onTheFace = camera.Cover(face, 0f);
        Near(face.X, onTheFace.X, "left");
        Near(face.Y, onTheFace.Y, "top");
        Near(face.Width, onTheFace.Width, "width");
        var near = camera.Cover(face, 40f);
        Assert.True(near.Width > face.Width * 1.1f, "at depth 40 it looks bigger");
        var far = camera.Cover(face, -40f);
        Assert.True(far.Width < face.Width * 0.9f, "at depth -40 it looks smaller");
    }

    [Fact]
    public void Moving_the_eye_moves_what_is_near_against_what_is_far_but_leaves_what_is_on_the_face_where_it_is()
    {
        var left = new StageCamera(200, 120, new Vector3(60f, 160.8f, 324f));
        var right = new StageCamera(200, 120, new Vector3(140f, 160.8f, 324f));
        var onFace = new Vector3(100f, 60f, 0f);
        var near = new Vector3(100f, 60f, 60f);
        var far = new Vector3(100f, 60f, -60f);

        Near(left.Project(onFace).X, right.Project(onFace).X, "what is on the face does not move");
        Near(left.Project(onFace).Y, right.Project(onFace).Y, "what is on the face does not move up or down");

        // the same two points, one near and one far, are side by side from one eye and apart from another: that is depth
        var gapLeft = left.Project(near).X - left.Project(far).X;
        var gapRight = right.Project(near).X - right.Project(far).X;
        Assert.True(MathF.Abs(gapLeft - gapRight) > 10f, $"the near point shifts against the far one when the eye moves (gaps {gapLeft} and {gapRight})");
        Assert.True(gapLeft > 0f && gapRight < 0f, "and from the left it lies to the right of the far one, from the right to the left");
    }

    [Fact]
    public void A_camera_is_never_smaller_than_one_pixel()
    {
        var camera = new StageCamera(0, -5, new Vector3(0f, 10f, 100f));
        Assert.Equal(1, camera.Width);
        Assert.Equal(1, camera.Height);
    }
}

/// <summary>What a scene holds, and how a second view of the same furniture shares it.</summary>
public class StageSceneTests
{
    private static StageScene Scene(StageCamera? camera = null) => new(camera ?? new StageCamera(120, 80, new Vector3(57.6f, 107.2f, 194.4f)), new StageLook());

    [Fact]
    public void Bodies_are_numbered_from_one_in_the_order_they_were_made_and_keep_their_names()
    {
        var scene = Scene();
        var a = scene.Body("first");
        var b = scene.Body("second");
        Assert.Equal(1, a.Id);
        Assert.Equal(2, b.Id);
        Assert.Equal("second", scene.Bodies[1].Name);
        Assert.Equal(2, scene.Bodies.Count);
    }

    [Fact]
    public void Materials_that_are_equal_are_one_material_and_the_first_is_the_plain_default()
    {
        var scene = Scene();
        Assert.Equal(1, scene.Materials.Count);
        var oak = new StageMaterial { Albedo = new Vector3(0.4f, 0.25f, 0.1f), Pattern = StagePattern.Wood };
        var first = scene.Material(oak);
        var again = scene.Material(oak with { });
        Assert.Equal(first, again);
        Assert.True(first > 0, "index 0 is the default material");
        var iron = scene.Material(new StageMaterial { Albedo = new Vector3(0.1f), Metal = 1f });
        Assert.True(iron != first);
        Assert.Equal(3, scene.Materials.Count);
    }

    [Fact]
    public void Viewed_shares_the_bodies_and_materials_and_the_light_but_has_an_eye_of_its_own()
    {
        var scene = Scene();
        var wood = scene.Material(new StageMaterial { Albedo = new Vector3(0.4f, 0.2f, 0.1f) });
        scene.Body("block").Box(new Vector3(60f, 40f, 0f), new Vector3(20f, 10f, 10f), 0f, wood);

        var other = new StageCamera(120, 80, new Vector3(100f, 150f, 194.4f));
        var seen = scene.Viewed(other);

        Assert.Same(other, seen.Camera);
        Assert.NotSame(scene.Camera, seen.Camera);
        Assert.Same(scene.Look, seen.Look);
        Assert.Equal(scene.Bodies.Count, seen.Bodies.Count);
        Assert.Same(scene.Bodies[0], seen.Bodies[0]);
        Assert.Equal(scene.Materials.Count, seen.Materials.Count);
    }
}

/// <summary>The renderer: where things land, what is left see-through, that a picture is the same every time, and that it can be stopped.</summary>
public class StageTracerTests
{
    private static readonly RectF Face = new(30f, 20f, 60f, 40f);

    private static StageScene Block(StageLook? look = null)
    {
        var camera = new StageCamera(120, 80, new Vector3(57.6f, 107.2f, 194.4f));
        var scene = new StageScene(camera, look ?? new StageLook { UnitsPerCm = 3f });
        var wood = scene.Material(new StageMaterial { Albedo = new Vector3(0.45f, 0.22f, 0.10f) });
        var (centre, half) = camera.FrontBox(Face, 20f, 30f);
        scene.Body("block").Box(centre, half, 0f, wood);
        return scene;
    }

    private static uint Alpha(StageImage image, int x, int y) => image.Picture[x, y] >> 24;

    [Fact]
    public void A_body_is_drawn_on_the_rectangle_it_was_built_for_and_everything_else_is_see_through()
    {
        var image = new StageTracer(Block()).Render(default, 2);
        Assert.Equal(120, image.Width);
        Assert.Equal(80, image.Height);

        // inside the front face, well away from its edges
        Assert.Equal(1, image.BodyAt(60, 40));
        Assert.Equal(255u, Alpha(image, 60, 40));
        Assert.Equal(1, image.BodyAt(33, 23));
        Assert.Equal(1, image.BodyAt(86, 56));

        // a few pixels outside it, on every side, there is nothing (the top face may show above the front a little, never beside or below it)
        Assert.Equal(0, image.BodyAt(25, 40));
        Assert.Equal(0, image.BodyAt(95, 40));
        Assert.Equal(0, image.BodyAt(60, 64));
        Assert.Equal(0, image.BodyAt(60, 12));
        Assert.Equal(0u, Alpha(image, 2, 2));
        Assert.Equal(0u, Alpha(image, 117, 77));

        // the body is found again by its bounds
        var bounds = image.Bounds[1];
        Assert.True(bounds.Left <= 31 && bounds.Right >= 89 && bounds.Top <= 22 && bounds.Bottom >= 58, $"the bounds {bounds} hold the face");
        Assert.True(bounds.Left >= 28 && bounds.Right <= 92 && bounds.Bottom <= 62, $"the bounds {bounds} do not run far beyond it");
        Assert.Equal(0, image.BodyAt(-1, 5));
        Assert.Equal(0, image.BodyAt(5, 500));
    }

    [Fact]
    public void The_same_scene_is_drawn_the_same_every_time_and_on_any_number_of_processors()
    {
        var scene = Block();
        var one = new StageTracer(scene).Render(default, 1);
        var again = new StageTracer(scene).Render(default, 1);
        var many = new StageTracer(scene).Render(default, 3);
        Assert.True(one.Picture.Pixels.AsSpan().SequenceEqual(again.Picture.Pixels), "drawn twice on one processor");
        Assert.True(one.Picture.Pixels.AsSpan().SequenceEqual(many.Picture.Pixels), "drawn on one processor and on three: a cached picture must not depend on the machine");
        Assert.True(one.Owners.AsSpan().SequenceEqual(many.Owners), "and the same body owns each pixel");
    }

    [Fact]
    public void A_drawing_that_is_no_longer_wanted_can_be_stopped_and_says_so()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => new StageTracer(Block()).Render(stop.Token, 2));
    }

    [Fact]
    public void Another_eye_gives_another_picture_of_the_same_furniture_and_leaves_the_first_scene_alone()
    {
        var scene = Block();
        var before = new StageTracer(scene).Render(default, 2);
        var eye = new StageCamera(120, 80, new Vector3(110f, 150f, 194.4f));
        var other = new StageTracer(scene.Viewed(eye)).Render(default, 2);
        var after = new StageTracer(scene).Render(default, 2);

        Assert.False(before.Picture.Pixels.AsSpan().SequenceEqual(other.Picture.Pixels), "from another eye the picture is not the same");
        Assert.True(before.Picture.Pixels.AsSpan().SequenceEqual(after.Picture.Pixels), "and looking from there changed nothing in the first scene");

        // the front face stands 20 in front of the face plane, so when the eye moves it slides against what lies on the plane: that is the depth of the thing
        var (centre, half) = scene.Camera.FrontBox(Face, 20f, 30f);
        var left = eye.Project(new Vector3(centre.X - half.X, centre.Y, 20f)).X;
        var right = eye.Project(new Vector3(centre.X + half.X, centre.Y, 20f)).X;
        Assert.True(left < Face.X - 3f && right < Face.Right - 3f, $"the face has slid to the left, to {left}..{right}");
        Assert.Equal(0, before.BodyAt(26, 40));
        Assert.Equal(1, other.BodyAt(26, 40));
        Assert.Equal(1, before.BodyAt(89, 40));
        Assert.Equal(0, other.BodyAt(89, 40));
    }
}
