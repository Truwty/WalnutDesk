using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Rendering.Stage;
using WalnutDesk.Rendering.Stage.Furniture;

namespace WalnutDesk.Core.Tests;

/// <summary>
/// The four pieces of furniture (the console, the bookcase, the post box, the drawer). Each is built round the layout of the panel that sits on it, so the first thing to
/// get right is that the picture is remade whenever the layout changes (the signature) and the second that every control stands where its widget is: the buttons, the dial
/// and the scope that the panel paints on top of the picture have to be on the parts the picture drew for them.
/// </summary>
public class FurnitureSetTests
{
    // the fixtures: small plans (200 by 150) with every part where a real panel puts it, only smaller

    private static ControlPanelPlan TheConsole() => new()
    {
        Width = 200, Height = 150,
        Face = new RectF(20, 14, 160, 120), Shelf = new RectF(28, 20, 144, 36),
        Windows = new[] { new RectF(80, 24, 30, 24), new RectF(116, 24, 30, 24) },
        Scope = new RectF(34, 22, 32, 32), Dial = new RectF(34, 66, 40, 40),
        Slots = new[] { new RectF(88, 72, 76, 5), new RectF(88, 92, 76, 5) },
        Keys = new[] { new RectF(36, 110, 16, 16), new RectF(62, 110, 16, 16), new RectF(88, 110, 16, 16), new RectF(114, 110, 16, 16) },
    };

    private static BookcasePlan TheBookcase(WoodFinish? wood = null) => new()
    {
        Wood = wood ?? WoodFinish.Default,
        Width = 200, Height = 150,
        Cabinet = new RectF(8, 6, 184, 136), Header = new RectF(8, 6, 184, 20), Base = new RectF(8, 126, 184, 16), Opening = new RectF(20, 30, 160, 94),
        Planks = new[] { new RectF(20, 76, 160, 5), new RectF(20, 118, 160, 5) },
        Binders = new[] { new RectF(30, 40, 24, 36), new RectF(60, 40, 24, 36), new RectF(90, 82, 24, 36) },
        Plates = new[] { new RectF(34, 50, 16, 10), new RectF(64, 50, 16, 10), new RectF(94, 92, 16, 10) },
        Covers = new[] { new Vector3(0.6f, 0.2f, 0.2f), new Vector3(0.2f, 0.4f, 0.6f), new Vector3(0.3f, 0.5f, 0.3f) },
    };

    private static PostBoxPlan ThePostBox() => new()
    {
        Width = 200, Height = 150,
        Box = new RectF(30, 10, 140, 130), Lid = new RectF(30, 10, 140, 34), Opening = new RectF(48, 56, 104, 54), Flap = new RectF(40, 118, 120, 18),
        Plate = new RectF(50, 16, 100, 20),
    };

    private static DrawerPlan TheDrawer(WoodFinish? wood = null) => new()
    {
        Wood = wood ?? WoodFinish.Default,
        Width = 200, Height = 150,
        Outer = new RectF(10, 8, 180, 120), Felt = new RectF(20, 24, 160, 70), Board = new RectF(10, 100, 180, 28), Handle = new RectF(80, 108, 40, 8),
    };

    private static (float X, float Y) Middle(RectF r) => (r.X + r.Width / 2f, r.Y + r.Height / 2f);

    private static string Who(StageImage image, StageScene scene, RectF where)
    {
        var (x, y) = Middle(where);
        var id = image.BodyAt((int)x, (int)y);
        // the keys, windows, binders and so on are numbered (key0, key1 ...): the tests speak of the kind
        return id == 0 ? "nothing" : scene.Bodies[id - 1].Name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
    }

    // ------------------------------------------------------------------------------------------------------------------------------- signatures

    [Fact]
    public void A_plan_is_known_by_its_signature_so_equal_plans_share_a_picture_and_any_change_makes_a_new_one()
    {
        var sizes = new HashSet<string>();
        void Distinct(string what, string baseline, string changed)
        {
            Assert.True(baseline != changed, $"{what}: the picture would not be remade");
            sizes.Add(changed);
        }

        // the same plan twice gives the same signature
        Assert.Equal(TheConsole().Signature(), TheConsole().Signature());
        Assert.Equal(TheBookcase().Signature(), TheBookcase().Signature());
        Assert.Equal(ThePostBox().Signature(), ThePostBox().Signature());
        Assert.Equal(TheDrawer().Signature(), TheDrawer().Signature());

        // the four kinds of furniture never share a picture
        Assert.Equal(4, new[] { TheConsole().Signature(), TheBookcase().Signature(), ThePostBox().Signature(), TheDrawer().Signature() }.Distinct().Count());

        var c = TheConsole().Signature();
        var cp = TheConsole();
        Distinct("console size", c, new ControlPanelPlan { Width = 201, Height = 150, Face = cp.Face, Shelf = cp.Shelf, Dial = cp.Dial, Windows = cp.Windows, Scope = cp.Scope, Slots = cp.Slots, Keys = cp.Keys }.Signature());
        Distinct("console scale", c, new ControlPanelPlan { Width = 200, Height = 150, Scale = 1.5f, Face = cp.Face, Shelf = cp.Shelf, Dial = cp.Dial, Windows = cp.Windows, Scope = cp.Scope, Slots = cp.Slots, Keys = cp.Keys }.Signature());
        Distinct("console without its scope", c, new ControlPanelPlan { Width = 200, Height = 150, Face = cp.Face, Shelf = cp.Shelf, Dial = cp.Dial, Windows = cp.Windows, Scope = null, Slots = cp.Slots, Keys = cp.Keys }.Signature());
        Distinct("console dial moved", c, new ControlPanelPlan { Width = 200, Height = 150, Face = cp.Face, Shelf = cp.Shelf, Dial = new RectF(40, 66, 40, 40), Windows = cp.Windows, Scope = cp.Scope, Slots = cp.Slots, Keys = cp.Keys }.Signature());
        Distinct("console one key fewer", c, new ControlPanelPlan { Width = 200, Height = 150, Face = cp.Face, Shelf = cp.Shelf, Dial = cp.Dial, Windows = cp.Windows, Scope = cp.Scope, Slots = cp.Slots, Keys = cp.Keys.Take(3).ToArray() }.Signature());
        Distinct("console key colour", c, new ControlPanelPlan { Width = 200, Height = 150, Face = cp.Face, Shelf = cp.Shelf, Dial = cp.Dial, Windows = cp.Windows, Scope = cp.Scope, Slots = cp.Slots, Keys = cp.Keys, KeyColours = new[] { new Vector3(1f, 0f, 0f) } }.Signature());

        var b = TheBookcase();
        Distinct("bookcase binder added", b.Signature(), new BookcasePlan { Width = 200, Height = 150, Cabinet = b.Cabinet, Header = b.Header, Base = b.Base, Opening = b.Opening, Planks = b.Planks, Binders = b.Binders.Append(new RectF(120, 82, 24, 36)).ToArray(), Plates = b.Plates, Covers = b.Covers }.Signature());
        Distinct("bookcase cover colour", b.Signature(), new BookcasePlan { Width = 200, Height = 150, Cabinet = b.Cabinet, Header = b.Header, Base = b.Base, Opening = b.Opening, Planks = b.Planks, Binders = b.Binders, Plates = b.Plates, Covers = new[] { new Vector3(0.6f, 0.2f, 0.2f), new Vector3(0.2f, 0.4f, 0.6f), new Vector3(0.9f, 0.5f, 0.3f) } }.Signature());
        Distinct("bookcase planks", b.Signature(), new BookcasePlan { Width = 200, Height = 150, Cabinet = b.Cabinet, Header = b.Header, Base = b.Base, Opening = b.Opening, Planks = Array.Empty<RectF>(), Binders = b.Binders, Plates = b.Plates, Covers = b.Covers }.Signature());

        var p = ThePostBox();
        Distinct("post box lid", p.Signature(), new PostBoxPlan { Width = 200, Height = 150, Box = p.Box, Lid = new RectF(30, 10, 140, 40), Opening = p.Opening, Flap = p.Flap, Plate = p.Plate }.Signature());
        Distinct("post box flap", p.Signature(), new PostBoxPlan { Width = 200, Height = 150, Box = p.Box, Lid = p.Lid, Opening = p.Opening, Flap = new RectF(40, 120, 120, 18), Plate = p.Plate }.Signature());
        // the title plate on the lid is part of the picture: without it, or with it somewhere else, the picture is another one
        Distinct("post box without its plate", p.Signature(), new PostBoxPlan { Width = 200, Height = 150, Box = p.Box, Lid = p.Lid, Opening = p.Opening, Flap = p.Flap, Plate = null }.Signature());
        Distinct("post box plate moved", p.Signature(), new PostBoxPlan { Width = 200, Height = 150, Box = p.Box, Lid = p.Lid, Opening = p.Opening, Flap = p.Flap, Plate = new RectF(60, 16, 100, 20) }.Signature());

        var d = TheDrawer();
        Distinct("drawer handle", d.Signature(), new DrawerPlan { Width = 200, Height = 150, Outer = d.Outer, Felt = d.Felt, Board = d.Board, Handle = new RectF(70, 108, 40, 8) }.Signature());
        Distinct("drawer scale", d.Signature(), new DrawerPlan { Width = 200, Height = 150, Scale = 2f, Outer = d.Outer, Felt = d.Felt, Board = d.Board, Handle = d.Handle }.Signature());
        Distinct("drawer size", d.Signature(), new DrawerPlan { Width = 200, Height = 151, Outer = d.Outer, Felt = d.Felt, Board = d.Board, Handle = d.Handle }.Signature());

        // and none of the changes happens to land on the picture of another
        Assert.Equal(16, sizes.Count);
    }

    [Fact]
    public void The_wood_the_person_chose_is_part_of_the_drawer_and_the_bookcase_so_a_change_of_it_is_a_new_picture()
    {
        var woods = new[]
        {
            WoodFinish.Default,
            new WoodFinish(20260, 0.9f, 1f),         // a darker wood
            new WoodFinish(20260, 0.46f, 1f),        // a hundredth darker
            new WoodFinish(20260, 0.45f, 1.6f),      // a stronger grain
            new WoodFinish(7, 0.45f, 1f),            // another piece of the same wood
        };
        Assert.Equal(woods.Length, woods.Select(w => TheDrawer(w).Signature()).Distinct().Count());
        Assert.Equal(woods.Length, woods.Select(w => TheBookcase(w).Signature()).Distinct().Count());

        // not saying which wood is saying the usual one, and the same wood twice is one picture
        Assert.Equal(TheDrawer().Signature(), TheDrawer(WoodFinish.Default).Signature());
        Assert.Equal(TheBookcase().Signature(), TheBookcase(WoodFinish.Default).Signature());
        Assert.Equal(TheDrawer(woods[1]).Signature(), TheDrawer(new WoodFinish(20260, 0.9f, 1f)).Signature());
    }

    [Fact]
    public void The_default_wood_is_the_wood_of_the_default_room()
    {
        // the settings' defaults and the furniture's must not drift apart: with nothing chosen, the desk and what stands on it are one walnut
        var room = new WalnutDesk.Settings.RoomSettings();
        Assert.Equal(room.Seed, WoodFinish.Default.Seed);
        Assert.Equal((float)room.WoodTone, WoodFinish.Default.Tone);
        Assert.Equal((float)room.Grain, WoodFinish.Default.Grain);
        var look = new StageLook();
        Assert.Equal(WoodFinish.Default.Seed, look.Seed);
        Assert.Equal(WoodFinish.Default.Tone, look.WoodTone);
        Assert.Equal(WoodFinish.Default.Grain, look.Grain);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the scenes

    [Fact]
    public void The_drawer_and_the_bookcase_are_drawn_in_the_wood_they_are_given_and_it_is_darker_when_the_tone_is_higher()
    {
        var light = new WoodFinish(20260, 0.05f, 1f);
        var dark = new WoodFinish(20260, 0.95f, 1f);

        // the look of the scene carries the wood, for both pieces
        Assert.Equal(0.05f, DrawerSet.Create(TheDrawer(light)).Look.WoodTone);
        Assert.Equal(0.95f, BookcaseSet.Create(TheBookcase(dark)).Look.WoodTone);
        Assert.Equal(7, DrawerSet.Create(TheDrawer(new WoodFinish(7, 0.45f, 1f))).Look.Seed);
        Assert.Equal(1.6f, BookcaseSet.Create(TheBookcase(new WoodFinish(20260, 0.45f, 1.6f))).Look.Grain);

        // and it shows on the picture: the same board in a dark wood is darker than in a light one
        static double Brightness(StageScene scene, string body)
        {
            var image = new StageTracer(scene).Render(default, 2);
            var id = scene.Bodies.First(b => b.Name == body).Id;
            double sum = 0;
            var n = 0;
            for (var y = 0; y < image.Picture.Height; y++)
                for (var x = 0; x < image.Picture.Width; x++)
                    if (image.BodyAt(x, y) == id)
                    {
                        var c = image.Picture[x, y];
                        sum += ((c >> 16) & 255u) + ((c >> 8) & 255u) + (c & 255u);
                        n++;
                    }
            Assert.True(n > 200, $"the {body} is on the picture ({n} pixels)");
            return sum / n;
        }
        var drawerLight = Brightness(DrawerSet.Create(TheDrawer(light)), "board");
        var drawerDark = Brightness(DrawerSet.Create(TheDrawer(dark)), "board");
        Assert.True(drawerDark < drawerLight * 0.85, $"the drawer's board: {drawerDark:0} in a dark wood and {drawerLight:0} in a light one");
        var frameLight = Brightness(BookcaseSet.Create(TheBookcase(light)), "frame");
        var frameDark = Brightness(BookcaseSet.Create(TheBookcase(dark)), "frame");
        Assert.True(frameDark < frameLight * 0.85, $"the bookcase's frame: {frameDark:0} in a dark wood and {frameLight:0} in a light one");
    }

    [Fact]
    public void Each_set_makes_a_scene_the_size_of_its_plan_whose_bodies_are_numbered_and_named()
    {
        var scenes = new (string Name, StageScene Scene)[]
        {
            ("console", ControlPanelSet.Create(TheConsole()).Scene),
            ("bookcase", BookcaseSet.Create(TheBookcase())),
            ("post box", PostBoxSet.Create(ThePostBox())),
            ("drawer", DrawerSet.Create(TheDrawer())),
        };
        foreach (var (name, scene) in scenes)
        {
            Assert.Equal(200, scene.Camera.Width);
            Assert.Equal(150, scene.Camera.Height);
            Assert.True(scene.Bodies.Count >= 3, $"the {name} is made of {scene.Bodies.Count} parts");
            for (var i = 0; i < scene.Bodies.Count; i++)
            {
                Assert.Equal(i + 1, scene.Bodies[i].Id);
                Assert.False(string.IsNullOrWhiteSpace(scene.Bodies[i].Name), $"a part of the {name} has no name");
            }
            // the eye is above and in front of the furniture, and the plane z = 0 is its face
            Assert.True(scene.Camera.Eye.Z > 100f, $"the {name}'s eye is in front of the face");
            Assert.True(scene.Camera.Eye.Y > scene.Camera.Height * 0.5f, $"the {name}'s eye looks down on it");
        }
    }

    [Fact]
    public void A_scene_is_built_from_a_plan_alone_so_that_it_can_be_made_on_another_thread_and_made_twice_the_same()
    {
        var plan = TheDrawer();
        var first = new StageTracer(DrawerSet.Create(plan)).Render(default, 2);
        var second = new StageTracer(DrawerSet.Create(plan)).Render(default, 1);
        Assert.True(first.Picture.Pixels.AsSpan().SequenceEqual(second.Picture.Pixels), "two scenes from one plan give the same picture");
    }

    // ------------------------------------------------------------------------------------------------------------------------------- where things stand

    [Fact]
    public void The_console_has_its_keys_dial_scope_and_windows_on_the_spots_the_panel_paints_over()
    {
        var plan = TheConsole();
        var scene = ControlPanelSet.Create(plan).Scene;
        var image = new StageTracer(scene).Render(default, 2);

        foreach (var key in plan.Keys) Assert.True(Who(image, scene, key) is "key" or "keyring", $"a key at {key} is drawn as {Who(image, scene, key)}");
        Assert.True(Who(image, scene, plan.Dial) is "knob" or "dial", $"the dial is drawn as {Who(image, scene, plan.Dial)}");

        // the screen and the windows are holes in a brass bezel: the bezel round the hole is theirs, and through the hole is the black face of the shelf, under what the panel paints there
        var u = Math.Max(0.5f, plan.Scale);
        var scope = plan.Scope!.Value;
        Assert.Equal("scope", Who(image, scene, new RectF(scope.X + scope.Width / 2f, scope.Y - 3.5f * u, 0f, 0f)));
        Assert.True(Who(image, scene, scope) is "scope" or "shelf", $"through the screen is {Who(image, scene, scope)}");
        foreach (var window in plan.Windows)
        {
            Assert.Equal("window", Who(image, scene, new RectF(window.X + window.Width / 2f, window.Y - 4.5f * u, 0f, 0f)));
            Assert.True(Who(image, scene, window) is "window" or "shelf", $"through the window is {Who(image, scene, window)}");
        }
        Assert.Equal("console", Who(image, scene, new RectF(77, 85, 2, 2)));         // bare metal between the dial and the sliders

        // outside the plinth and the cheeks there is only the see-through background
        Assert.Equal(0u, image.Picture[1, 1] >> 24);
        Assert.Equal(0u, image.Picture[198, 1] >> 24);
    }

    [Fact]
    public void The_bookcase_has_its_binders_on_the_spots_the_panel_paints_their_labels_over_and_its_back_behind_the_gaps()
    {
        var plan = TheBookcase();
        var scene = BookcaseSet.Create(plan);
        var image = new StageTracer(scene).Render(default, 2);

        foreach (var binder in plan.Binders) Assert.Equal("binder", Who(image, scene, binder));
        Assert.Equal("back", Who(image, scene, new RectF(160, 44, 4, 4)));            // an empty part of the opening: the back of the case
        Assert.NotEqual("nothing", Who(image, scene, plan.Header));
        Assert.NotEqual("nothing", Who(image, scene, plan.Base));
        Assert.Equal(0u, image.Picture[1, 1] >> 24);
    }

    [Fact]
    public void The_post_box_has_its_lid_plate_and_flap_where_the_panel_paints_its_title_and_letters()
    {
        var plan = ThePostBox();
        var scene = PostBoxSet.Create(plan);
        var image = new StageTracer(scene).Render(default, 2);

        Assert.Equal("plate", Who(image, scene, plan.Plate!.Value));
        Assert.Equal("flap", Who(image, scene, plan.Flap));
        Assert.True(Who(image, scene, new RectF(52, 76, 4, 4)) is "inside" or "body", "the opening is the dark inside of the box");
        Assert.Equal("body", Who(image, scene, new RectF(34, 70, 4, 4)));             // the enamel at the side of the opening
        Assert.Equal(0u, image.Picture[1, 1] >> 24);
    }

    [Fact]
    public void The_post_box_without_a_plate_still_draws_and_the_plate_body_is_not_made()
    {
        var plan = new PostBoxPlan { Width = 200, Height = 150, Box = ThePostBox().Box, Lid = ThePostBox().Lid, Opening = ThePostBox().Opening, Flap = ThePostBox().Flap, Plate = null };
        var scene = PostBoxSet.Create(plan);
        Assert.DoesNotContain(scene.Bodies, b => b.Name == "plate");
        var image = new StageTracer(scene).Render(default, 2);
        Assert.NotEqual("nothing", Who(image, scene, plan.Lid));
    }

    [Fact]
    public void The_drawer_has_its_board_pull_and_felt_where_the_panel_paints_its_papers_and_label()
    {
        var plan = TheDrawer();
        var scene = DrawerSet.Create(plan);
        var image = new StageTracer(scene).Render(default, 2);

        Assert.Equal("pull", Who(image, scene, plan.Handle));
        Assert.Equal("board", Who(image, scene, new RectF(20, 120, 4, 4)));
        Assert.Equal("felt", Who(image, scene, new RectF(98, 58, 4, 4)));
        Assert.Equal(0u, image.Picture[1, 1] >> 24);
    }

    [Fact]
    public void The_furniture_stands_on_the_desk_and_throws_a_soft_shadow_into_the_picture_itself()
    {
        // the pictures carry their own shadow, so a panel needs no rectangle of shade under it: somewhere beside the piece the picture is part see-through, part shade
        foreach (var scene in new[] { PostBoxSet.Create(ThePostBox()), DrawerSet.Create(TheDrawer()), ControlPanelSet.Create(TheConsole()).Scene, BookcaseSet.Create(TheBookcase()) })
        {
            var image = new StageTracer(scene).Render(default, 2);
            var shade = 0;
            for (var y = 0; y < image.Height; y++)
                for (var x = 0; x < image.Width; x++)
                {
                    var alpha = image.Picture[x, y] >> 24;
                    if (image.BodyAt(x, y) == 0 && alpha is > 8 and < 250) shade++;
                }
            Assert.True(shade > 150, $"the picture has {shade} pixels of shadow that belong to no part");
        }
    }
}
