using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Room;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Preview;

/// <summary>cards [count] [WxH] [hover]: the folded windows lying on the desk, as the desk shows them (the titles are invented for the picture).</summary>
internal static class CardsPreview
{
    public static void Show(string dir, string[] args)
    {
        var count = args.Length > 2 ? int.Parse(args[2]) : 6;
        var size = new SizeI(1280, 800);
        if (args.Length > 3) { var p = args[3].Split('x'); size = new SizeI(int.Parse(p[0]), int.Parse(p[1])); }
        var hover = args.Length > 4 ? int.Parse(args[4]) : -1;

        var titles = new[] { "Quarterly report - Word", "Inbox - Mail", "Draft notes.txt - Notepad", "Walnut Desk - Visual Studio Code", "Downloads", "Calculator", "Project plan.xlsx - Excel", "Music - Spotify", "Terminal", "Photos", "Settings", "Firefox - a rather long page title that will not fit on one line" };
        var infos = Enumerable.Range(0, count).Select(i => new CardInfo(0x1000 + i * 37, titles[i % titles.Length], new DateTimeOffset(2026, 11, 14, 9, i, 0, TimeSpan.Zero))).ToList();

        var view = RoomView.ForScreen(size.Width, size.Height);
        var textures = RoomArt.DefaultTextures(Program.Fonts, new DateTime(2026, 11, 14, 21, 41, 20), 60, false, RoomArt.TexelsFor(view));
        var room = new RoomTracer(view, new RoomLook(), textures).Render().Picture.Clone();
        var canvas = new Canvas(room);
        var style = PaperStyle.Create(0.5, 1.0, false, new Vector2(-0.7f, -0.7f));
        var painter = new CardPainter(() => Program.Fonts.Get(FontRole.SerifBold), () => Program.Fonts.Get(FontRole.Sans));
        var placed = CardLayout.Place(infos, size);
        for (var i = 0; i < placed.Count; i++)
        {
            var c = placed[i];
            var sprite = painter.Get(c.Info, (int)MathF.Round(c.Width), (int)MathF.Round(c.Height), style, i == hover);
            var m = Matrix3x2.CreateTranslation(-sprite.Width / 2f, -sprite.Height / 2f) * Matrix3x2.CreateRotation(c.Angle) * Matrix3x2.CreateTranslation(c.Center);
            canvas.DrawTransformed(sprite, m);
        }
        var name = $"cards-{count}-{size.Width}x{size.Height}" + (hover >= 0 ? $"-hover{hover}" : string.Empty);
        PngEncoder.Save(room, Path.Combine(dir, name + ".png"), dropAlpha: true);
        Console.WriteLine(Path.Combine(dir, name + ".png"));
    }
}
