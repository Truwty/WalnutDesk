using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Core.Tests;

/// <summary>How a page that is taller than its window brings the control that has the keyboard into view (whole, if it can be), and how the panel says what is in view.</summary>
public class ScrollerRevealTests
{
    [Fact]
    public void Revealing_scrolls_the_least_that_shows_the_stretch()
    {
        var s = new Scroller { View = 100f, Content = 500f };
        s.Reveal(20f, 60f);
        Assert.Equal(0f, s.Offset);                                    // already in view
        s.Reveal(150f, 190f);
        Assert.Equal(90f, s.Offset);                                   // below: its lower edge at the lower edge of the view
        s.Reveal(120f, 160f);
        Assert.Equal(90f, s.Offset);                                   // inside the view now (90 to 190)
        s.Reveal(20f, 60f);
        Assert.Equal(20f, s.Offset);                                   // above: its upper edge at the upper edge
    }

    [Fact]
    public void A_stretch_that_is_all_the_view_holds_or_more_shows_its_beginning()
    {
        var s = new Scroller { View = 100f, Content = 500f };
        s.Set(200f);
        s.Reveal(40f, 300f);
        Assert.Equal(40f, s.Offset);                                   // more than fits: the start of it, not the end
        s.Reveal(300f, 400f);
        Assert.Equal(300f, s.Offset);                                  // exactly the view
        s.Reveal(0f, 100f);
        Assert.Equal(0f, s.Offset);
    }

    [Fact]
    public void The_offset_never_leaves_the_content_and_an_unplaced_view_does_not_throw()
    {
        var s = new Scroller { View = 100f, Content = 500f };
        s.Reveal(480f, 520f);
        Assert.Equal(400f, s.Offset);                                  // the end of the content
        s.By(-1000f);
        Assert.Equal(0f, s.Offset);
        s.By(1000f);
        Assert.Equal(400f, s.Offset);

        var none = new Scroller();
        none.Reveal(10f, 20f);
        none.By(5f);
        Assert.Equal(0f, none.Offset);
        Assert.False(none.Needed);
    }
}

public class ScrollingPageTests
{
    /// <summary>A page of buttons of the given heights one above another with 10 px between, in a view of the given height.</summary>
    private static (UiRig Rig, ScrollView View, List<Button> Buttons) Page(float viewHeight, params float[] heights)
    {
        var rig = new UiRig(width: 400, height: 500);
        var view = rig.Place(new ScrollView(), 0, 0, 300, viewHeight);
        var buttons = heights.Select((_, i) => view.Add(new Button("B" + i))).ToList();
        view.LayoutContent = area =>
        {
            var y = area.Y;
            for (var i = 0; i < buttons.Count; i++)
            {
                buttons[i].Bounds = new RectF(area.X + 10, y, 100, heights[i]);
                y += heights[i] + 10;
            }
            return y - area.Y;
        };
        view.Relayout(rig.Ui);
        return (rig, view, buttons);
    }

    [Fact]
    public void A_control_that_would_fit_whole_is_shown_whole_even_when_there_is_no_room_for_a_margin_round_it()
    {
        var (rig, _, b) = Page(205f, 100f, 204f, 300f);
        rig.Key(Keys.Tab);
        rig.Key(Keys.Tab);
        Assert.Equal(b[1], rig.Root.Focused);
        Assert.True(b[1].Bounds.Y >= -0.01f && b[1].Bounds.Bottom <= 205.01f, $"the 204 px control is whole in the 205 px view: {b[1].Bounds}");
    }

    [Fact]
    public void A_control_taller_than_the_view_shows_its_top()
    {
        var (rig, view, b) = Page(150f, 100f, 300f);
        rig.Key(Keys.Tab);
        rig.Key(Keys.Tab);
        Assert.Equal(b[1], rig.Root.Focused);
        Assert.True(Math.Abs(b[1].Bounds.Y - view.Bounds.Y) < 0.5f, $"the top of the tall control is at the top of the view: {b[1].Bounds}");
    }

    [Fact]
    public void There_is_a_margin_round_a_control_when_there_is_room_for_one()
    {
        var (rig, _, b) = Page(300f, 100f, 100f, 100f, 100f, 100f);
        for (var i = 0; i < 4; i++) rig.Key(Keys.Tab);
        Assert.Equal(b[3], rig.Root.Focused);
        Assert.True(Math.Abs(b[3].Bounds.Bottom - 292f) < 0.5f, $"8 px of the page show below the control: {b[3].Bounds}");
        for (var i = 0; i < 3; i++) rig.Key(Keys.Tab, KeyModifiers.Shift);               // back up to the first
        Assert.Equal(b[0], rig.Root.Focused);
        Assert.True(Math.Abs(b[0].Bounds.Y - 0f) < 0.5f || b[0].Bounds.Y >= 0f, $"and it is in view again: {b[0].Bounds}");
    }

    [Fact]
    public void The_pointer_presses_a_control_that_is_half_in_view_where_it_is_without_moving_the_page()
    {
        var (rig, view, b) = Page(200f, 150f, 150f);
        var clicks = 0;
        b[1].Clicked += () => clicks++;
        Assert.Equal(160f, b[1].Bounds.Y);                                               // 40 px of it show at the foot of the view
        rig.Click(60f, 180f);
        Assert.Equal(1, clicks);
        Assert.Equal(0f, view.Scroll.Offset);
        Assert.Equal(160f, b[1].Bounds.Y);
        Assert.Equal(b[1], rig.Root.Focused);
    }

    [Fact]
    public void The_list_says_what_is_in_view_what_is_partly_in_view_and_what_is_out_of_sight()
    {
        var (rig, view, _) = Page(200f, 40f, 40f, 40f, 40f, 40f, 40f);                  // at 0, 50, 100, 150, 200 and 250
        view.Scroll.Set(25f);
        view.Relayout(rig.Ui);
        var nodes = rig.Root.Accessible().ToDictionary(n => n.Name);

        Assert.True(nodes["B0"].OnScreen);
        Assert.True(Math.Abs(nodes["B0"].Bounds.Y - -25f) < 0.5f);
        Assert.True(Math.Abs(nodes["B0"].VisibleBounds.Height - 15f) < 0.5f, $"15 px of the first show: {nodes["B0"].VisibleBounds}");
        Assert.True(Math.Abs(nodes["B0"].VisibleBounds.Y) < 0.5f);

        Assert.True(nodes["B1"].OnScreen);
        Assert.Equal(nodes["B1"].Bounds, nodes["B1"].VisibleBounds);

        Assert.True(nodes["B4"].OnScreen);
        Assert.True(Math.Abs(nodes["B4"].VisibleBounds.Height - 25f) < 0.5f, $"25 px of the fifth show: {nodes["B4"].VisibleBounds}");

        Assert.False(nodes["B5"].OnScreen);
        Assert.True(nodes.Values.All(n => n.Enabled), "being out of sight is not being switched off");
    }
}

public class AccessibleListTests
{
    [Fact]
    public void Decorative_widgets_are_left_out_and_named_ones_are_in_with_their_kind()
    {
        var rig = new UiRig();
        rig.Place(new Label("Heading"), 0, 0, 200, 20);
        rig.Place(new Label("Only for the eye") { Decorative = true }, 0, 30, 200, 20);
        rig.Place(new Button("Go"), 0, 60, 100, 30);
        rig.Place(new Box(), 0, 100, 50, 50);
        var names = rig.Root.Accessible().Select(n => n.Name).ToArray();
        Assert.Equal(new[] { "Heading", "Go" }, names);
        Assert.Equal("button", rig.Root.Accessible().Single(n => n.Name == "Go").Role);
    }

    [Fact]
    public void What_is_hidden_is_not_listed_and_what_is_under_something_switched_off_is_listed_as_switched_off()
    {
        var rig = new UiRig();
        var hidden = rig.Place(new Box(), 0, 0, 100, 100);
        hidden.Add(new Button("Inside hidden") { Bounds = new RectF(0, 0, 50, 20) });
        hidden.Visible = false;
        var off = rig.Place(new Box(), 0, 120, 100, 100);
        off.Add(new Button("Inside off") { Bounds = new RectF(0, 120, 50, 20) });
        off.Enabled = false;
        rig.Place(new Button("Plain"), 0, 250, 80, 20);

        var nodes = rig.Root.Accessible().ToDictionary(n => n.Name);
        Assert.False(nodes.ContainsKey("Inside hidden"));
        Assert.False(nodes["Inside off"].Enabled);
        Assert.True(nodes["Plain"].Enabled);
    }
}
